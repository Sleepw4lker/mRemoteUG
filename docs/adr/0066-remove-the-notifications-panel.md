---
date: 2026-12-30
status: accepted, amended by ADR-0067
---

# Remove the notifications panel, and let a message box or the log have every message

Supersedes [ADR-0059](0059-show-the-notifications-panel-as-an-overlay.md). Amends
[ADR-0014](0014-delete-rather-than-keep.md) by one entry on its list of removals,
[ADR-0017](0017-one-filtered-writer-for-every-log-line.md) (which writers there are),
[ADR-0045](0045-auto-hide-the-left-column-as-an-overlay.md) (nothing else is laid over the sessions),
[ADR-0062](0062-remove-the-quick-connect-toolbar.md) and [ADR-0063](0063-tabs-in-the-title-bar.md)
(what is laid over the sessions, and what is in the menu) and
[ADR-0065](0065-message-boxes-for-failures.md) (nothing but the box shows a message).

A dropped RDP Session now says why in its own Tab ([ADR-0064](0064-a-dropped-rdp-session-keeps-its-tab.md)),
and failures are shown in message boxes (ADR-0065). What was left for the panel was a list of routine
events, which the log has as well, at the price of a strip with closing rules of its own, seven
options for what it listed and when it opened, and a pop-up with four more (#517).

**Decision: a message is in the log, and in a message box if its call site gives it one. There is no
third place.** `ErrorAndInfoWindow`, `NotificationsOverlay`, their message writer and the decorator that
opened the panel are gone, and so is the old pop-up, which showed a box per message chosen by severity.
The main window is two splitters: the left column, and the session area beside it.

**Decision: every message that was only listed was looked at once.** Neither log-only nor in a box were
"Successfully saved connections", the detail of a connection made, an import the user cancelled at its
password prompt, and Debug messages. Those stay in the log. One got a box: "Connections file upgraded,
the copy is at ...", which follows the user's own answer and is the only place that says where the copy
from before the upgrade is.

**Decision: `MessageBoxKind` alone says whether a message is shown.** The older `IMessage.OnlyLog` was
read by two filters, and both are gone. It was taken out separately (#525), because more than a
hundred calls passed it.

**Decision: the log is one click away.** The "..." menu has Open Log File, which runs what the button
under Options > Logging runs. That page, formerly Notifications, has nothing but the log's settings.

**Decision: Ctrl+Alt+C stays without a menu entry.** The "Jump To" submenu had two entries, and one of
them went to the panel. The shortcut is handled in `FrmMain.ProcessCmdKey`, where a key press in any of
the window's controls arrives, the same path that menu shortcuts take.

## Alternatives considered

- **Keep the panel, closed until it is opened from the menu.** It would be a second view of the log
  that holds less than the log does.
- **A button or a count in the title bar for unread messages.** The messages that need an answer have a
  box, and nobody has to answer the others.

## Consequences

- A new message without a `MessageBoxKind` is invisible to the user. That is what `None` means, so
  whoever reports a failure has to choose.
- Values an earlier version stored for the panel, the pop-up or the strip are ignored. The settings
  provider looks up the settings that exist and passes over the rest (measured; see "Changing a
  setting's default" in [platform-findings](../platform-findings.md)). There is nothing to migrate.
- `OverlayPanel` has one user left, the left column's flyout.
- With logging switched off for a severity, a message of that severity without a box is nowhere.
