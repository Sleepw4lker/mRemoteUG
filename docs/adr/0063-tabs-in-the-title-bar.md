---
date: 2026-12-29
status: accepted, amended by ADR-0066 and ADR-0067
---

# Put the Tabs in the title bar, drawn by a strip of our own

Amends [ADR-0062](0062-remove-the-quick-connect-toolbar.md): the menu strip is no longer docked on its
own, it sits in the title bar.

The main window spent three rows above a Session: the title bar, the menu bar and the row of Tabs.
Browsers and Windows Terminal need one. #500 left a single row of Tabs, #502 emptied the toolbar row
and #503 folded the menu into one button, so what remains fits in the title bar (#501).

WinForms cannot put a control there, and the native `TabControl` keeps its own strip above its pages.

**Decision: the window keeps its normal style and gives the title bar's area to the client area.**
`TitleBarFrame` answers `WM_NCCALCSIZE` so that the client area starts at the top edge, and
`WM_NCHITTEST` so that Windows still knows what is where: the free part of the strip is the caption,
the drawn buttons are Windows' own minimize, maximize and close buttons, and the top edge resizes.
Moving, snapping, the maximize button's layouts and the resize borders therefore stay Windows' work.
This is how Windows Terminal does it (`NonClientIslandWindow.cpp`, MIT licence). The technique is
taken from there; the code is written for this project.

**Decision: `TitleBarStrip` is the only row of Tabs, and `SessionPages` holds the pages.**
`SessionPages` replaces the `TabControl`: a list of pages, one of them visible, and an event for each
change, which the strip draws from. Nothing is hidden behind the strip and nothing is polled. A page
stays in the same parent from opening to closing, and moving or selecting a Tab does not recreate a
window, which [ADR-0005](0005-park-rdp-controls-before-disposing.md) needs for a live RDP control.

**Decision: one menu instead of four.** `AppMenu` is the "..." button and one list with every command,
as in Edge and Chrome. Tools and Help had one command each, and four submenus put every command one
step further away. Only what concerns the connections file as a whole, and Jump To, is one level down.
Alt+F opens the menu; the letters of the other three menus went with them.

**Decision: no package.** Both are WinForms controls plus declarations for `user32` and `shell32`
([ADR-0015](0015-purge-third-party-dependencies.md)).

## Consequences

- The title bar is this project's work from now on: drawing and hover of the window buttons, the
  system menu on a right-click, high contrast, the overflow list, dragging, the keyboard, and what a
  screen reader is told. What Windows changes about title bars does not arrive by itself.
- Tabs share the room evenly between a smallest and a largest width, instead of each being as wide as
  its title. Those that do not fit are reached through a button that lists all of them.
- Closing the selected Tab selects the one to its right, or the last one if there is none.
- Connections can be dropped from the tree on the session area and on the Tabs. The handlers for it
  were there before, but nothing had `AllowDrop` set.
- In full screen the window has no frame and the frame code stands aside.
- A hosted PuTTY window keeps the foreground while it is used
  ([ADR-0023](0023-host-stock-putty-as-a-maximised-child.md)), so the title bar is drawn the same whether or
  not the window is active. A dimmed title bar would look switched off most of the time.

## Alternatives considered

- **A borderless window** (`FormBorderStyle.None`): moving, snapping, the shadow and the resize borders
  would all have to be imitated.
- **Keep the `TabControl` with its strip hidden:** the spike did that. It needs a trick with
  `TCM_ADJUSTRECT`, two rows of Tabs that must agree, and a timer to notice changes.
- **Keep the title bar and drop only the menu row:** most of the space for little of the cost. It is
  the way back if the title bar turns out to be a burden.
