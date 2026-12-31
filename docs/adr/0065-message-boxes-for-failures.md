---
date: 2026-12-30
status: accepted, amended by ADR-0066
---

# Show failures in message boxes, one at a time, and let the call site say which

Amends [ADR-0059](0059-show-the-notifications-panel-as-an-overlay.md): a message that gets a box no longer
raises the notifications panel. The panel itself is to be removed in a later step (#517).

With default settings about 25 places could raise the notifications panel, and most of them follow
from something the user has just done, where a message box is the plain answer. Other failures of
that kind were shown nowhere, because `AddExceptionMessage` is log-only by default: an RDP control
that could not be created, an open that threw, a new connections file that could not be written
(#516).

**The call site says how a message is shown.** `MessageBoxKind` has three values. `UserAction` is
the failure of something the user just did. `Background` is a problem nobody asked for just now: a
failed autosave, connections skipped while loading, an expired certificate. `None`, the default, is
no box. The severity does not decide it: a warning can be the answer to a click, and an error can be
of interest to the log only. A box can have a heading, such as which Connection it is about, which
the log does not get, so the log lines stay as they were.

**There is never more than one box.** `MessageBoxWriter` collects the messages and shows everything
of one kind together, the user's action first. Posting each message as a box of its own would stack
them, because a box runs a message loop and the next post runs inside it. A post that finds a box
open leaves its message to the loop that opened it, which shows what has collected once that box is
closed.

**An action holds the boxes back until it is done.** Collecting is not enough for a folder: creating
an RDP control pumps messages, so the first failure would open its box before the second Connection
was tried, and stop the rest until it was answered. `MessageCollector.HoldMessageBoxes` covers
opening one or several Connections, Reconnect All, loading and importing (whose own dialogs pump as
well), and the save at exit, whose box waits for the question whether to exit anyway.

**A save by hand always answers.** A failing autosave is still shown once until a save succeeds. A
save the user asked for is shown each time it fails, also when an autosave has failed before it.

**That a file is only obfuscated is shown once per file.** Leaving a connections file without a
password can be a choice, and a box on every start would only teach the user to click it away. The
box is remembered across runs in a user setting, for the last ten files, and after that the warning
is logged once per run. A file counts as shown when a box with the warning opens, not when it is
reported. Once the file is seen to be encrypted it is forgotten, so losing the password again is
shown again. The certificate warnings stay at once per run: they ask for something to be done.

A box is posted to the UI thread, as the pop-up is, and never shown on the reporting thread
([ADR-0005](0005-park-rdp-controls-before-disposing.md)). It is owned by the open dialog, or else by
the main window. None is shown once the application is closing. `--selftest` does not build the
message writers, so it shows none either.

## Alternatives considered

- **Turn the existing pop-up on by default.** It shows a box per message, stacks them, and is
  filtered by severity alone.
- **Decide by severity.** See above; it is what made the panel open for things nobody could act on.
- **A list in a dialog of our own instead of a message box.** It would be the panel again, in a
  window. A box shows at most 30 lines and points to the log for the rest.

## Consequences

- A message with a box is not in the panel's list, nor in the pop-up of Options > Notifications.
  Both go through `OnlyLogMessageFilter`, which leaves it out, so nothing is shown twice.
- What happens to a Session after it was opened, a disconnect or a failed reconnect, is not covered
  here.
- A new place that reports a failure has to choose. Forgetting to is a silent failure once the panel
  is gone, so `None` is only for what the user cannot act on.
