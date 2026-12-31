---
date: 2026-12-30
status: accepted
---

# A dropped RDP Session keeps its Tab and says why in it

Amends [ADR-0054](0054-the-rdp-reconnect-connects-on-the-ui-thread.md): the reconnect group no longer
depends on an option. How it reconnects is unchanged, and so is
[ADR-0028](0028-declare-the-display-scale-before-connecting.md), including its rule that a reconnect
that failed is not repeated by itself.

With *Reconnect on disconnect* off, the default, a dropped RDP Session closed its Tab, and the only
trace of the reason was a warning in the notifications panel. With several Sessions open it was easy to
miss which one had gone. The panel is on its way out (#515 is the first step), so the reason needs
another place, and the place that cannot be confused with another Session's is the Tab itself.

**Decision: a Session that ends unexpectedly keeps its Tab, always.** The reconnect group shows the
reason in words above the server's status and "Reconnect when ready", which starts unticked. The
option `ReconnectOnDisconnect` is removed; a stored value is ignored. The disconnect and fatal error
warnings go to the log only, and so does the warning of a failed reconnect, which the group shows.

**Decision: what was asked for still closes the Tab.** That is:

- the four extended reasons of `IsDeliberateDisconnect`, as before;
- any disconnect that follows this application's own `Disconnect()`. Which reason the control reports for
  that has not been measured (#240). The request is remembered instead, because guessing wrong would
  leave a box on every Tab the user disconnects;
- a disconnect that ends on this side without an error, code 0xB08 or 1, when the server names no
  reason. A named one counts: a restarting server keeps its Tab whatever the code.

**Decision: after a fatal error the Tab shows the reason but does not reconnect.** Microsoft
documents `OnFatalError` with "the container displays an error message and shuts down". It does not
say what state the control is in afterwards, nor whether `OnDisconnected` follows, and its codes
include out of memory and a failed window creation. So the same control is not connected again:
there is no tick box and no check of the server, and the text points to *Reconnect* on the Tab's
menu, which closes the Session through the teardown of
[ADR-0005](0005-park-rdp-controls-before-disposing.md) and opens a new control. A disconnect that
does follow leaves that text up.

**The group is in front of the control, not inside it.** It used to be a child of the `AxHost`. It is now
its sibling, as the "Connecting..." cover is, because a managed child of an ActiveX window depends on
what the control does to its own window. It keeps itself centred when the Tab changes size, and takes
neither the keyboard nor the selected Tab.

## Consequences

- A connection that cannot be opened at all, a wrong host name for one, also ends in
  `OnDisconnected`, so it leaves a Tab with the reason too.
- A dropped Session's Tab stays until someone closes it, perhaps for days, so the server's port is no
  longer checked every two seconds throughout. That interval holds only while "Reconnect when ready"
  is ticked. Unticked, the port is checked once at the drop and then every 30 seconds, which keeps the
  status roughly current. Ticking the box checks at once.
- The tick box is a second way to start the timer of ADR-0054, so "one check at a time" no longer
  follows from the timer alone. A flag, held from the start of a check until the UI thread takes up its
  result, keeps it true.
- The port check goes to the server directly. Behind an RD Gateway it may never answer, and then only
  *Reconnect* on the Tab's menu helps. That is not new, but more people will see it.
- **Not measured, because nothing here has an RDP host:** the reasons real servers give, and
  everything about a real fatal error.

## Alternatives considered

- **Keep the option and turn it on by default.** Someone who had it off would lose the reason with the
  panel, so it would have to be shown somewhere else for them.
- **A message box for each drop.** A network change drops every Session at once, and each box would take
  the keyboard from whatever Session is still up.
- **Offer the tick box after a fatal error too.** It would connect a control that may be broken, and by
  itself, to save one click on the Tab's menu.
