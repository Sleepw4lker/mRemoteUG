---
date: 2026-12-11
status: superseded by ADR-0066
---

# Show the notifications panel as an overlay over the sessions, and never let it take the keyboard

Extends [ADR-0045](0045-auto-hide-the-left-column-as-an-overlay.md) from the left column to the
bottom edge.

The notifications panel was `splitDocuments.Panel2`, the lower half of the split around the session
Tabs. Raising it for a message uncollapsed that half, which shrank the session area: every RDP
Session renegotiated its resolution and every hosted PuTTY window repositioned. It was raised by
default on Information, Warning and Error, and `MessageFocusDecorator` then focused its list, so
keystrokes meant for a Session went to the list (#457).

**Decision: by default the panel is a strip over the bottom of the session area, not a split
beneath it.** `NotificationsOverlay` is a child panel, a sibling of `splitMain` in the same host as
the left column's flyout. `splitDocuments.Panel2` stays collapsed, and opening and closing the
strip toggle its visibility and nothing else, so the session area keeps its size. Its bounds follow
the session area (`splitDocuments`), so with the left column pinned it never covers the column,
and in auto-hide it spans the full width. Its height is `NotificationsSharePermille` of the
session area, resizable with a grip on its top edge and saved with the layout. "Show
Notifications over the sessions" under Options > Appearance (#465) switches back to the docked
panel; the choice is saved as `MainLayoutNotificationsOverlay`, which defaults to on, so existing
installations get the overlay too. The strip starts closed, as the flyout does.

**Decision: raising the panel for a message never moves the keyboard.** The decorator selects the
newest row so the detail pane shows it, but focuses nothing, docked or not. The user clicks in to
interact. Opening it from the View menu still focuses it: that is a deliberate act.

**Decision: an error stays; everything else closes itself.** A strip raised by an Error stays
until it is dismissed: Escape in the window, the close button on its header, or focus that the
user put into it moving on to the rest of the main window (a click into a Session or onto a Tab),
as the flyout closes. A strip raised by Information or Warning also closes after 5 seconds with
the cursor outside it, focus not inside it and the main window in the foreground. The flyout's
400 ms grace is for a cursor slipping off it; this strip opens without the cursor ever having been
there, so its grace has to cover reading a line. The time does not run while another application
is in front, so a warning is still there when the user comes back. An error arriving while the
strip is open for a warning makes it stay; a strip opened from the menu stays too.

**Decision: Information no longer raises the panel by default.** `SwitchToMCOnInformation`
defaults to `False`. Only the default changed. `LocalFileSettingsProvider` writes a value to
`user.config` when it is assigned, even its own value, and the Options dialog assigns every value
on OK, so a stored `True` cannot be told apart from a choice (measured; see "Changing a setting's
default" in [platform-findings](../platform-findings.md)). Installations where Options was never
confirmed take the new default; others keep what they have until the user unticks it.

**Decision: the flyout stays in front.** The strip never brings itself in front of the left
column's flyout; it puts itself directly behind it (`SetChildIndex`). Otherwise an error arriving
while the config grid is being edited would cover the grid. The flyout's edge band leaves out the
strip's rectangle, so reading the list at the left edge does not open the flyout. A click into the
strip while the flyout is open closes the flyout through its "focus left for the main window" rule,
which is intended; and since the strip never takes focus when raised, it cannot close the flyout
by appearing. Escape is handled separately by each: the flyout's in its TreeView, the strip's in
`ErrorAndInfoWindow.MC_KeyDown`.

**Rejected: an owned borderless top-level form.** For the reasons ADR-0045 gives: it takes
activation from the main window (the class of problem #273 fixed), needs DPI handling of its own,
and is the floating tool window [ADR-0007](0007-static-layout-instead-of-dockpanelsuite.md) gave up.

**Rejected: a corner toast.** It leaves too little room for error text, which is often several
lines of a disconnect reason or an exception message, and nothing to scroll back through.

**Consequences.** As with the flyout, a connected RDP Session and a reparented PuTTY window are
clipped by a sibling in front of them, and the owned form is the fallback should that stop holding.
The flyout and the strip share one `OverlayPanel` base: the cursor poll and its seams, the
foreground check, the focus-left and grace-period closes, the grip's drag and the `Disposed`
safety net. What opens each, where it sits and which edge its grip is on stay in each.
`--selftest` checks on every run that raising the strip leaves the session area's size unchanged,
that it does not cover the pinned column, and that with the flyout open the flyout is in front.
