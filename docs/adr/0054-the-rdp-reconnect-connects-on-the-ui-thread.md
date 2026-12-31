---
date: 2026-12-10
status: accepted, amended by ADR-0064
---

# The application's own RDP reconnect connects on the UI thread

With *Reconnect on disconnect* on, a dropped RDP session shows a reconnect group on its Tab, and
a timer checks every two seconds whether the server answers on its port. With "Reconnect when
ready" ticked, the first check that finds it answering opens the session again on the same
control. This is the application's own reconnect, not mstscax's `EnableAutoReconnect`, which
never enters managed code.

Until this record, the whole check ran on the timer's thread-pool thread: the port check, a
blocking `Invoke` to show the server's status, taking the group down, the display-scale
declaration ([ADR-0028](0028-declare-the-display-scale-before-connecting.md)) and `Connect()`.
A comment there said it was "deliberately on this thread rather than posted to the UI one",
because the scale declaration is a write to the same control `Connect()` is called on, so moving
one and not the other would have added cross-thread behaviour that was not there before. That
argument kept the two together. It never said that the timer thread was the right place for
either, and it is not:

- **The control is an STA COM object, and the timer thread is MTA.** Whether a call from there
  reaches it through a proxy, fails, or reaches it unmarshalled has not been measured (#244);
  nothing else in the application calls the control from another thread.
- **The timer repeated, with no guard.** A check still blocked in its `Invoke` behind a busy UI
  thread let the next one start, and both could pass the "ready and ticked" test, so `Connect()`
  ran twice on one control.
- **A Tab closed during a check was connected anyway** (#214). Nothing between reading the group
  and `Connect()` looked at the teardown, and the group taken down was never cleared from
  `ActiveReconnectGroup`.
- **A failed `Connect()` left the Tab with neither a session nor a reconnect group**: the group
  was already gone and the timer off, and the failure was only logged.

## Decision

The port check stays on the pool thread: it can take half a second and must not block the UI.
Everything else is posted to the UI thread with `BeginInvoke`, never the blocking `Invoke`. There,
before anything is touched, the check stops if the session's close has started, if its client
has been released, or if no reconnect group is up. Otherwise it shows the server's status, and
if the server answers and "Reconnect when ready" is ticked it takes the group down, out of
`ActiveReconnectGroup` as well as off the screen, then declares the scale and connects.

The timer is single-shot (`AutoReset = false`). Only the UI thread's half of a check re-arms it,
and not after it has connected, nor once the close has started. So there is never more than one
check at a time, a busy UI thread does not collect a queue of them, and none runs after the
teardown. The next disconnect puts a group up and starts the timer again. A flag covers a check
dispatched while `Connect()` itself is still running.

If `Connect()` throws, the error is shown, as before, and the reconnect group comes back with
"Reconnect when ready" **unticked**. The checks carry on, so the status stays current, and one
click tries again. They do not try again by themselves: a reconnect that fails the same way
repeats on every attempt, and an automatic one locked a host's session once already (ADR-0028,
amendment of 2026-11-17).

## Alternatives

- **A `SynchronizingObject` on the timer.** Every tick, port check included, would run on the UI
  thread, and a server that does not answer would block it for the check's 500 ms every two
  seconds. A wedged UI thread freezes the whole desktop
  ([ADR-0005](0005-park-rdp-controls-before-disposing.md)); this one only ever posts to it.
- **Keep the pool thread, add a lock.** Stops the double connect, leaves the cross-apartment call
  and the race with the teardown, which runs on the UI thread and cannot take part in the lock
  without blocking it.
- **Retry a failed connect automatically.** Rejected for the reason above.

## Consequences

- The teardown and the connect now run on the same thread, so "has the close started" is a plain
  check rather than a race.
- **Not measured, because nothing here has an RDP host:** exactly one connect when the host comes
  back while the UI is busy; no connect after the Tab is closed while waiting; a failed reconnect
  coming back unticked; the scale after a reconnect on a monitor of a different DPI. These are on
  #244 and #214 for a lab run, with `--verbose`. The check logs a line at Information when it
  reconnects, and a Warning if a post ever arrives off the UI thread.
