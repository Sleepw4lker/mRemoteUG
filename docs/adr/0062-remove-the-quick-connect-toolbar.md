---
date: 2026-12-29
status: accepted, amended by ADR-0066 and ADR-0067
---

# Remove the Quick Connect toolbar, and fix the menu bar at the top of the window

Amends [ADR-0014](0014-delete-rather-than-keep.md) by one entry on its list of removals, and
supersedes [ADR-0029](0029-no-autocomplete-on-the-quick-connect-box.md), which is about this
toolbar's entry field.

The toolbar opened a Session to a typed address without saving a Connection, kept a history of those
addresses for the run, and offered the saved connections as a drop-down. It is not used here, and it
takes a row of its own above the Sessions. With the Tabs and the menu moving into the title bar
(#501), it would be the only thing left in that row.

**Decision: remove it, and everything that existed only for it.** That is the toolbar, its entry
field and split button, `ConnectionsService.CreateQuickConnect`, `ConnectionInfo.IsQuickConnect`,
the option to mark its Tabs with "Quick:", its strings and its glyph. The connection tree and its
search remain the ways to open a saved connection, and so does the notification area icon's
Connections menu when that icon is switched on (it is off by default). An address that is not saved
needs a Connection first.

**Decision: the menu bar is docked at the top and cannot be moved.** It was the only other strip in
the main window's `ToolStripContainer`, so the container goes, and with it "Lock toolbar positions",
the saved toolbar position and the `/resettoolbar` switch. `/reset` still resets the window and the
panels. An unknown switch is ignored, so a shortcut that passes `/resettoolbar` still starts.

What was inside the container now sits in a plain panel, `pnlContent`, below the menu bar, rather
than on the form. The left column flyout ([ADR-0045](0045-auto-hide-the-left-column-as-an-overlay.md))
and the notifications strip ([ADR-0059](0059-show-the-notifications-panel-as-an-overlay.md)) are laid
over whatever `splitMain` sits in; directly on the form, the flyout would cover the menu bar.

The menu bar now spans the window, so most of it is empty. A click that activates the window there is
on nothing that takes one, and puts the keyboard in the selected Session, as a click on the
container's empty space did.

**Amended by [ADR-0063](0063-tabs-in-the-title-bar.md):** the menu strip has since moved into the title
bar and shrunk to one button. It still cannot be moved, and `pnlContent` now starts below the title
bar.

## Consequences

- Seven settings are gone: `QuickyTBVisible`, `QuickyTBLocation`, `QuickyTBParentDock`,
  `QuickConnectProtocol`, `IdentifyQuickConnectTabs`, `LockToolbars` and `ResetToolbars`. A
  `user.config` that still holds them loads; nothing reads them. Measured in a scratch program with a
  settings class of its own on the same .NET provider, not with a real profile: a file holding
  settings the class no longer declares loaded, saved, and survived `Upgrade()` to a newer version.
- The crash ADR-0029 avoided needs a combo box hosted on a `ToolStrip`, and there is none left. The
  `--selftest` check that drove a DPI change at one is removed, because it would have nothing to
  check, and so is its list of toolbar metrics: this was the only toolbar it could build. The
  measurements stay in [../platform-findings.md](../platform-findings.md), and a combo box put on a
  strip again has to be checked against them.

## Alternatives considered

- **Hide it by default:** the View menu could already hide it. It would still build, still follow
  every DPI change through code of its own, and still keep the container and its settings alive.
- **Keep the `ToolStripContainer` for the menu bar alone:** it exists to let strips be dragged
  between edges, and one fixed menu bar has no use for that.
