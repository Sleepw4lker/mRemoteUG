---
date: 2026-12-30
status: accepted
---

# Show the connections in a permanent first Tab, not in a column beside the Sessions

Supersedes [ADR-0045](0045-auto-hide-the-left-column-as-an-overlay.md): there is no column left to hide.
Amends [ADR-0007](0007-static-layout-instead-of-dockpanelsuite.md) and
[ADR-0066](0066-remove-the-notifications-panel.md) (the main window has no splitters around the Sessions),
[ADR-0014](0014-delete-rather-than-keep.md) by one entry on its list of removals,
[ADR-0046](0046-show-the-main-window-by-maximizing-it-last.md) (what is restored before the window is
maximized), [ADR-0062](0062-remove-the-quick-connect-toolbar.md) (what is laid over the sessions) and
[ADR-0063](0063-tabs-in-the-title-bar.md) (the row of Tabs, the selection after a close, and where a
Connection can be dropped).

The Connection Tree and the config grid stood in a column at the left, which took width from every
Session. Hiding the column resized the Sessions, so ADR-0045 added a mode in which it slid in over them,
with timers, a hot edge, closing rules and an option. The Tabs are in the title bar since ADR-0063, and a
browser shows what to do with a page that is always wanted: pin it as the first Tab (#518).

**Decision: the tree and the config grid are the page of a first Tab that is always there.** It shows the
application's icon, is selected at startup and when the last Session closes, and cannot be closed, moved
or scrolled out of view. Every Session has the whole window below the title bar. The price was accepted
knowingly: the tree and a Session can no longer be seen at the same time.

**Decision: the connections Tab has a type of its own, and `SessionPages.Tabs` does not contain it.**
`ConnectionTabPage` is a Session's Tab and `TreeTabPage` the connections Tab, both a `MainTabPage`. What
works on Sessions (closing and its questions, Close Other Tabs, reconnect all, exit, moving, the list of
Tabs that do not fit) goes through `Tabs` or asks for a `ConnectionTabPage`, and never meets the other
one. What is about the row of Tabs (drawing, the keyboard, Ctrl+Tab, screen readers) uses `AllTabs`. So
it never reaches the Session teardown of [ADR-0005](0005-park-rdp-controls-before-disposing.md) either.

**Decision: a Session opened in the background is shown behind the connections Tab until it has
started.** A page that is not shown has no final size and no window handles. An RDP control created there
is never ready, and would ask the server for the wrong resolution. `SessionPages.ShowBehind` puts the
page at the back at its full size, and it is hidden once `Connect` has returned. `GrabFocusOnConnect` is
set only for the selected Tab, and the keyboard is taken back from a PuTTY that started in the
background, because Windows brings a new program's window to the front. The Sessions reopened at startup
open the same way, so the application starts on the connections Tab.

**Decision: the splitter between tree and config grid is stored as a share of the width.** It holds for
every window size and every scaling, so there is nothing to convert. A share that is not usable gives the
default, one that leaves a side too narrow is brought within the minimum widths, and `/resetpanels` goes
back to the default.

## Alternatives considered

- **Keep the column and the flyout.** Two ways to show the same two windows, and the most intricate code
  of the layout, for a column that is needed only between Sessions.
- **A button that opens the tree over the Session.** That is the flyout with another trigger. It has to
  cover a hosted PuTTY and an RDP control, and to decide when to close.
- **One type of Tab with a flag.** Every place that goes through the Tabs would have to remember to ask,
  and one that forgets closes the tree or counts it as a Session.
- **Create a background Session at the size of the page without showing it.** The RDP control does not
  get ready without a visible parent.

## Consequences

- Looking something up in the config grid means leaving the Session. Ctrl+Alt+C, Ctrl+Tab and a click
  lead there, and the Session keeps its size and its connection meanwhile.
- With "Open new tab to the right of the currently selected tab", a Session opened from the tree goes to
  the right of the Session Tab used last, because the selected Tab is the connections Tab.
- The menu commands that work on the tree (new, rename, duplicate, delete) are offered on the connections
  Tab only. On a Session's Tab they would act on a node that is out of sight (#529).
- A Connection can be dropped on the row of Tabs only. While the tree is in view no Session is, so there is
  no session area to drop on.
- Layout values stored by an earlier version are ignored: the settings no longer exist, and the settings
  provider passes over what it does not know. The old share of the tree was one of the column's height and
  says nothing about the width.
- Focus has to be moved off a page before it is hidden. Windows leaves it on the hidden window, where the
  Delete key would still reach the tree.
