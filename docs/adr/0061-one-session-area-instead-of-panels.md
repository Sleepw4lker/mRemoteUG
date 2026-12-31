---
date: 2026-12-29
status: accepted
---

# One session area instead of Panels

Amends [ADR-0007](0007-static-layout-instead-of-dockpanelsuite.md), which kept Panels, and
[ADR-0014](0014-delete-rather-than-keep.md), which listed them as not deleted.

A Panel was a named container of Tabs, and every connection named the one it opens in. ADR-0007
kept them so that two sets of sessions could be shown side by side. The static layout never did
that: `DocumentTabControl` showed one Panel at a time, so Panels were an outer row of tabs around
the row of Tabs. What they gave was grouping, and it was not used. They also stand in the way of
showing the Tabs in the title bar (#501), which has room for one row.

They are removed. The main window hosts one `ConnectionWindow` for as long as it runs, and that
window holds the Tab of every Session. It stays open when its last Tab closes; before, the Panel
closed with it. With Panels go the outer tab row, the panel chooser, the View menu's panel
entries, "Choose panel before connecting", the panel options, the question before closing a Panel,
and the `Panel` property with its inheritance flag and defaults.

**This drops data from shared files, as [ADR-0047](0047-remove-the-mac-address-property.md) did.**
A file with `Panel` and `InheritPanel` still loads, without a message. Saving it writes neither, in
either file format and in the CSV export, and the names cannot be recovered from a saved file. In
mRemoteNG's source at `v1.78.2-dev` a missing `Panel` reads as an empty string and the connection
opens in the default panel, or in the chooser when that is set to appear always. This was read, not
run. The XML schemas keep `Panel` as an optional attribute, so a file from mRemoteNG is still valid.

Leaving the application ends the Sessions but does not close their window; it goes with the main
window. Another program can cancel a Windows shutdown after the main window has agreed to it, and the
main window then stays open and needs somewhere to put the next Session.

## Alternatives considered

- **Keep Panels, and show the active one's Tabs in the title bar with a switcher beside them.** It
  keeps the grouping, at the price of a second level that has to be drawn, operated by keyboard and
  explained, for a feature nobody here uses.
- **Hide Panels and keep the property for round-tripping.** Rejected for the reasons in ADR-0047.
- **Close the session window with its last Tab and build it again for the next.** That is what a
  Panel did. One permanent window needs no list of windows, no lookup by name and no "is it
  disposed" checks at each place that opens, finds or reconnects a Session.
