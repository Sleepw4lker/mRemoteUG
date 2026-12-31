---
date: 2026-12-10
status: accepted, amended by ADR-0067
---

# Show the main window by maximizing it last, not by hiding it with Opacity

`FrmMain` was `Opacity = 0` in the designer, and `frmMain_Load` set it back to 1 once the window
was built ([ADR-0018](0018-show-the-window-before-loading-the-connections.md)). Early in `Load`,
`SettingsLoader` assigned `WindowState`, first `Normal` and then `Maximized`. Assigning
`WindowState` once the handle exists shows the window at once. So the window was on screen
during most of `Load`, first at its restored size, and only the opacity kept it invisible.
`Opacity < 1` makes a layered window, and Windows draws a layered window's frame in the old
Windows 7 Basic style. The maintainer saw that as a half-second window at the restored size,
with that frame, in front of the maximized one (#280).

The main window is no longer hidden. A form in Normal state stays hidden until `Load` returns,
so `Load` now leaves the state alone until its last step. `SettingsLoader.LoadSettings` restores
only the position and size, and `SettingsLoader.ApplyWindowState` maximizes the window, or makes
it full screen, at the point where `Opacity = 1` used to be. The window appears once, at its
final size, with a normal frame. Full screen is applied after the maximize, as before, because
it records the state to return to.

`CompleteStartup` now starts with `Update()`. It is posted from `Load` so that the window
appears before the connections load, but a posted message runs before the window's first
paint. Without `Update()`, the window stayed blank until the load had finished.

Consequences:

- **The splitters are restored at the Normal size and then scaled.** `MainLayoutSettings.Restore`
  runs before the maximize. The tree/config and sessions/notifications splitters are restored as
  shares and keep their proportion when the window grows. The left column is a fixed width and
  keeps it. A left column saved wider than the restored window would be clamped; that case is
  not handled.
- **Nothing assigned during `Load` may show the window.** Anything new in `Load` that calls
  `ShowWindow`, directly or through `WindowState`, puts the half-built window on screen again.
  `FormVisibilityDuringLoadTests` pins the WinForms behaviour this depends on.
- **The `Opacity = 0` in `SettingsSaver` stays.** It hides a different thing: on close, a
  minimized window is maximized so that the layout is measured at the size it reopens at.

Alternatives considered:

- **Setting `WindowState` before the handle exists.** This is how WinForms expects it, but a form
  created maximized is already on screen when `Load` starts, which is the same problem.
- **Hiding with DWM cloaking (`DWMWA_CLOAK`) instead of `Opacity`.** It would have removed the
  old frame, since a cloaked window is not layered. But it is still a way of hiding a window that
  is shown too early. Not showing it too early needs no hiding code at all.
- **Moving the whole placement before the handle exists.** The DPI rescale at handle creation
  would then run after the saved size is applied, which `SetApplicationWindowPositionAndSize`
  warns about, and it cannot be tested across monitors here.
