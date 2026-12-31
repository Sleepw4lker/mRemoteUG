---
date: 2026-12-05
status: superseded by ADR-0067
---

# Auto-hide the left column as a child overlay, opened by polling the cursor

Hiding the Connection Tree and the config grid to get room for the sessions collapses
`splitMain.Panel1`, which resizes the session area. Each resize makes every RDP Session
renegotiate its resolution and every hosted PuTTY window reposition, so showing the column for a
moment to open another Connection costs a resize there and back (#276).

**Decision: an auto-hide mode in which the left column lies over the session area instead of
beside it.** `MainLayout.LeftColumnAutoHide` collapses `splitMain.Panel1` once and moves
`splitLeft` into a panel that is a sibling of `splitMain`, in front of it in z-order
(`LeftColumnFlyout`). Opening and closing toggle that panel's visibility and nothing else, so the
session area keeps its size. The mode and the flyout's width are saved with the rest of the layout.
The mode is switched under Options > Appearance (#465).

**Decision: open it by polling the cursor.** The Hosted Controls take the mouse: mstscax has its
own input window, and PuTTY runs in another process. So the main window never gets a mouse move
over them. A 50 ms timer, doing nothing unless the main window is in the foreground, reads the
cursor; 250 ms in a 2 px band at the left edge of the content area opens the flyout. It closes
400 ms after the cursor has left it with no focus inside, when focus moves from it to the rest of
the main window (a Connection opened, a click into a Session), or on Escape in the tree.

A lab run of the spike showed the flyout drawing over live Sessions. In full screen or maximised,
the screen edge stops the cursor and the band cannot be missed. In a normal window it still works
but is harder to catch, because the cursor runs past the window's edge. That was accepted.

**Rejected: an owned borderless top-level form.** It is always above any child window, but it
takes activation away from the main window (the class of problem #273 fixed), needs DPI handling
of its own, and is the floating tool window [ADR-0007](0007-static-layout-instead-of-dockpanelsuite.md)
gave up. A child panel stays in the control tree that [ADR-0010](0010-per-monitor-v2.md)'s DPI
handling and the theme already cover.

**Rejected: a global low-level mouse hook (`WH_MOUSE_LL`).** It sees every mouse move without
polling, but it runs on the UI thread for the whole desktop: a stalled UI thread lags everyone's
mouse (compare [ADR-0005](0005-park-rdp-controls-before-disposing.md)).

**Rejected for now: a thin visible rail as the trigger.** It would make the normal-window case
reliable at the cost of a few pixels of permanent width. It is the next step if the edge band in a
normal window turns out not to be enough; widening the band into the window's resize border is
the other, with the drawback that resting there to resize the window opens the flyout.

**Consequences.** A connected RDP Session and a reparented PuTTY window are clipped by a sibling
in front of them; should a future mstscax draw a connected desktop in a way that ignores sibling
clipping, the owned form above is the fallback. `--selftest` checks on every run that the flyout
opens in front of the session area and that the session area's size does not change.
