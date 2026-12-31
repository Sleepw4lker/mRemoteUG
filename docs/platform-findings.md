# Platform findings

Measured behaviour of .NET 10, WinForms, comctl32 and `mstscax` that constrains this codebase.

These are **not** decisions — see [adr/](adr/) for those. They are facts, each established by
measurement rather than by reading documentation, and each expensive enough to rediscover that
it is written down. Most of them are silent: the API returns success and does nothing.

If you are about to change layout, scaling, theming or session teardown, read the relevant
section first. If you measure something that contradicts a claim here, correct it here.

---

## Working on this repo

**Fixed.** Several files (`ConfigWindow.cs`, `ErrorAndInfoWindow.cs`, `MainFileMenu.cs` and
others) used to carry a genuine mix of `\r\n`, bare `\n` and even a bare `\r` within a single
file, with `core.autocrlf` `true` and no `.gitattributes` to enforce a convention. Every one of
those stray bytes turned out to be line-terminator noise — reconstructed from a corruption
pattern common to all of them (a `\r` duplicated a few bytes early, leaving its rightful
position a bare `\n`) — with the underlying content byte-for-byte identical either way; none was
inside a string literal or comment. All were normalized to CRLF by hand, and
[`.gitattributes`](../.gitattributes) (`* text=auto eol=crlf`) now enforces it going forward, so
`git checkout --`/`git restore` are ordinary safe reverts again.

The technique below remains the right one for any future file that needs a byte-precise,
whole-file-rewrite-avoiding edit — a stray or newly-introduced mixed-ending file, or any other
edit where a normal save would blow up the diff.

Any tool that rewrites the whole file normalises endings and turns a three-line change into a
whole-file diff. During the HiDPI work this was 3,200 insertions / 2,253 deletions before the
endings were restored and 1,142 / 194 afterwards, **for identical content**.

- **What breaks it:** `sed -i` (strips every CR), and editors that write the file back wholesale.
- **`unix2dos` does not fix it** — it converts the LF-only lines too, which is a third variant. A
  `dos2unix`/`unix2dos` round trip on an untouched file produces a 320-line diff.
- **What works:** `perl -0777 -i -pe` with `binmode ARGV; binmode ARGVOUT;` and literal
  `\Q...\E` substitutions, which rewrites only the matched bytes. When inserting whole lines,
  terminate them the way the surrounding lines are terminated and anchor on a line plus its
  `(\r?\n)` so the anchor's own terminator survives.
- Note `s{...}{...}` breaks when the pattern contains a brace — use `s!...!...!`. And a
  non-greedy `.*?` across a method body stops at the first inner `}`, not the method's.
- **Three ways a substitution silently does nothing**, all of which cost a round trip during the
  mRemoteUG rename because perl reports no error and `numstat` just shows an unchanged file:
  - **`\x` escapes are not escapes inside `\Q...\E`.** `\Q` quotes the backslash too, so
    `\QCopyright \xc2\xa9\E` looks for a literal `\xc2`. Put byte escapes outside the quoted run,
    or drop `\Q` when the text has no metacharacters. The same applies to `\Q$"...\E`: `$"` is a
    real perl variable and is interpolated before `\Q` ever applies.
  - **`$(` in a *replacement* is a perl variable.** `s!...!$(SolutionDir)...!` substitutes `$(`,
    the process group id, and writes `197121SolutionDir)`. Write `\x24(` instead.
  - **Backslashes in a replacement may not survive the shell.** `..\..\ThirdParty` can arrive
    at perl as `....ThirdParty`. Write `\x5c` for a literal backslash in Windows paths.
  In short: in a replacement, spell `$` and `\` as `\x24` and `\x5c`, and keep `\x` escapes out
  of `\Q...\E`.
- **Check before finishing:** `git diff --numstat`, looking for any file whose counts are far
  larger than the change actually made.

**PowerShell reads a hex literal as `Int32` by bit pattern whenever it fits in 32 bits.** So
`0xFFFFFFFF` is `-1`, which makes `$code -band 0xFFFFFFFF` a silent no-op rather than a mask —
write `0xFFFFFFFFL`. And `0xC000041D` is the `Int32` `-1073740771`, so a hashtable keyed by
`0xC000041D` cannot be looked up by the unsigned value 3221226525. Key such tables by the
formatted hex *string*. Both bit `Tools\run-selftest.ps1` while it was being written, and neither
raises an error — the first returns the input unchanged, the second just misses.

**Do not open a form in the Visual Studio designer.** It runs out-of-process, executes control
constructors, and rewrites `InitializeComponent` and the `.resx` on save. Edit `*.Designer.cs`
by hand.

**`Properties/app.manifest`: no angle brackets inside comments.** The Windows side-by-side
parser is stricter than XML and rejects the whole manifest, so the application dies with "the
side-by-side configuration is incorrect" before any managed code runs. No build, test or
analyzer catches this — only `--selftest` does.

---

## WinForms DPI and scaling

See [ADR-0010](adr/0010-per-monitor-v2.md) and [ADR-0011](adr/0011-take-fonts-from-windows.md).

### Autoscale baselines

Measured with WinForms' own algorithm at 96 DPI, not guessed:

| Font | Baseline |
|---|---|
| Segoe UI 9pt (`Control.DefaultFont` = `SystemFonts.MessageBoxFont`) | 7 × 15 |
| Segoe UI 8.25pt | 6 × 13 |

To identify which font a form was *authored* against, use control metrics, not the declaration:

| Baseline | Button | Label | CheckBox/RadioButton | ComboBox |
|---|---|---|---|---|
| 6 × 13 | 75 × 23 | 13 | 17 | 21 |
| 7 × 15 | 88 × 27 | 15 | — | 23 |

On a form whose `AutoSize` controls are recomputed at runtime, only the `Location`s carry the
authoring baseline.

### The anisotropy

**WinForms scales controls by the *font* metric; `LogicalToDeviceUnits` scales by the *DPI*.**
From 96 to 120 DPI that is ×1.33 wide and ×1.46 tall versus ×1.25. So **any panel whose size is
a scaled literal, but whose contents are auto-scaled controls, is a latent overlap.** Size such
a panel from `child.Bottom`/`child.Right` instead. This is what broke the message box and led to
[ADR-0012](adr/0012-task-dialog-on-comctl32.md).

**An embedded tool window must not position its children with anchors.** A tool window is laid out
as a `Form`, against its own font-scaled client size, and is then stretched into a host panel whose
width is a *DPI*-scaled number (the split panels of `TreeTabPage`). Those two factors
are the anisotropy above, so a distance to an edge cached during the first layout does not reach it
after the second, and what is left over is a blank band. The connection tree carried one, along
with a hard-coded `Top` that put its toolbar over the tree as soon as the toolbar grew: measured at
192 DPI, a 40-pixel toolbar against a tree pinned to the scaled literal 29. Docking removes the
whole class - a docked child's bounds are recomputed on every layout pass and there is no cached
distance to go stale.

- **Docked children are laid out from the highest index down to 0**, each edge-docked one taking
  its band out of what is left, so **the `Fill` child is laid out last and must therefore be added
  first**. Getting this backwards lays the edge-docked control out at zero width, which the
  compiler cannot see. `OptionsForm.Designer.cs` is the in-tree example that has it right.
- **A single-line `TextBox` docked to `Fill` is the fix for its own height**, not a problem with
  it: it pins its height to `PreferredHeight` and takes the full width, which is what the
  `Multiline` flip in the connection tree used to be for.

*Still unmeasured:* whether the anisotropy accumulates across repeated monitor moves. Needs real
hardware.

### Properties fixed at construction and never revisited

Every one of these is silent, and each was measured:

- **`ImageList.ImageSize` empties the list once its native handle exists.** Two images in, none
  out. Before a handle it keeps them — which is exactly why this was missed: at startup nothing
  is realized, so icons were fine, and the first DPI change wiped them. `DpiScaling.ResizeForDpi`
  copies the images out and puts them back.
- **...and it does not empty the key table beside it, which is the half that cost the icons a
  second time.** `ImageCollection` keeps a parallel list of keys that the assignment leaves
  untouched, so images put back afterwards land *behind* stale entries. Measured, two images in:
  `Count` 0 and `Keys` 2 straight after the assignment, then `Count` 2 and `Keys` 4 once they are
  re-added. `ContainsKey` and `IndexOfKey` scan the key table but bound the answer by the image
  count, so **every key added after a rescale is invisible** - `IndexOfKey` returns -1, and a
  `TreeNode` whose `ImageKey` does not resolve falls back to image 0 - and, once the counts catch
  up, every lookup is shifted by however many images were present at the assignment. The
  connection status icons are held in plain/overlaid pairs and that shift was odd, so each key
  resolved to the other member of its own pair: the green badge appeared on exactly the hosts that
  were **not** connected. `Images.Clear()` before assigning `ImageSize` empties both.
- **An `ImageList` stretches whatever it is handed; it never re-selects an icon frame.** Measured
  on .NET 10 against the old `mRemote_Icon.ico`, which carried 14 frames (it has since been
  deleted with the rest of the upstream branding - take any multi-frame `.ico` to repeat this):
  an `Icon` built at 16 and added
  to a 32x32 list fills the slot with the *stretched 16* frame - 1024 opaque pixels, identical to
  drawing that frame through `Graphics` at 32 - while the same icon built at 32 yields the real
  32 frame at 1012. Added as an `Icon`, as a `Bitmap`, or rasterized through `Graphics` first,
  all three fill the slot identically. **Frame selection happens in `new Icon(stream, w, h)` and
  nowhere else**, and a single-frame `.ico` returns its only frame whatever is asked of it - which
  is why `ConnectionIcon.FromString`'s size argument changed nothing before the artwork gained a
  ladder. The claim that an `Icon` sits as a small stamp in a larger slot was measured again from
  every direction and is **not reproducible**; the bullet asserting it has been deleted rather
  than left to be believed.
- **`System.Drawing.Icon` will not hand back a 256x256 frame.** Measured against
  `Resources/Icons/App_Icon.ico`, which carries 16, 20, 24, 32, 48, 64 and 256 as PNG-compressed
  frames: `new Icon(path, 256, 256)` returns a **64x64**. Every other size comes back exactly as
  asked. The frame is genuinely in the file - the directory entry stores 256 as a width byte of
  0, and the blob behind it is a valid 4,289-byte PNG - so this is the managed loader's limit and
  not a defect in the icon. The shell has its own loader and has read 256px PNG frames since
  Vista, which is what Explorer's extra-large view uses, so **do not "fix" a generated icon on the
  strength of what `Icon` says about it**. Extract the frame from the file and look at it instead.
  The practical consequence is narrow: a test that asserts on a 256 frame through `Icon` will fail
  against a correct file.
- **`ImageList.Images.Add` does not copy until the native handle exists.** Before it the list
  holds the *reference* and reads it during `CreateHandle`; after it the copy is immediate.
  Measured: add an image, dispose it, then touch `Handle` - an `Icon` throws
  `ObjectDisposedException` and a `Bitmap` throws `ArgumentException: Parameter is not valid`,
  and both come from the `Handle` access rather than from the `Add` that looked wrong. Do the two
  in the other order and each is fine. `StatusImageList.cs:109` says "the list takes its own copy
  of whatever it is given", which holds only once realized: `GetConnectionIcon` adds inside
  `using` blocks and is saved today only by ADR-0018's ordering, which shows the window - and so
  realizes the handle - before any connection is loaded. Realize the handle before adding
  anything you mean to dispose.
- **...and getting that wrong is catastrophically slow *before* it crashes.** Adding an image to
  an unrealized list and disposing it straight away does not fail at the disposal, and does not
  always fail at the handle either: measured, it first put GDI into a state where the DPI test
  fixture went from **824 ms to 2 minutes 40 seconds** for the same 42 tests, and only then began
  crashing the test host. So a sudden, unexplained collapse in the speed of anything that draws
  is worth reading as this bug rather than as a performance problem. It was introduced by putting
  a `using` around an `ImageList.Images.Add` argument in a constructor, which is the most
  reasonable-looking way to write it.
- **`TreeView.ItemHeight` is derived from font and image list only while nothing has set it**
  (18 at 9pt, 34 at 18pt, 32 with a 32px list). Set it once and it never moves again — the
  designer had pinned 18, so rows stayed 18px while the font grew to 36. **Leave it unset.**
  `ConnectionTree` carries a comment saying so.
- **`TreeView.Indent` is derived from nothing** and must be scaled by hand.
- **`ColumnHeader.Width` is not a control property**, so the auto-scale pass never sees it.
- **`TabControl.ItemSize` does not follow the font** — held 100 × 24 while the font doubled.
- **A `ToolStrip` does not inherit its parent font.** Measured: a form went 9pt → 18pt, a `Label`
  followed, the `MenuStrip` stayed at 9pt with nothing of its own set (it reads a process-wide
  default). Menu *text* therefore never follows a DPI change; assign it.
- **`ToolStrip.ImageScalingSize`: assigning it propagates to drop-downs** (existing and
  later-built), **but the strip's own DPI rescale does not** — a drop-down measured 16 × 16 while
  its owner had moved to 32 × 32. Assign it explicitly on every DPI change.
- **A `ToolStripItem` is not a `Control`**, so the auto-scale pass does not reach its `Size` or
  `Margin` the way it reaches a control's bounds — the same fact as `ColumnHeader.Width` above. On
  a `ToolStripComboBox` that stops being cosmetic: assigning the item's `Size` pushes the width onto
  the hosted `ComboBox`, and `ToolStripControlHost.GetPreferredSize` reads it straight back, so the
  value sustains itself. The quick connect field sat at **200 physical pixels from 96 DPI to 192**
  while the font in it doubled. Measure such a width from the font each pass, floored by the scaled
  literal, and never from its own previous value: measured, `Control.Scale(2f, 2f)` over the strip
  *does* take that field from 200 to 396, so anything derived from the current width compounds.
- **A `ToolStripComboBox` does not get its font from the strip it sits on.** Measured: the strip
  was assigned 18pt and the hosted `ComboBox` stayed at 9pt, because `ToolStripControlHost.Font`
  *is* the hosted control's font rather than something resolved from the owner. So
  `DpiScaling.FollowDpiChange` grew the menu text on every DPI change and never the quick connect
  field's — the only symptom being an entry box whose text stayed small at 200%. Hand the font down
  to the hosted control by name. `ToolStripItem.Font` is no substitute for reading it back: on a
  control host that property *is* the control's font, so it reports the stale value too.
- **`ToolStripItemImageScaling.None` takes an item's image out of `ImageScalingSize` altogether.**
  The quick connect connections button had it, so it drew 16 × 16 at every scale while the button
  beside it followed the strip to 32 × 32. There is never a reason to opt out - with artwork now
  picked at the exact size, `SizeToFit` into an equal rectangle is an identity transform, so
  leaving it on costs nothing and opting out still breaks the item.
  The test that guarded it went with that bar
  ([ADR-0062](adr/0062-remove-the-quick-connect-toolbar.md)), so nothing does now.
- **`ToolStrip.ImageScalingSize` does not change any item's `Image`.** It says what rectangle to
  draw into, and the framework stretches whatever is there to fit. So a strip can report a
  perfectly correct `ImageScalingSize` of 32 while every glyph on it is a 16 pixel bitmap being
  blown up - which is what every toolbar in this application was doing above 100% until the
  artwork gained more than one frame. Re-picking is a **second, separate pass** over the items:
  `DpiScaling.ApplyImageScaling` sets the size and then walks `ItemsOf` reassigning `Image`.
  Walk with `ToolStripDropDownItem.HasDropDownItems`, never with the item count - *reading*
  `DropDownItems` creates the drop-down, so an unguarded walk builds every submenu in the
  application during the first DPI pass. This is not the nested-drop-down fix ADR-0010 forbids:
  that was assigning a nested strip's own `ImageScalingSize`, and this never touches it.
- **The re-pick is a one-shot pass, so an `Image` assigned later is back to 16.** Measured on the
  property grid toolbar: with the strip at 192 DPI and `ImageScalingSize` 32, the connection icon
  and the host status mark read back 16 × 16 while the four mode buttons beside them read 32 × 32.
  The difference is *when* the image is assigned. The mode buttons get theirs once, in
  `InitializeComponent`, so `ApplyImageScaling` reassigns them on the way up; the other two are
  reassigned on every selection change, every ping reply and every pick from the icon menu - all
  long after that pass - and each of those took `Resources.Foo`, which is always the 16 pixel
  frame. Two soft buttons sat beside four sharp ones. Anything that assigns a glyph while the
  window is running has to name the size itself, and the size to name is
  `item.Owner.ImageScalingSize.Width`: it is the rectangle the strip will actually draw into, and
  both the framework's own startup scaling and `ApplyImageScaling` keep it current, so it is right
  without a DPI change ever having happened. `PropertyGridToolbarTests` pins both buttons.
- **Reference identity does not survive an `ImageList`.** `Images[i]` hands back a *fresh*
  `Bitmap` on every read, so an image put in cannot be recognised coming out. A reverse lookup
  from image to name - which is how a `ToolStripItem` is re-picked without every call site naming
  its glyph twice - therefore works on a `ToolStripItem` and cannot work on an `ImageList`. Image
  lists have to be rebuilt from their **keys** instead, which is why the connection keys encode
  the icon name and the connected state rather than being opaque.

### PropertyGrid builds its own toolbar, and fills it with its own bitmaps

- **The strip is the control's, not the application's.** A `PropertyGrid` creates a
  `PropertyGridToolStrip` among its child controls and puts five items on it: **Categorized,
  Alphabetical, NoSort, a separator, Property Pages**. `ConfigWindow` finds it by walking
  `_pGrid.Controls`, hides Property Pages, and merges its own buttons onto the end - so the strip
  ends up 5 + 6 = 11 items, with the framework's occupying 0-4.
- **Its images are framework bitmaps and cannot be re-picked.** They never came from the glyph
  cache, so `Glyphs.TryRepick` does not recognise them and `DpiScaling.ApplyImageScaling` leaves
  them alone - they were 16 pixel bitmaps stretched to 24 at 150% while everything beside them was
  crisp. Assigning `Item.Image` from the cache fixes both the look and the scaling at once, and is
  what `ConfigWindow.StyleFrameworkSortButtons` does.
- **NoSort ships with no text, no tooltip, and the same bitmap as Alphabetical.** Measured on
  .NET 10: items 1 and 2 return byte-identical PNGs (365 bytes, same hash), and item 2's `Text`,
  `ToolTipText` and `AccessibleName` are all empty. So stock WinForms draws two adjacent buttons
  that look identical, and the second cannot be identified by hovering it.
- **Identify those buttons by behaviour, not by text.** `Text` comes from the framework's own
  resources and follows the OS UI culture, not the application's, so matching on "Alphabetical"
  breaks on a non-English Windows. Setting `PropertySort` checks exactly one button, and which one
  it checks is the definition of what that button is - that is what `PropertyGridToolbarTests`
  asserts on. Everything else here is by index, guarded by the item count.
- **None of it happens until `Load` runs.** `AddToolStripItems` is called from the Load handler,
  and Load does not run for a form that has only had `CreateControl` called on it. A test written
  against `CreateControl` sees the five framework items unmerged and every one of them reporting
  `Visible = false`, because the strip was never shown - so it passes or fails for the wrong
  reason. `Show()` the window. (The same trap is recorded above for the connection tree search
  box.)

### Which hook fires where

- **`RescaleConstantsForDpi` is the *child* hook** (`WM_DPICHANGED_BEFOREPARENT`). A top-level
  `Form` is sent `WM_DPICHANGED` and raises **`OnDpiChanged`** instead, so an override of the
  former on a form is dead code. Override both and route to one idempotent pass.
- **Run the fix-up posted (`BeginInvoke`), not inline.** Both hooks fire mid-relayout and the
  form font they depend on is not final yet.
- **The fix-up also has to run once at startup, and there it is called rather than posted.** It
  had only ever been reached from a DPI *change*, so a first launch on a 144 DPI monitor left
  every `ToolStrip` on the process-wide default font until the window was dragged elsewhere. The
  reason for posting does not apply in `Load`: the auto-scale pass has run, so the font is
  already final, and posting would push the work past the reveal and show the change happening.
- **`SetThreadDpiHostingBehavior(Mixed)` must be called before any HWND exists.** It is fixed at
  a window's creation, so calling it next to `SetParent` does nothing.
- **`SystemInformation.CaptionHeight`/`FrameBorderSize`/resize-border thicknesses wrap
  `GetSystemMetrics`**, which answers for the *system* DPI under a per-monitor thread. Do not use
  them for per-monitor geometry.

### Nested submenu padding — known, open, deliberately left

After a 200% → 100% round trip, a *second*-level drop-down (measured on View ▸ Jump To, since
removed; Connection File in the "..." menu is one too) keeps its 200% geometry — `Padding.Left`
49 and row height 38 instead of 33 and 22 — while its font (9pt) and `ImageScalingSize` (16) are
correct. First-level drop-downs are fine. Cosmetic, and left alone on purpose.

**Do not "fix" it by assigning to nested drop-downs. That was tried and made it much worse.**
Walking `DropDownsOf(strip)` and setting `ImageScalingSize`/`Font` then `PerformLayout()` on each
broke Tools, Help and View at *every* scale:

- **Touching a nested drop-down directly realizes its window at the current DPI.** Its
  `DeviceDpi` went from 96 (where it sits permanently if untouched) to 192, and from then on it
  **re-scaled anything assigned**: an 18pt font assigned at 192 rendered as **36pt**, padding
  49 → 65, row height 38 → 74.
- **Inheriting is not assigning.** The framework never assigns fonts to level-1 drop-downs — they
  inherit, which does not double-scale. "Do for level 2 what the framework does for level 1" is a
  false analogy, and it was the reasoning error.

Ruled out by measurement on real hardware: `DeviceDpi` on drop-downs reads 96 throughout (a red
herring), and `RescaleConstantsForDpi` does **not** touch drop-down padding at all — padding is
derived from `ImageScalingSize` at layout time. The defect is a missing *layout*, not a missing
value. Five in-process harnesses all stayed green, because a synthetic `MenuStrip` recreates the
drop-down window where the real application caches it: **this cannot be reproduced off real
hardware.** The `ImageScalingSize`-propagates comment in `DpiScaling.ApplyImageScaling` is
hard-won, not an assumption.

Since #503 File, View, Tools and Help are submenus of the "..." button, so they are nested as well,
and the defect probably reaches all four of them now. That has not been looked at: it needs two
monitors with different scaling.

### A ToolStrip-hosted ComboBox recreates its window on a font change

The box measured here was on the Quick Connect toolbar, which is gone
([ADR-0062](adr/0062-remove-the-quick-connect-toolbar.md)), and the `--selftest` check that drove a
DPI change at it went with it. No strip in the application hosts a combo box now. The findings hold
for the next one that does.

Measured, and it crashed the application: moving the main window from a 200% monitor to a 300% one
died with `Win32Exception (1400)` - `ERROR_INVALID_WINDOW_HANDLE` - inside
`ComboBox.RecreateHandleCore`, reached from `Control.WmDpiChangedBeforeParent`. No application code
on the stack, and no connection needed. See [ADR-0029](adr/0029-no-autocomplete-on-the-quick-connect-box.md).

- **WinForms scales a control's font from inside `WM_DPICHANGED_BEFOREPARENT`, but only when that
  control has an *explicitly set* font.** An inherited font is left to follow its parent.
- **`ToolStripControlHost` gives every hosted control an explicitly set font**, so every hosted
  control is in that first category whether it wants to be or not. Measured: the quick connect box
  reads Segoe UI 9pt as its own font, and assigning `strip.Font` - which
  `DpiScaling.FollowDpiChange` does on every DPI change - reaches it and changes it (9pt to 18pt).
- **A `ComboBox` with `AutoCompleteMode` set recreates its window when its font changes; with
  `None` it keeps the handle.** Clean A/B on the real `QuickConnectToolStrip`: `SuggestAppend`
  recreated, `Suggest` recreated, `None` did not. This is the whole reason the crash was reachable.
- **The crash could not be reproduced without a real move between real monitors.** `--selftest`
  drives the genuine path in a genuine per-monitor-aware process - font scaled, window recreated,
  same as the failing machine - and it succeeds. So the recreation is necessary but not sufficient,
  and what the real move adds is still unknown. **The fix is confirmed on the affected machine
  even so**: with autocomplete gone, the 200%-to-300% move no longer crashes.

Three plausible explanations were **disproved**, and are recorded so the next attempt does not
spend itself on them:

1. Re-entrancy through `QuickConnectComboBox.SyncItemHeightToFont`. Setting `ComboBox.ItemHeight`
   does **not** recreate the handle - same HWND before and after.
2. Overflow reparenting. The recreation succeeds with the combo reparented into a
   `ToolStripOverflow`, whether that popup's own window exists or has been destroyed. Narrowing the
   form does not push the item into the overflow either, the strip being `Dock = DockStyle.None`.
3. `DpiScaling.FollowDpiChange`. The failing run's log has no `DPI follow-up` lines before the
   crash: the child's `WM_DPICHANGED_BEFOREPARENT` is handled before the form's `WM_DPICHANGED`,
   so the application's own sweep had not run yet.

**In .NET 10 there is no `Control._deviceDpi` field.** The cached DPI that
`WmDpiChangedBeforeParent` compares against is behind the internal `DeviceDpiInternal` property,
which is settable - that is how the selftest check on a hosted RDP control creates the inequality a
monitor move would, since a window that has not moved makes `GetDpiForWindow` answer the current DPI and WinForms take
its "nothing changed" early return.

### RDP display scale

Per MS-RDPEDISP, every constraint on `UpdateSessionDisplaySettings` **fails silently** — returns
`S_OK` and changes nothing:

- desktop scale factor must be 100–500
- device scale factor must be exactly 100, 140 or 180
- the width must not be odd
- both dimensions must be 200–8192
- **`ulPhysicalWidth`/`ulPhysicalHeight` are millimetres, not pixels.** The old code passed the
  pixel size, claiming a 1.9-metre monitor.

Hence `RdpDisplayScale`, a pure class with unit tests, and a log line recording exactly what was
sent.

#### A session created at 100% cannot reliably be rescaled

Reported from the target machine: connecting to a host **nobody is logged on to** gave a session
whose fonts stayed at 100% after logon, until the window was resized by hand. The values were
never wrong - a resize sends the same numbers the application already sent.

**Measured on the target machine, 2026-09-29**, over two rounds:

- Telling the session its scale through `UpdateSessionDisplaySettings` **after** it exists does
  not fix it. Not at `OnLoginComplete` (the original behaviour), and not at `OnConnected` before
  any desktop exists in the session either, with the resolution nudged two pixels so the host
  could not read the monitor layout as unchanged.
- **Declaring the scale before `Connect()` does.** See the next section. The session comes up
  scaled and nothing has to talk it into changing.

**Which mechanism defeats the post-connect route was never established.** Nudging the resolution
two pixels, to make the layout one the host could not read as unchanged, was tried during this
work and settled nothing either way - it is deliberately not in the code. The candidates, none of
them eliminated:

1. **The layout arrives while the desktop is being created.** A session's scale is session-wide
   state; a user desktop created after the change should pick it up, but one created *during* it
   need not.
2. **The host reads a resolution-identical layout as no change.** A monitor layout carries
   resolution and scale in one PDU, and after `SetResolution` the session already has the
   resolution being asked for, so every scale-only change is resolution-identical. Whether
   mstscax or the host also coalesces two layouts sent back to back is unknown, which is why
   nudging the resolution did not settle this either way.
3. **`Control.DeviceDpi` on the hosted `AxHost` reads 96 that early**, in which case both passes
   asked for `desktopScaleFactor 100` and correctly did nothing.

   **Observed since, consistent with candidate 2 (2026-11-18, #246):** after an undock from 200%
   to 150% with an automatic reconnect, the only request carrying `desktopScaleFactor 150` also
   carried the session's unchanged 3462x1915, and the text stayed at 200%. Docking back sent new
   sizes together with the new scale, and that took. Not a test of candidate 2: the size was wrong
   too, and the fix sends size and scale together, so the next undock says no more than whether
   that works.

   **Measured since, in a related form (2026-11-17):** `DeviceDpi` is a cache, updated only by
   DPI-change messages. The process started at 144 DPI, the window was then docked to a 192 DPI
   monitor, and a session opened afterwards read **144** from its new hosted control. It was
   declared, created and rescaled at 150% on a 200% screen. Every DPI read in `RdpProtocol` now
   asks Windows with `GetDpiForWindow` (`DpiScaling.WindowDpi`), and the pre-connect line logs the
   cached value alongside. `--selftest` ("Window DPI") makes the cache stale on purpose and checks
   the answer.

If it ever needs reopening: `Display scale [<session>]: <pass> pass at <n> DPI` names the pass and
the DPI it used, and `asked the session for WxH at n DPI (desktopScaleFactor ...)` says what went
out. Both are `DebugMsg`, and **debug is off by default** (ADR-0017) - the failing round above
proved nothing precisely because the run was not `mRemoteUG.exe --verbose`.

#### The extended-settings property bag takes the display scale - measured

The pre-connect route is `IMsRdpExtendedSettings.Property`, the bag mstsc drives from
`desktopscalefactor:i:` and `devicescalefactor:i:` in a `.rdp` file. Measured by `--selftest`
(`CheckRdpControl`) on **mstscax 10.0.26100**, on a control that has not connected to anything -
which is why this is measurable on a machine with no route to a server at all:

- `DesktopScaleFactor` and `DeviceScaleFactor` are both **accepted by name**, and read back the
  value that was set.
- **The value must be VT_UI4.** A boxed `int` throws `COMException 0x80004005` (E_FAIL). So the
  `uint` in `RdpProtocol.SetDisplayScale` is load-bearing, and the selftest re-measures it on
  every run rather than trusting this paragraph.
- The interop declares the setter as `set_Property(string, ref object)`, so the C# indexer does
  **not** bind and it must be called as a method with an explicit `ref`. Pinned by
  `AxInteropSurfaceTests.TheExtendedSettingsBagTakesItsValueByReference`.

An unknown name in that bag throws, which is the whole reason the restraint above
`SetRedirection` exists; ADR-0028 spends it on these two names and no others.

#### `DesktopWidth`/`DesktopHeight` lag behind `UpdateSessionDisplaySettings` - measured

They report the size the session has *taken*, not the size it was last *asked for*, and the
difference lasts hundreds of milliseconds. Measured on mstscax 10.0.26100, from a `--verbose`
log of a laptop docked from a 150% panel to a 200% monitor. Times are seconds into the minute:

| Time | Request | Size |
|---|---|---|
| 55.388 | resize | 3604x1940 |
| 55.871 | resize | 3604x1929 |
| 56.094 | resize | 4364x2254 |
| 56.103 | `DesktopWidth`/`DesktopHeight` read | **3604x1940** |

That is two requests behind, and about 700 ms after the one it reported. So these properties cannot
be read as the size a session is about to have. A pass that sent them as such, the `DpiChanged`
rescale, took the session back to a stale size and left it smaller than its Tab
([ADR-0028](adr/0028-declare-the-display-scale-before-connecting.md), amendment of 2026-11-17).
Whether they ever catch up with the last request was not measured: the log has no later read.

#### Anchored controls in a connection window outgrow it on a DPI change - measured

On the same dock, once the stale pass above was fixed, the session was sized to **4425x2254 on a
3840x2160 monitor**, and the remote desktop was cut off at the right and bottom. The
`Hosted control [...] is now WxH` Debug line showed where that size came from. At 200%:

| | Size |
|---|---|
| connection window client | 3575x1971 |
| its tab page | **4428x2266** |
| interface control / RDP control | 4425x2254 |

The connection window had the right size, but the tab control inside it did not. It had grown about
1.22x wide and 1.17x tall from its size at 150%, which is the ratio of the 12pt to the 9pt font and
not the DPI ratio. `ConnectionWindow` scales by font, and its tab control was placed by **anchors**,
so the font change of the DPI follow-up scaled it past the window it sits in, and nothing brought it
back. The `InterfaceControl` inside each tab was anchored the same way. A font change alone left it
2x12 pixels short of its tab page (`ConnectionWindowFontScalingTests`, red before the fix), and in
`--selftest` it was 3x23 short.

Both are now docked to fill (`DockStyle.Fill`), and every link in the chain matches exactly.

What is **not** reproduced here is the overflow itself. Neither a font change on an embedded
connection window nor `--selftest`'s forced DPI messages ("DPI change on a hosted RDP control")
made the anchored tab control larger than its window. The real monitor move adds something those
leave out. Docking removes the anchors any such scaling acts on, so the fix does not depend on
knowing what that is; the next dock with `--verbose` is the proof.

Since ADR-0063 the tab control is gone; `SessionPages` holds the pages and is docked to fill as well.

What guards it, and how far:

- `ConnectionWindowFontScalingTests` asserts the session panel *equals* its tab page and
  `SessionPages` fills the window, after a font change in both directions.
- The self-test check asserts every link from the main window down as an equality: the connection
  window fills the session area, `SessionPages` the connection window, the session panel its tab
  page, the RDP control the session panel, and the RDP control's own window matches the size it
  reports. It also asserts that the main window took the suggested rectangle, so that each of its
  two scenarios ("window grows", "window keeps its size") ran as labelled, and it runs the main
  window's posted DPI follow-up. Each assertion failed against a
  deliberately broken build: the session panel anchored again, the tab control anchored again, and
  the main window started larger than the screen.
- Neither connects, so neither reaches the session resize itself; the check says so in its report.
  That a size change of the hosted control is handed to the resize is pinned by
  `ProtocolBaseHostedControlSizingTests`.

Until 2026-11-18 the self-test check guarded less than this section said. It asserted only that
the RDP control was *no larger* than its tab page, which passes for a panel a few pixels short, and
its main window started at 1600x1000. Windows keeps a window within the screen, so the window that
was meant to grow could not: on the CI runner's 1024x768 placeholder display both scenarios printed
the same numbers, and on a 1722x1011 display it was asked for 2162x1385 and got 1748x1039. It now
starts at three fifths of the work area. And it never ran the DPI follow-up, because it has no
`FrmMain`; the follow-up's sweep is now `FrmMain.FollowDpiChangeIn`, which the check posts from
its stand-in's `DpiChanged` the way `FrmMain` does.

**A session must follow its hosted control, not only the connection window.** Measured on the next
dock, with the layout docked: the resize sent 3572x1927. Then the DPI follow-up re-measured the tab
strip for the 12pt font, 12 px taller, and the hosted control went to 3573x1915 while the connection
window kept its 3581x1971. Sessions followed only the connection window's `Resize`, so nothing was
sent, and mstscax showed scrollbars for the 12 px. The hosted control's own `SizeChanged` now
resizes the session too, posted so that the in-between sizes of one DPI change (4723x2467 and
3858x2142 in that log) collapse into the size it settles at.

PuTTY had the same gap, and was fixed later. It has no hosted control, and the `Resize` it makes on the DPI change
runs before the tab strip is re-measured, so it kept the panel size from before:
24 px too tall in `PuttyBaseFollowsItsTabTests` (9pt to 12pt at 96 DPI). `PuttyBase` now follows
the `InterfaceControl`'s own `SizeChanged` the same way, posted, left to the connection window
during a drag and caught up at `ResizeEnd`. Not yet confirmed by a lab dock.

Possibly the same cause: the PuTTY undock report below (sessions at about two thirds of their
panel after 200% to 150%) is this mechanism in reverse. The asymmetry recorded there, with existing
sessions unaffected, is not explained by it, so this is a lead, not a finding.

### .NET 10 ignores bounds assignments on an in-place AxHost

`Size`, `Bounds`, `SetBounds` and `Width`/`Height` all return without changing anything and
without throwing, once the hosted ActiveX control is in place. .NET Framework 4.8 honoured every
one of them. **Docking is the only thing that still resizes such a control**, so the RDP control
is `Dock = DockStyle.Fill` in `ProtocolBase.Initialize` and **must not be given an `Anchor`**
(setting `Anchor` clears `Dock`).

This silently broke automatic RDP resizing: the control never changed size, so `ResizeEnd` saw
the size captured at `ResizeBegin`, and no guard in `ReconnectForResize` was ever reached to log a
reason. Pinned by `ProtocolBaseHostedControlSizingTests`, which **needs a real ActiveX control** —
a `Panel` resizes either way and passes against the bug.

---

## PuTTY hosting

See [ADR-0023](adr/0023-host-stock-putty-as-a-maximised-child.md).

**PuTTY puts its caption back on every `SIZE_RESTORED`.** In `windows/window.c` (PuTTY 0.85;
PuTTY-CAC is identical) the `WM_SIZE` handler calls `clear_full_screen()` whenever `wParam ==
SIZE_RESTORED`, and that function ORs `WS_CAPTION | WS_BORDER` back in, re-adds `WS_THICKFRAME`
unless the session disables resizing, and calls `SetWindowPos(SWP_FRAMECHANGED)`. Stripping
those styles from a non-zoomed PuTTY window is therefore a no-op: the `SWP_FRAMECHANGED` that
applies the strip changes the client size, Windows sends `WM_SIZE(SIZE_RESTORED)`, and the
caption is back before `SetWindowPos` returns. `890b245` shipped exactly this, and the title bar
was drawn inside the tab.

- **`is_full_screen()` is `IsZoomed(hwnd) && !(style & WS_CAPTION)`.** A maximised window
  receives `SIZE_MAXIMIZED`, which never touches the style; in that state `reset_window` sizes
  the terminal to the client area and centres it, and `wintw_request_resize` returns without
  resizing the window. Hence `HostedPuttyWindow.Adopt`: strip, `SetParent`, `SW_MAXIMIZE`, and
  nothing that sends a `WM_SIZE` in between.
- **Reconfigure (`IDM_RECONF`) re-evaluates the styles** from the session settings, using the
  full-screen scrollbar option and clearing `WS_THICKFRAME` while `is_full_screen()`. The
  maximised state survives it; a `SW_RESTORE` (PuTTY's own Alt+Enter toggle) does not.
- **Read back, do not assume.** `HostedPuttyWindow.Describe` reports style, parent and zoom
  state; a session logs it after its first `Resize` and warns if the caption is present, and
  `--selftest` fails on it. The self-test also types into the hosted PuTTY and reads the
  keystroke back off the loopback connection.
- **`SetParent` can itself be the source of the `SIZE_RESTORED` that undoes the strip**,
  contradicting the "nothing sends a `WM_SIZE` in between" reasoning above. Measured with a
  50-run loopback harness outside this repo (real PuTTY 0.85, `Adopt` called exactly as
  `PuttyBase.Connect` calls it): 2/50 runs read back a window that was zoomed (`ShowWindow`
  had run) *and* captioned — style `0x15EF0000` against the clean `0x152B0000`, which is exactly
  the pre-adopt style OR `WS_MAXIMIZE`. Since `SIZE_MAXIMIZED` never touches the style, the only
  way to end up zoomed-with-caption is a `SIZE_RESTORED` landing on PuTTY's thread between the
  style strip and the `SW_MAXIMIZE` call, and `SetParent` is the one step in between that can
  itself change what Windows considers the window's maximized geometry. This is the user-visible
  "PuTTY session has a window border, maybe 10% of the time" defect. `HostedPuttyWindow.Adopt`
  now reads the state back after maximizing and, if the caption is present, repeats the strip and
  the maximize once — not `SetParent`, which only runs once and is not exposed to the race again.
  Re-running the same harness with the retry in place: 0/150. See
  [ADR-0031](adr/0031-retry-the-putty-chrome-strip-once.md) (proposed).

### Focusing a hosted PuTTY during an activation takes the foreground from the click

Measured in the lab with build 2.1.1.429 and `--verbose` (#269). Activating the main window
from another program delivers `WM_WINDOWPOSCHANGED`, then `WM_ACTIVATEAPP`, then
`WM_ACTIVATE` - `WA_CLICKACTIVE` for a click, `WA_ACTIVE` otherwise. Before them, a
`WM_MOUSEACTIVATE` reaches the main window for a click on the Tab strip, the connection tree or
the frame, but **never for a click on the menu bar (`msMain`)**: the strip answers it itself.
`WM_WINDOWPOSCHANGED` therefore cannot tell a click on the menu bar from Alt+Tab.

It used to focus the selected session there. For a hosted PuTTY that is `SetForegroundWindow`
on another process's window: the main window logged `WA_INACTIVE` straight after, then the
click activation, which ended with no focus and PuTTY in the foreground. The click was lost.
The same click with an RDP Tab selected ends with the focus on `msMain` and the foreground in
the main window, since the RDP control is a child window of this process.

So `FrmMain` holds a PuTTY session's focus back from `WM_WINDOWPOSCHANGED` and posts it: a
`WA_CLICKACTIVE` on a control of the main window drops it (the click decides), a
`WA_INACTIVE` drops it, anything else lets it run once the activation is through. An RDP
session is still focused at `WM_WINDOWPOSCHANGED`. That the three messages arrive within one
dispatch, before the posted focus runs, is inferred from the log's order and timing (1-5 ms
apart), not measured directly.

### A hosted PuTTY never hears of a DPI change

Reported on build 2.1.1.408: a PuTTY Tab opened at 150% kept 150% text after a dock to 200%,
until reconnected (#262). Windows documents `WM_DPICHANGED` as sent to top-level windows, and a
reparented PuTTY is not one; the report fits that, but it was not measured here (one monitor). Fixed by sending it the message ourselves
([ADR-0044](adr/0044-tell-hosted-putty-its-dpi.md)).

**Read in source** (PuTTY 0.85, `windows/window.c`; tartarus.org was not reachable from here, so
read from the GitHub mirrors `AHinMaine/putty` and `drolevar/putty` at the `0.85` tag, commit
`a3cce3a4`; the file is byte-identical in both):

```c
case WM_DPICHANGED:
  wgs->dpi_info.cur_dpi.x = LOWORD(wParam);
  wgs->dpi_info.cur_dpi.y = HIWORD(wParam);
  wgs->dpi_info.new_wnd_rect = *(RECT*)(lParam);
  reset_window(wgs, 3);
```

- The DPI comes from `wParam`, not `GetDpiForWindow`. `lParam` **is** dereferenced, always.
- `reset_window(wgs, 3)` rebuilds the fonts at `cur_dpi` (`font_height = -MulDiv(height,
  cur_dpi.y, 72)`). If the window `IsZoomed`, as `Adopt` leaves it, it returns before the RECT
  is used: the window keeps its size and, with the default "change the number of rows and
  columns", `term_size` fits the grid to it. Only a non-maximised PuTTY moves to the RECT.
- Nothing else re-reads the DPI. `init_dpi_info` runs once at startup and only while `cur_dpi`
  is 0, so `IDM_RECONF` (Change Settings) does not pick a new DPI up either.

**Measured** with a throwaway probe (not in the repo) against the real PuTTY 0.85, telnet to a
loopback listener that reads PuTTY's NAWS (columns x rows), hosted as `Adopt` hosts it, in a
1400x900 panel, 192 DPI machine:

| Sent | Terminal (NAWS) | Window in panel |
|---|---|---|
| none (started at 192) | 85x29 | 0,0 1400x900, zoomed, no caption |
| `WM_DPICHANGED` 144 | 113x40 | unchanged |
| 192 | 85x29 | unchanged |
| 144, then 192 again | 113x40, 85x29 | unchanged |

85/113 is 0.75 = 144/192: the font follows the DPI, and the window stays put. Screenshots showed
the same 40-character line at 480 and 640 pixels. A later `MoveWindow` kept the new font (72x26
in 1200x800 at 192). `SendMessageTimeout` returned in 1–2 ms.

**The RECT is marshalled into PuTTY's process.** Measured three ways:

- A *non-maximised* PuTTY, sent the RECT `333,177` from our process, moved to exactly `333,177`.
  It read our values, not whatever lives at that address in its own memory.
- An `lParam` of `0x10`: `SendMessageTimeout` failed in the sender (returned 0), PuTTY carried
  on untouched. The copy is made on our side, before PuTTY runs.
- `PostMessage(WM_DPICHANGED)` fails with `ERROR_MESSAGE_SYNC_ONLY` (1159), which user32 reserves
  for messages whose pointer parameters it copies. (`SendNotifyMessage` returned false with
  last error 0; not explained.)

Assumed, not measured: that every Windows build marshals it. Only this machine's build was probed;
`--selftest`'s "PuTTY hosting" check sends 3/4 the DPI and back to a hosted PuTTY and fails if it
exits or leaves its place, so a build that stopped copying the RECT would show there. Not
measured: a real dock, PuTTYNG (sent the same message, untested), and a hung PuTTY (the send uses
`SMTO_ABORTIFHUNG` with a 1 s timeout).

**NETworkManager does the same** (PR #3352, merged 2026-03-04, still on its `main`):
`TrySendDpiChangedMessage` allocates the RECT in its own process with `Marshal.AllocHGlobal`
and calls plain `SendMessage(hWnd, WM_DPICHANGED, wParam, lParam)`. It does not address the
pointer question; it relies on the same marshalling. It also sends one right after embedding
when PuTTY's `GetDpiForWindow` before `SetParent` differs from the panel's. That is not done
here, and might bear on the undock report below.

A PuTTY exiting with code 0 while the self-test sent it the message was a closed connection, not
the message: the keyboard check before it closes the raw connection, and PuTTY exits with it.

### Undocking to a different-DPI monitor — reported, not yet measured

Uwe reported this; it has not been reproduced here, and there is no multi-monitor, mixed-DPI
hardware on this machine to reproduce it on. Recorded as told, not guessed at:

- mRemoteUG was running on an external monitor at 200% scaling.
- The laptop was undocked, leaving only its own panel, at 150% scaling.
- A *new* stock PuTTY session opened after the undock filled only about two thirds of the panel.
- Sessions that were already open at the time of the undock kept their correct size. Only a
  session opened fresh, after the monitor changed, was affected.

That last fact rules out the two explanations that looked most likely from the code alone:

- **Not `HostedPuttyWindow.Adopt`'s `MoveWindow` being DPI-virtualized against a lower-than-PMv2
  child.** If the coordinates this process hands to `MoveWindow` were being scaled down before
  reaching a system-aware or unaware PuTTY, every call to it would be affected equally — the one
  `InterfaceControl.OnDpiChangedAfterParent` → `PuttyBase.NotifyDpiChanged` → `Resize` makes for
  an *existing* session when the monitor changes, and the one `PuttyBase.Connect` makes for a
  *new* one. Only the second is reported broken.
- **Not a stale `InterfaceControl.Size` left over from before the undock.** A newly constructed
  `InterfaceControl` reads `Parent.Size` (the tab page) at construction time, after the tab page
  has already been docked and laid out on the new monitor - there would be nothing stale for it
  to inherit.

Both point at something specific to the sequence a *new* stock PuTTY process goes through that
an existing, already-adopted one does not: `HostedPuttyWindow.Adopt`'s strip → `SetParent` →
`SW_MAXIMIZE`, run for the first time on a window that PuTTY (unaware or system-DPI-aware, per
above) has just placed and sized for itself before this process ever touches it - against a
system DPI that may not match the monitor the undock has left the window on. That is a
hypothesis, not a finding: it fits the one fact gathered so far, but nothing here can exercise a
real monitor-topology change to test it.

`PuttyBase.LogHostedWindow` now reads the hosted window's actual bounds back with
`NativeMethods.GetWindowRect` - called from this (per-monitor-aware) thread, so, unlike a call
made by an unaware or system-aware thread, it is not itself DPI-virtualized - and logs a Warning
if they do not match the panel `Resize` asked for. The next time this is reproduced, that line
(or its absence) settles which half of the hypothesis was right: an actual rect smaller than the
panel means Windows did not honour the requested size for this child; a matching actual rect
means `InterfaceControl`'s own size was already wrong by the time `Resize` ran, which points back
upstream, to the tab and panel layout instead of to the PuTTY adoption sequence.

**A `WS_CHILD` window cannot take the keyboard from another process.** Keystrokes are delivered
to the focus window of the thread that owns the *foreground* window, and a child window can
never be the foreground window. With `WS_CHILD` set on the reparented PuTTY,
`SetForegroundWindow(putty)` left the foreground on a window of this process (measured: the
self-test's host form) and PuTTY never received `WM_SETFOCUS` — its cursor stayed hollow and
typing went nowhere. Without `WS_CHILD` the same call makes PuTTY's window foreground, its thread
reports it as `hwndFocus` in `GetGUIThreadInfo`, and a typed `x` + Enter arrives on the raw
connection. PuTTY does not call `SetFocus` on itself, so it cannot rescue a child window by
being clicked either. Hence `HostedPuttyWindow.Adopt` leaves the window top-level with a parent,
which `SetParent`'s documentation advises against and which this application did for years.

- **`GetParent` returns null for such a window.** It answers only for `WS_CHILD` windows and
  returns the owner otherwise; the parent set by `SetParent` is read with
  `GetAncestor(hwnd, GA_PARENT)`. The first readback used `GetParent` and reported a
  successful reparent as a failure.

**The Chocolatey `putty.exe` cannot be hosted.** `C:\ProgramData\chocolatey\bin\PUTTY.EXE` is a
ShimGen shim (`is gui? True, wait for exit? False`): it starts the real binary under
`lib\putty.portable\tools` in a separate process and exits. `Process.MainWindowHandle` on the
shim never finds a window and `Exited` fires at once. `PuttyPathProvider` finds the shim first
because it is on PATH; point `CustomPuttyPath` at the real executable
(`putty.exe --shimgen-noop` prints it).

- **The PuTTY the shim starts is out of reach.** Once the shim has exited, the session holds a
  `Process` for the shim only; `CleanupProtocolResources` kills that one if it is still running,
  so a failed connect left the real PuTTY open, logged in with `-l`/`-pw` (#250). The shim is now
  refused by `PuttyPathProvider.GetUnusableReason` before anything starts, using the same
  version-resource check as the self-test (`IsLauncherShim`). The target path is embedded in the
  shim as a UTF-16 string relative to the shim's folder (`..\\lib\putty.portable\tools\PUTTY.EXE`
  here), but the format is ShimGen's and undocumented, so it is not parsed.

### PuTTY Profiles and the registry notification

**Saving one profile in PuTTY produces a storm of notifications, not one.** PuTTY writes each
setting as its own `RegSetValueEx` under the session's key, so with `REG_NOTIFY_CHANGE_LAST_SET`
and a subtree filter a single save signals dozens of times. Measured by writing 40 values to one
key in a tight loop: 40 writes, and the kernel signals enough of them that handlers overlap.

**`RegNotifyChangeKeyValue` re-armed before the handler runs fans out across the thread pool.**
The registration is one-shot and has to be renewed on every callback, and renewing it *before*
raising is the only way not to lose a change that happens while a handler runs. The consequence
is that each renewal can fire on a fresh pool thread while earlier handlers are still going:
measured **6 and 8 concurrent raises** of one `Changed` event for the 40-value burst above
(`RegistryKeyChangeWatcher`, 15–20 ms per handler). That is not a race the handler can be written
around — a handler for a "something under here changed" edge re-reads the whole key by definition
and is never re-entrant — so `RegistryKeyChangeWatcher` serialises raises itself and folds changes
arriving mid-run into one further run. The same burst then collapses to **2 handler runs**.

This is what crashed the application: `PuttySessionsManager.AddSessions` ran on several pool
threads at once, each mutating and enumerating the same `RootPuttySessionsNodeInfo.Children`
list, and the process died with `InvalidOperationException: Collection was modified; enumeration
operation may not execute` the moment a host was saved in PuTTY. Three separate stacks were
logged in the same millisecond — one in `ConnectionTree.RebuildChildren` on the UI thread, one in
the `Sessions` getter, one in `ContainerInfo.SortOnRecursive`.

**The refresh cannot be fixed with a lock.** `AddSession` raises a collection-changed event whose
`ConnectionTree` handler calls `Control.Invoke`, which blocks until the UI thread runs it. A
background thread holding a PuTTY gate across that `Invoke`, with the UI thread wanting the same
gate to read `Children`, deadlocks — and a wedged UI thread freezes the whole desktop
([ADR-0005](adr/0005-park-rdp-controls-before-disposing.md)). The refresh is marshalled onto the
UI thread instead, which removes the shared-state problem rather than guarding it.

**`SynchronizationContext.Current` is a `WindowsFormsSynchronizationContext` on the self-test's
thread**, so `CoalescingDispatcher` captures a usable context there. But **nothing pumps messages
during a self-test run**: a posted callback only arrives if the probe calls `Application.DoEvents()`
itself. The self-test's `PuTTY session watcher` check reports the burst's run count and peak
concurrency, and fails if a burst ever raises on more than one thread.

### `-pwfile`: when PuTTY reads the password file

**PuTTY reads `-pwfile` while it processes its command line, before it creates any window.**
Measured with stock PuTTY 0.85 against `127.0.0.1` port 1, where nothing listens (#291):

- With a file that does not exist, PuTTY shows a "PuTTY Command Line Error" box saying
  `unable to open password file '<path>'`, and no terminal window is ever created.
- With an existing file, readable by the current user only, deleted the moment
  `Process.MainWindowHandle` turned non-zero, PuTTY went on to the connection (here "Network
  error: Connection refused") and did not complain about the file.
- `Win32_Process.CommandLine` showed `-pwfile` and the path, and not the file's content.

So `PuttyBase.Connect` deletes the file once it has the window handle. What the probe does not
show is a logon: nothing on this machine speaks SSH. The format is from the source, not
measured: cmdline.c opens the file with `f_open(fn, "r", false)` and takes
`chomp(fgetline(fp))`, the first line without its line ending and with no character-set
conversion (PuTTYNG's v0.78 tag; PuTTY's own manual, section 3.11.3.8, says "the first line of
text in that file"). mRemoteUG writes it as UTF-8 without a byte order mark.

**There is no command-line fallback.** `-pwfile` arrived in PuTTY 0.77, and PuTTYNG has it from
its v0.78 tag. `PuttyPathProvider.GetUnusableReason` refuses anything below those, any build
whose version cannot be read, and KiTTY, Xming's PuTTY or an unrecognised executable, for every
connection and before anything is started. The version is the numeric file version: PuTTY 0.85
carries 0, 85, 0, 0, while its FileVersion string reads "Release 0.85 (with embedded help)".

### How PuTTY splits its command line

**PuTTY 0.85 receives what `ProcessStartInfo.ArgumentList` quotes, one value per item.** Measured
(#313) by starting stock PuTTY 0.85 from .NET through `ArgumentList`, against a loopback listener,
with a saved session `probe313 say "hi" x\`, a user name `dom\u s"e"r ü\` and a `-pwfile` path
with spaces and an `é` in it:

- The process's command line, read back and split with `CommandLineToArgvW`, gave back exactly the
  items that went in.
- `-rlogin`: the saved session's `WinTitle` became the window title, so `-load` named that session;
  the rlogin handshake carried the user name byte for byte, as UTF-8.
- `-ssh`: PuTTY connected and sent its version string, so it had read the password file. With the
  file deleted first, the error box quoted the whole path, spaces and `é` included.
- `-pwfile` with any protocol but SSH is refused with "the -pwfile option can only be used with
  the SSH protocol". `PuttyBase` adds it on the SSH path only.

The quoting this replaced put quotes only around values with a space, so a tab split a value in
two; nothing else differed for the values above.

---

## When a form is on screen during Load

Measured on .NET 10 with a probe form, reading `IsWindowVisible` (WS_VISIBLE on the window
itself) at each step. `Control.Visible` is no guide here: it reads `true` throughout `Load` in
every case below.

| Form | On screen when Load starts | On screen during Load |
|---|---|---|
| Normal, nothing assigned | no | not until Load returns |
| Normal, `WindowState` assigned in Load | no | **from that assignment on**, even when assigning `Normal` to a form that is already Normal |
| `WindowState = Maximized` set before the handle exists | **yes** | yes |

So the handle exists during Load, but WinForms only shows a Normal form after Load returns,
unless something calls `ShowWindow` first. Assigning `WindowState` once the handle exists does
exactly that. A form created maximized is shown before Load runs.

`Opacity < 1` does not change any of this. The window is still shown; it is layered
(`WS_EX_LAYERED`) and transparent. Windows draws a layered window's frame without the
compositor, in the Windows 7 Basic style. Taking `Opacity` back to 1 removes the layered style
from a window that is already on screen. For the main window this showed as a half-second
window at the restored size with that old frame, in front of the maximized one (#280).

Two more facts from the same probe:

- **Bounds assigned to a maximized form go to its restore bounds.** `Location` and `Size` set in
  Load on a form that is already maximized change `RestoreBounds` and leave the maximized
  `Bounds` alone. A later restore to Normal lands at them.
- **Posted messages run before the first paint.** A callback posted with `BeginInvoke` from Load
  runs before the window's first `WM_PAINT`, because Windows delivers posted messages ahead of
  paint messages. Posting slow work "so the window paints first" does not make it paint first.
  Calling `Update()` at the start of the callback does.

The three visibility rows are pinned by `FormVisibilityDuringLoadTests`, which skip on the CI
runner: in its session a form is not visible even after `Show()`, so they only measure on a
desktop. Why the main window
takes its state last is in [ADR-0046](adr/0046-show-the-main-window-by-maximizing-it-last.md).

---

## Dark mode

See [ADR-0009](adr/0009-system-colour-theme-at-startup.md).

- **`Application.SetColorMode` does no native re-theming.** It re-points `SystemColors` and
  notifies `SystemEvents`. `SetWindowTheme`, the DWM title-bar call and
  `TVM_`/`LVM_SETBKCOLOR` all run at handle creation and nowhere else.
- **It is not experimental in .NET 10.** WFO5001 was removed; the only `[Experimental]` left in
  `System.Windows.Forms.dll` 10.0.12 is WFO5003 on `IAsyncDropTarget`. Nothing to suppress.
- **`ToolStripManager.RenderMode` reports `Professional` while handing out a
  `ToolStripSystemRenderer`.** Trust the renderer, not the property. Only
  `ToolStripSystemRenderer` has a dark variant.
- **A `SystemColors` value is a handle resolved on every read**, so it follows the theme even
  when cached in a field. Only literal colours freeze.
- **A native colour read-back that disagrees with the managed one usually means nothing.**
  `LVM_GETBKCOLOR` returns 0 and `TVM_GETTEXTCOLOR` returns `CLR_NONE` in a *light* run too,
  where both controls are plainly correct — they mean "nobody set one". The real failure signal
  is a background that stays *light* while dark mode is on.

### The RDP control's connecting page is white, and stays white

`mstscax` fills its whole client area pure white (`#FFFFFF`) and draws `ConnectingText` on it.
Measured on 10.0.26100 in a process with `Application.SetColorMode(Dark)` already applied:

- It is white **before `Connect()` is ever called** — from the moment the OCX has a window.
  So this is not a connection-time screen that could be avoided by connecting faster; it is what
  an idle RDP control looks like.
- **`AxHost.BackColor` is accepted, read back unchanged, and ignored.** Setting it to
  `#202020` before parenting or after `CreateControl()` both succeed, `BackColor` reads back
  `#202020`, and the client area stays `#FFFFFF`. The OCX never asks for the ambient colour.
- The mstscax type library has **no colour property other than `ColorDepth`** — nothing on
  `IMsRdpClient`..`IMsRdpClient10`, `IMsRdpClientAdvancedSettings`..`8`, or the non-scriptable
  side interfaces. There is nothing to set.

The only remedy is to put something themed in front of it: `UI\Controls\ConnectingOverlay`, a
sibling of the `AxHost` inside the `InterfaceControl`, added in `RdpProtocol.Initialize` (before
the handle wait, which pumps and is therefore where the white page is first painted) and removed
on `OnConnected`. Siblings clip against each other through `WS_CLIPSIBLINGS`, which WinForms sets
on every control, so the front one wins — measured with a real OCX underneath, by screen capture
rather than `DrawToBitmap`.

**`Control.DrawToBitmap` cannot measure this.** It walks the child controls and paints them in an
order of its own, ignoring z-order, so a control that is behind another is drawn on top of it. A
sibling-covering test written that way fails against correct code. Only a screen capture
(`Graphics.CopyFromScreen` over the control's screen rectangle) shows what the user sees.

Removed on `OnConnected` rather than `OnLoginComplete`: between those two events the OCX is
already showing the remote side — on a connection without NLA that is the server's own logon
screen, and covering it would hide a prompt the user has to answer.

---

## Task dialogs

See [ADR-0012](adr/0012-task-dialog-on-comctl32.md).

- **`TaskDialogButton.Yes` and friends return a fresh instance on every read**, so `Is.SameAs`
  never holds — but `==` is overloaded and compares **by value**. A command link labelled
  "Cancel" compares equal to `TaskDialogButton.Cancel`. Identify command links by their `Tag`
  *before* comparing against any standard button.
- **A fresh `TaskDialogPage` already has a non-null `Expander`, `Footnote` and `Verification`.**
  What decides whether they render is whether they have text.
- **Windows has no question icon for task dialogs.** Pass it as a custom icon
  (`new TaskDialogIcon(SystemIcons.Question)`).
- **`TaskDialog.ShowDialog` throws without visual styles and Common Controls v6.**

## A client area in the title bar

For [ADR-0063](adr/0063-tabs-in-the-title-bar.md). Measured on Windows 11 at 150% on one monitor, with
the application driven by posted messages; "read" means taken from Windows Terminal's source.

- **`Form.ClientSize` ignores an override of `SizeFromClientSize`**, but coming back from maximized or
  minimized uses it. Without the override the window comes back taller each time.
- **`Form`'s constructor already asks for the size**, so whatever the override uses must exist before
  `InitializeComponent`.
- **A maximized window hangs over the screen by the frame height on every side.** The default answer
  to `WM_NCCALCSIZE` takes that off, so an answer that puts the top back has to take it off again.
- **Pressing a drawn button that answers `HTMINBUTTON`, `HTMAXBUTTON` or `HTCLOSE` makes Windows draw
  its own old button there**, so the press must not reach `DefWindowProc` (read).
- **Hover needs `TME_NONCLIENT`.** To Windows the pointer is outside the client area over the caption
  and the buttons, so `WM_MOUSELEAVE` comes at once (read).
- **A right-click on the caption opened no system menu**, and neither did a `WM_CONTEXTMENU` sent
  alone. The frame opens it itself; Alt+Space works without help.
- **A window that covers the whole work area hides an auto-hidden taskbar for good**, so two pixels are
  left free on its edge while maximized (read; not tried here).

## Owner-drawn tab strip

The application no longer has a `TabControl`: since ADR-0063 the Tabs are drawn by a strip of its own.
What follows was measured on the native control before that, and is kept for the next one.


**A `TabControl` paints the strip around its tabs itself, and `DrawItem` never gets the chance.**
The owner-draw is called once per item with that item's rectangle, so the band beside the last tab,
and the padding above and below the row, are whatever comctl32 put there - the themed `Tab` parts,
which have no dark variant and which `Application.SetColorMode` does not re-theme. That is a light
band across a dark window, and no amount of work inside `DrawItem` reaches it.

- **Overriding `OnPaintBackground` is dead code here.** `TabControl` wraps `SysTabControl32` and
  does not set `ControlStyles.UserPaint`, so the framework never raises it. Setting that style
  would raise it *and* take item drawing away from comctl32, which is what sends the `WM_DRAWITEM`
  the owner-draw depends on.
- **Answering `WM_ERASEBKGND` is enough.** comctl32 draws the items and the pane border in
  `WM_PAINT` but does not fill the strip again, so the fill survives. Measured by removing the
  handler: the band goes back to the theme colour.
- **`TabControl.BackColor` is a constant.** Its getter returns `SystemColors.Control` whatever is
  assigned and its setter is empty - measured by assigning and reading straight back. So a fill
  painted with it is painting the theme's own colour back over the theme, which looks exactly like
  a fill that never ran. The control used here overrode the property with a real backing field, and
  that was also the only way the painting can be tested: in a light process the themed band and
  `SystemColors.Control` are both `#F0F0F0`, so asserting the band *is* `Control` passes just as
  well against the defect.

**How comctl32 sizes an owner-drawn Tab in `SizeMode.Normal`, measured for #261** (9pt and 18pt
Segoe UI, against `GetTextExtentPoint32` and `TextRenderer`):

- **Width = the GDI text extent of `TabPage.Text` + `Padding.X` on each side, and nothing
  else** - but never less than a minimum that grows with the font and the padding (84 px at 9pt
  with a 24 px padding, 174 at 18pt with 36), so a very short title gets spare room. No prefix processing: `"A&&B"` is measured as four characters, so a doubled
  ampersand leaves a gap of one `&` in a Tab the owner-draw shows `"A&B"` in.
  `TextRenderer.MeasureText` with `NoPadding | NoPrefix | SingleLine` gives the same extent to
  the pixel; without `NoPadding` it is wider, and text drawn with its default margins into the
  native rectangle gets cut.
- **`TabControl.Padding` recreates the window when assigned after the handle exists** - the
  handle changed on the assignment. With sessions hosted in the pages that is the teardown
  [ADR-0005](adr/0005-park-rdp-controls-before-disposing.md) keeps away from a live RDP control.
  `TCM_SETPADDING` sent directly keeps the handle, which is what this project did.
- **`TCM_SETPADDING` does not re-measure anything.** Every Tab kept its width until an item was
  set; setting any one Tab's `Text`, **even to the value it already had**, re-measured all of
  them. A font change re-measures by itself.
- **`ItemSize` with a width of 0 sets only the height** in `Normal` mode, and does not recreate
  the window.

So the connection window sent the padding, then assigned every Tab's display text again, on each
DPI change through either route and on every font change of the strip.

**`TabPageCollection.Remove` and `Insert` each leave a window where the native tab control and
the managed page list disagree by one.** `RemoveTabPage` drops the page from the managed list
*before* sending `TCM_DELETEITEM`; `InsertItem` sends `TCM_INSERTITEM` *before* adding to the
managed list. Inside either native call comctl32 may repaint synchronously, and with
`OwnerDrawFixed` that repaint reflects a `WM_DRAWITEM` for every native item - including the one
the managed list does not hold. Seen as `index ('1') must be less than '1'` from
`TabPages[e.Index]` in `DrawItem` while dragging a tab from second to first.

The follow-on failure is worse than the first. The `ThreadException` handler shows a modal
dialog, whose message loop delivers the pending `MouseUp` while the reorder is half done;
`SelectedTab` then indexes the managed list with the native selection and throws
`Index was out of range` from inside `get_SelectedTab`. **Nothing that runs during a
`TabPages` mutation may pump messages.**

`DrawItem` therefore ignores any index outside `TabPages.Count`; the native control repaints
once the counts agree. `WM_SETREDRAW` around the reorder would suppress the repaint instead,
but it clears `WS_VISIBLE` on the strip and everything under it, and what the hosted RDP
control makes of that is unmeasured - see [ADR-0005](adr/0005-park-rdp-controls-before-disposing.md).


---

## RDP session teardown

See [ADR-0005](adr/0005-park-rdp-controls-before-disposing.md) for the design this produced.

- **Disposing a control whose session is still up blocks.** `Connected == 0` at close: 44–73 ms,
  ten for ten. `Connected == 1`: 72–124 ms four times and **47.5 s** on the fifth.
- **`RequestClose()` does not separate the two cases.** It answers `controlCloseWaitForEvents`
  and the control raises `OnConfirmClose` ("go ahead"), which is not a disconnect. **Wait for
  `Connected == 0`, not for the event.**
- **A live RDP control still undisposed at process exit crashes the process.**
- **So does one that has merely been unparented.** Dispose it with its parent chain intact and
  exit is clean every time.
- **A wedged UI thread takes the whole desktop with it.** With `RedirectKeys` on,
  `SetRedirection` sets `KeyboardHookMode = 1`, so `mstscax` installs a low-level keyboard hook.
  Windows calls low-level hooks on the installing thread, so while that thread is not pumping,
  keyboard input serialises behind it **system-wide**.
- **`HostedControlCanBeDisposed` overrides must combine with `base`.** Replace rather than
  combine and the shutdown check silently stops applying.
- **`MessageCollector` runs its writers on the calling thread**, so code reporting a stuck UI
  thread cannot use it. See [ADR-0017](adr/0017-one-filtered-writer-for-every-log-line.md).
- **The control keeps the password it is given until told to forget it.** `RdpProtocol` resets it
  with `IMsTscNonScriptable.ResetPassword` in the release, once the session is down (#342).
  Microsoft documents the call as working only while the control is not connected, so it cannot
  be made at logon, and the application's own reconnect after a disconnect reuses the password,
  so not at the disconnect either. Measured here on mstscax 10.0.26100.8875: the cast from the
  `MsRdpClient11NotSafeForScripting` RCW to `IMsTscNonScriptable` succeeds although the coclass's
  managed interface list does not name it, and `ResetPassword` on a control that has never
  connected returns S_OK. On a control that has connected and gone down it is unmeasured. The RD
  Gateway password has no reset: `GatewayPassword` is write-only in the type library. So it is
  overwritten with `""` at the same point and under the same guard (#344). Writing `""` through
  `TransportSettings2` on a never-connected control returns S_OK; whether that discards mstscax's
  earlier copy cannot be observed from outside the control.
- **`AxMsRdpClient12` is not available on every Windows build** —
  `CLASS_E_CLASSNOTAVAILABLE`, and falling back to v11 is expected, not a fault.

---

## What an RDP session costs, and what a closed one gives back

Measured on this machine by instantiating `MsTscAx.MsTscAx.11` directly and reading properties
back, so none of it needed a reachable host.

- **An unconnected control costs ~0.3 MB.** Eight instances added 1.4 MB of private bytes
  between them. So a session's memory is not the `AxHost`, the interop wrappers or the managed
  heap — it is allocated natively at connect, by `mstscax`, and nothing on the managed side is
  proportional to it.
- **The bitmap caches are left at the control's defaults, and they are not small.** The fork
  sets none of these; the values below are what every session therefore gets:

  | Property | Default |
  |---|---|
  | `BitmapVirtualCacheSize` | 10 MB |
  | `BitmapVirtualCache16BppSize` | 20 MB |
  | `BitmapVirtualCache24BppSize` | 30 MB |
  | `BitmapVirtualCache32BppSize` | 40 MB |
  | `BitmapCacheSize` | 1500 KB |
  | `NumBitmapCaches` / `ScaleBitmapCachesByBPP` | 0 / 0 |
  | `BitmapPersistence` | 1 |
  | `ColorDepth` | 16 |

  Note the last two. `BitmapPersistence` defaults to **on** in the control and the fork turns it
  *off* (`RdpProtocol.SetProps`, from `CacheBitmaps`, default `False`) — but that property governs
  the cache persisted to disk, not the in-memory virtual cache above, which is never configured
  either way.
- **Session surfaces are sized in physical pixels since `PerMonitorV2`.** `SetResolution` takes
  `DesktopWidth`/`DesktopHeight` from `InterfaceControl.Size` on the default `FitToWindow`, and
  those are no longer virtualised to 96 DPI — see the DPI section above. A full-screen surface is
  15.8 MB at 3840×2160/16bpp and 31.6 MB at 32bpp, and `mstscax` holds several per session, so a
  4K panel at 150% costs roughly 2.25× what the same window cost while the process was
  DPI-unaware. That is the dominant term in the working set, and it is the price of ADR-0010 and
  ADR-0028 rather than a defect.

- **`AdvancedSettings2` … `AdvancedSettings8` are one COM object.** Fetched twice they are
  reference-equal, and every version returns the same `IUnknown`. The same holds for
  `SecuredSettings`/`SecuredSettings2` and for `TransportSettings`/`TransportSettings2`. Reading
  the pointers gives **four distinct objects in total**: those three plus the control. So the 43
  property-chain accesses in `RdpProtocol` produce three sub-interface RCWs, not forty-three and
  not eight. `IMsRdpExtendedSettings` is not among them — it is reached by casting the client, so
  it is the control's own RCW.
- **Releasing those three RCWs is safe, and the control survives it.** `FinalReleaseComObject`
  on each returned 0 references remaining; afterwards the control still read `ColorDepth`, still
  read *and wrote* `AdvancedSettings2.shutdownTimeout` through a freshly created RCW, and still
  released cleanly itself. `FinalReleaseComObject` hands back only the references the RCW itself
  took, so this is balanced rather than an over-release. This is what lets
  `RdpProtocol.ReleaseTheSessionsComReferences` exist: until those RCWs go, a contained settings
  object holds a reference on its container, so the native control and everything `mstscax`
  allocated for the session outlive `Control.Dispose()` and wait for a finalizer — and since
  nothing reports that native memory to the GC, an idle application may not run one for a long
  time. `_rdpClient` itself still must not be released: `GetOcx()` hands back the RCW the
  `AxHost` owns.

- **Server GC is not involved.** There is no `runtimeconfig.template.json`, no `app.config` and no
  GC property anywhere in the tree, so the process runs workstation GC with background GC on, as
  the SDK default for a `WinExe`. Nothing calls `GC.AddMemoryPressure`.

- **`ToolStripItemCollection.Clear()` disposes nothing, and neither does disposing an item reach
  its `Image`.** Worse for anyone testing it: **`ToolStripItem.IsDisposed` is only set when
  `Dispose` finds an `Owner`.** An item removed from its collection first and disposed afterwards
  is disposed, but reports `IsDisposed == false` for ever, which reads as a broken helper rather
  than a wrong order. Dispose while the item is still owned — that also removes it from the
  collection, so snapshot the collection first or the loop skips every other entry.

---

## Encryption

Connection files are AES-GCM through `System.Security.Cryptography.AesGcm`, at **ConfVersion 2.9**.
Anything older is refused by version in `ValidateConnectionFileVersion`, not read and partially
understood - see [ADR-0014](adr/0014-delete-rather-than-keep.md).

- **`AesGcm` accepts a 12-byte nonce and nothing else.** `AesGcm.NonceByteSizes` reports min 12,
  max 12, and a 16-byte nonce throws "the specified nonce is not a valid size for this
  algorithm". GCM itself allows any length, but a nonce that is not 96 bits has to be folded
  down with GHASH first, and the managed wrapper does not expose that. **`NonceBitSize` is
  therefore not a free parameter.**
- This is why the application carried `BCryptAesGcm`, 155 lines of `bcrypt.dll` P/Invoke, long
  after its stated reason (.NET Framework had no managed GCM) expired: bcrypt accepts any nonce
  length, and the file format used 16 bytes. Moving to the platform type meant changing the
  format, which is a one-way break, not a refactor.
- The envelope is **salt 16, nonce 12, ciphertext, tag 16**, base64-encoded.
  `AeadCryptographyProviderTests.EnvelopeIsSaltThenNonceThenCipherTextThenTag` asserts exactly
  that, so a change to either size fails there rather than in the field. Verified by
  reintroducing the defect: shortening the tag to 96 bits turns it red.
- **Every format this build writes, it can read.** `XmlRootNodeSerializer` writes `ConfVersion`
  and `XmlConnectionsDeserializer` refuses anything outside the versions it reads. Writing a
  version this build will not read makes every file it saves unopenable, and only on the next
  start. Until format 3.0 this was the stricter rule "exactly one version, written and read";
  [ADR-0051](adr/0051-connections-file-format-3-0.md) relaxes it so that a build can read 2.9 and
  3.0 while it writes either. Pre-2.9 and upstream files stay refused (ADR-0014). Since format 3.0
  step 2 (#324) the set read is {2.9, 3.0}, and `EveryConfVersionThisBuildWritesIsReadable` checks
  every profile the saver and the export build against it. Since step 3 (#325) both are read and
  written; see "Format 3.0 on disk" below.
- **`ConfVersion` has to stay in X.Y form.** Builds before format 3.0 step 2 parse it with
  `Convert.ToDouble`: `3.0` is above a 2.9 build's maximum and gets the incompatible-version
  dialog, but `3.0.0` throws a `FormatException` with no dialog, and `2.10` reads as 2.1 and is
  refused as a legacy file. Read from the code, not run against an older build. This build parses
  it strictly as X.Y (`ConfVersion`, a point or a comma, one digit after it), so anything else gets
  the incompatible-version dialog; `AFileAtAnUnsupportedVersionIsRefused` covers 3.1, `3.0.0` and
  `2.10`.
- **An unknown cipher, mode or key derivation name is refused by name** (`EncryptionNames`),
  never read as AES or GCM. Up to format 3.0 step 2 an unparseable `EncryptionEngine` or
  `BlockCipherMode` silently became AES/GCM, and `Enum.TryParse` also took `1` for Twofish. An
  absent attribute is still read as 2.9's AES or GCM, which every 2.9 file this fork wrote names.
- **The root `ConfVersion` alone says how to decode a value.** A 2.9 envelope starts with a
  random salt, so about one 2.9 value in 256 starts with any given byte, including the version
  byte a 3.0 envelope starts with. Telling the two apart by their bytes would misread some of them.
- **A decrypt failure on load is not always a wrong password.** `ConnectionsFileIsAuthentic`
  decrypts the `Protected` attribute and, when that throws, falls through to `Authenticate` and
  prompts. An envelope the build cannot parse therefore presents as a password prompt that
  cannot succeed - which is why the version gate exists and runs first.

### Format 3.0 on disk

What [ADR-0051](adr/0051-connections-file-format-3-0.md) left to the implementation (#325), as
`ConfVersion30FileCryptography` and `KeySlotXml` write it. The known-answer vectors in
`ConfVersion30FileCryptographyTests` were computed outside the code (Python's `hashlib` and `hmac`
for PBKDF2, NFKC and HKDF; `AesGcm` called directly for the envelope), and three committed files
under `Resources/Golden` pin the whole layout byte for byte.

- **The root** keeps `EncryptionEngine="AES"` and `BlockCipherMode="GCM"`, so an older build parses
  it and refuses it by version, and drops `KdfIterations` and `Protected`: the key slot carries the
  one, and its type replaces the other. Its children are one or more `KeySlot` elements, then
  either the connections (per-value) or one `EncryptedContent` element (full-file). The schema is
  `Schemas/mremoteng_confcons_v3_0.xsd`, in the same namespace as 2.9 (ADR-0024).
- **Subkeys** are HKDF-Expand with SHA-256 over the 256-bit file key, with the info
  `mRemoteUG/3.0|value` for the values and `mRemoteUG/3.0|document` for the document.
- **`<file-key id>`**, the third field of a value's associated data, is the first 16 bytes of
  HKDF-Expand(SHA-256, file key, `mRemoteUG/3.0|file-key-id`), in lowercase hex (32 characters).
  It is derived, never written to the file, and names the key without revealing it, so a value
  copied from a file with another key does not decrypt.
- **Envelope**, for values, the document and the slot's wrap alike: `0x03`, a 12-byte random nonce,
  the AES-256-GCM ciphertext, the 16-byte tag, base64 in the XML. A value's associated data is
  `mRemoteUG/3.0|AES-256-GCM|<file-key id>|<attribute name>`; the document's puts
  `EncryptedContent` in the last place. An empty value stays empty, as in 2.9.
- **Password slot:** `<KeySlot Type="password" Kdf="Pbkdf2HmacSha512" Iterations="…" Salt="…"
  WrappedKey="…" />`, a 16-byte salt, and the associated data
  `mRemoteUG/3.0|key-slot|password|Pbkdf2HmacSha512|<iterations>|<salt in base64>`. **Read range:
  100,000 to 10,000,000.** ADR-0051 sets the Options range (100,000 to 2,000,000) and the read
  ceiling but no read floor; the floor is the setting's, so every count this build can write is
  read and nothing weaker. A count outside it, or another KDF, is refused before any prompt.
- **Obfuscated slot:** `<KeySlot Type="obfuscated" WrappedKey="…" />`, wrapped under
  HKDF(SHA-256, `"mR3m"`, empty salt, `mRemoteUG/3.0|obfuscated`) with the associated data
  `mRemoteUG/3.0|key-slot|obfuscated`. Anyone can compute that key; the slot only tells the loader
  that no prompt and no derivation are needed. A slot that does not open fails the load as damaged,
  without a prompt.
- **Certificate slots** ([ADR-0056](adr/0056-certificate-key-slots.md), #327), as
  `CertificateKeySlots` and `KeySlotXml` write them:
  `<KeySlot Type="certificate" Method="…" Thumbprint="…" Subject="…" Certificate="…" KeyExchange="…"
  WrappedKey="…" />`, and for `Type="certificate+password"` also `Kdf`, `Iterations` and `Salt` as in
  a password slot, written after `KeyExchange`.
  - `Method` is `RSA-OAEP-SHA256`, `RSA-OAEP-SHA1`, `ECDH-P256` or `ECDH-P384`, compared exactly;
    anything else, PKCS#1 v1.5 included, is refused by name. `Thumbprint` is the SHA-1 thumbprint in
    uppercase hex, `Subject` the subject as Windows formats it; both must be what `Certificate` (the
    DER, base64) says, or the slot is refused.
  - `KeyExchange` is the RSA-OAEP ciphertext of a random 32-byte secret, or the ephemeral ECDH public
    key as a SubjectPublicKeyInfo. The ECDH secret is SHA-256 over the raw shared secret, which is
    what `ECDiffieHellman.DeriveKeyFromHash(…, SHA256)` and CNG's `BCRYPT_KDF_HASH` compute
    (`TheEcdhSecretIsSha256OverTheRawSharedSecret` checks it against the raw secret from the other
    side).
  - The wrapping key is HKDF-SHA256 with an empty salt over the secret (`certificate`) or over the
    secret followed by the 32-byte PBKDF2-HMAC-SHA512 password key (`certificate+password`), with the
    info `mRemoteUG/3.0|key-slot|certificate` or `mRemoteUG/3.0|key-slot|certificate+password`,
    pinned by known-answer vectors computed in Python. The wrap is the usual envelope with the
    associated data `mRemoteUG/3.0|key-slot|<type>|<Method>|<SHA-256 of the DER, lowercase
    hex>|<KeyExchange>`, followed by `|Pbkdf2HmacSha512|<iterations>|<salt>` for
    `certificate+password`.
  - The header MAC covers every attribute of a certificate slot like any other slot.
  - An "mRemoteUG XML" export ([ADR-0057](adr/0057-an-export-keeps-the-files-certificate-slots.md))
    writes these slots again around its own file key from the `Certificate` attribute alone, with
    the same `Method`, a new `KeyExchange` and a new `WrappedKey`; no private key is used.
  - The certificate's private key is found by thumbprint in `CurrentUser\My` and used through
    `GetRSAPrivateKey()` or `GetECDiffieHellmanPrivateKey()`. Measured here with certificates made in
    the tests: an ECDH certificate signed by a separate ECDSA issuer with its ECDH key attached by
    `CopyWithPrivateKey` opens; `CopyWithPrivateKey(ECDiffieHellman)` refuses a certificate whose key
    usage lacks key agreement ("The provided key does not match the public key algorithm").
- **Smartcards, from the documentation, not measured here** (no card on the development machine;
  the lab check on #327):
  - The smartcard KSP removes OAEP padding in software when a card can only do a raw RSA operation
    ([CARD_RSA_DECRYPT_INFO](https://learn.microsoft.com/en-us/previous-versions/dn468737(v=vs.85)),
    [PFN_CSP_UNPAD_DATA](https://learn.microsoft.com/en-us/previous-versions/dn468771(v=vs.85))).
    No page says which OAEP hashes that accepts; hence the fallback, chosen when the slot is added.
  - A CryptoAPI key comes back as `RSACryptoServiceProvider`, whose `Decrypt` takes PKCS#1 or
    OAEP-SHA1 only
    ([RSACryptoServiceProvider.Decrypt](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.rsacryptoserviceprovider.decrypt)).
  - A card's secret agreement offers the hash, HMAC, TLS-PRF and SP800-56A KDFs, not the raw secret
    ([CardDeriveKey](https://learn.microsoft.com/en-us/previous-versions/dn468718(v=vs.85))).
    `GetECDiffieHellmanPrivateKey()` returns null for a CNG key in the ECDSA algorithm group, so a
    card's signing key cannot hold a slot; its paired ECDH key can, if the card exposes it with a
    certificate.
  - `HasPrivateKey` only checks the certificate's key provider property, so a propagated smartcard
    certificate is listed and found with the card removed; the private key operation then fails or
    Windows asks for the card. Which of the two, and with which error, is for the lab.
- **Header MAC** ([ADR-0053](adr/0053-authenticate-the-format-3-0-header.md)): the root attribute
  `HeaderMac`, written last, is HMAC-SHA256 in base64 under HKDF-Expand(SHA-256, file key,
  `mRemoteUG/3.0|header-mac`). It covers every attribute of the root except itself and namespace
  declarations (`xmlns:mrng`, which the XML Infoset does not count as an attribute), and every
  attribute of every `KeySlot` child, slots in document order. An attribute outside the empty
  namespace is named `{namespace-uri}local-name`. **Canonical form:** a sequence of fields, each its
  UTF-8 byte length in decimal ASCII, `:`, then its UTF-8 bytes, nothing between fields:
  `mRemoteUG/3.0|header-mac`; `root`; the number of root attributes; each root attribute's name and
  value, sorted by name (ordinal, UTF-16 code units); `slots`; the number of slots; then per slot
  the number of its attributes and each name and value, sorted the same way. The length prefixes
  make it unambiguous without escaping. Example, pinned by
  `TheHeaderCanonicalFormIsTheKnownAnswer`:
  `24:mRemoteUG/3.0|header-mac4:root1:311:ConfVersion3:3.018:FullFileEncryption4:true4:Name15:Verbindungen ü5:slots1:11:24:Type10:obfuscated10:WrappedKey4:AA==`.
  The load checks it right after the file key is unwrapped, before the slots are removed or the
  document decrypted; a missing or different MAC fails the load with "has been modified". The MACs
  of the three committed fixtures were recomputed in Python from the fixture alone and match. A
  base64 MAC that differs only in its padding bits decodes to the same bytes and is accepted; that
  is the base64 encoding, not a weakness of the MAC.
- **Load time, measured on the development machine** (`ConfVersion30FileTests`, three runs each):
  500 connections, each with a password and a gateway password, load in 167-187 ms at 3.0 full-file
  and 210,000 iterations, one derivation. The same 500 at 2.9 per-value and 1,000 iterations, one
  derivation per value, load in 422-424 ms. A 2.9 file at a 3.0-like count would grow with
  values × iterations; 3.0's cost is one derivation whatever the size.
- **What a save writes.** A file read as 3.0 is saved as 3.0, keeping its file key and its slot
  while the password is unchanged, so an autosave derives nothing; a file read as 2.9 is saved as
  2.9 until it is upgraded; a new file follows the `ConnectionFileFormat` setting, `3.0` by default
  since the upgrade flow (#326). Only the exact value `2.9` there writes 2.9; anything else a
  hand-edited `user.config` holds writes 3.0. A changed password gets a new file key
  ([ADR-0052](adr/0052-a-new-file-key-when-the-password-changes.md)).
- **The upgrade flow (#326),** as `ConnectionsFileUpgrade` and `ConnectionsService` implement it:
  - Opening a 2.9 file (not an import, and not the load that follows `NewConnectionsFile`) first
    checks `ConnectionFileNeverUpgrade`, the paths answered "Never for this file", full paths
    joined by `|` and compared ignoring case; then `ConnectionFileUpgradePolicy` (`Ask`, the
    default, `Automatically` or `Never`; any other value is `Ask`). "Later", or closing the
    prompt, changes nothing and asks again on the next open.
  - The upgrade creates the 3.0 key first (a 2.9 password with broken Unicode fails here, before
    anything is written), then copies the file into `pre-3.0\<name>` next to it (a second upgrade
    adds the time to the name rather than overwrite a copy), then saves at once. A failed save puts
    the 2.9 cryptography back, so the next save writes what is on disk.
  - **The copy is never pruned.** A backup name format of `{0}.{1}.bak` gives the search pattern
    `confCons.xml.*.bak`, which matches a fixed name such as `confCons.xml.pre-3.0.bak` beside the
    file (measured: `TheRollingBackupNeverPrunesThePre30Copy` prunes such a file). A format that
    names a folder, such as `pre-3.0\{0}{1}`, makes `Directory.GetFiles` search that folder and
    match the copy itself (measured: the same test fails with the exclusion removed), so
    `FileBackupLookup` leaves the `pre-3.0` folder out by path, whatever the format. The default
    invariant `{1}` of `{0}.{1}.bak` contains `/` and `:`, so that format cannot write a backup at
    all; it only matters as a search pattern.
  - **Changing the 3.0 strength in Options re-wraps the open file's key** at the new count, with a
    new salt and the same file key, and saves (`ConfVersion30FileCryptography.WithIterations`).
    Only an explicit change does: a save otherwise keeps the file's own count, as ADR-0052 says.
    Changing full-file versus per-value saves the open 3.0 file in the new scope at once.
  - The "file without a password is only obfuscated" warning goes to the message collector once
    per `ConnectionsService`, that is once per session, on the first load or save of such a file.
- **The XML export** is 3.0 ("mRemoteUG XML"): a new file key of its own, a password slot under the
  file's password at the 3.0 strength, or an obfuscated slot, scoped as the 3.0 setting says.
  "mRemoteUG XML (2.9 compatible)" is the 2.9 export, per value at the 2.9 count, as every XML
  export was before.

---

## Versioning and assembly attributes

Measured on .NET 10 (SDK 10.0.401) while moving the version out of the tree and onto the git tags
— see [ADR-0030](adr/0030-derive-the-version-from-git-tags.md). Several of these are silent: the
wrong answer is a plausible-looking string, not an error.

- **The roaming `user.config` path is keyed on `AssemblyVersion`, and on nothing else.** Measured
  with a throwaway WinForms app carrying three deliberately different versions:

  ```
  AssemblyVersion        2.1.0.0
  FileVersion            2.1.0.123
  InformationalVersion   2.1.1-alpha.0.7+1a2b3c4d…9a0b

  ConfigurationManager.OpenExeConfiguration(PerUserRoaming).FilePath
      …\Roaming\<company>\<exe>_Url_<hash>\2.1.0.0\user.config      <- AssemblyVersion
  Application.LocalUserAppDataPath
      …\Local\<company>\<product>\2.1.1-alpha.0.7+1a2b3c4d…9a0b     <- informational version
  ```

  So holding `AssemblyVersion`'s fourth field at 0 is what keeps a user's settings in place
  across builds, and `Application.LocalUserAppDataPath` is a trap if the informational version
  moves — nothing in this application calls it.

- **`Application.ProductVersion` returns the informational version whole, `+` metadata
  included.** It is not trimmed at the `+`. A version of `2.1.1+g1a2b3c4d` therefore reaches any
  label bound to it complete with the commit hash.

- **`Application.ProductVersion` answers for the *entry* assembly, not the calling one.** Under
  the NUnit test host the entry assembly is `testhost.exe`, and the property returned `17.11.1` —
  the test SDK's version. Anything that wants *this* application's version has to read the
  attribute off its own assembly:
  `typeof(T).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()`.

- **The SDK appends `SourceRevisionId` to whatever `InformationalVersion` it is given.**
  SourceLink ships in the box and sets `SourceRevisionId` for any git working tree, so an
  informational version of `2.1.0.0+g64fe361` was emitted as
  `2.1.0.0+g64fe361.64fe36173c9924b6665ae0bd088b7ea92d0709cf` — the commit twice, once
  abbreviated and once not. `<IncludeSourceRevisionInInformationalVersion>false</…>` stops it.

- **`GenerateAssemblyInfo` is not all-or-nothing.** Turning it off to keep a hand-written
  `AssemblyInfo.cs` also throws away the version attributes, which is what forces the version to
  be written by hand. `Microsoft.NET.GenerateAssemblyInfo.targets` exposes one switch per
  attribute — `GenerateAssemblyVersionAttribute`, `GenerateAssemblyCompanyAttribute`,
  `GenerateNeutralResourcesLanguageAttribute` and so on — so generation can be narrowed to the
  three version attributes and everything else left to the file. That is what avoids CS0579
  without giving up the computed version.

- **MSBuild can do the arithmetic, but not with indexers.** `$(x.Split('.')[0])` and
  `Regex::Match(…).Groups[1].Value` are not valid MSBuild property functions.
  `[System.Text.RegularExpressions.Regex]::Replace($(v), '^v(\d+)\.(\d+)\.(\d+).*$', '$1')` is,
  one call per field, and `[MSBuild]::Add()` increments.

- **A property set inside a target is visible to every later target**, which is what lets a
  `BeforeTargets="Build"` target compute `$(FileVersion)` and an `AfterTargets="Build"` target use
  it to name a file. It is *not* visible at property-evaluation time, so it cannot feed
  `OutputName` or anything else read before any target runs.
- **With assembly info generation on, the SDK emits `SupportedOSPlatform("Windows7.0")` from the
  TFM, and CA1416 goes by it over a hand-written floor.** The attribute allows several, so a
  hand-written `windows10.0.22000.0` beside it raised no CS0579; measured 2026-10-07 with a
  throwaway call to an API needing Windows 10 19041: "reachable on: 'windows' 7.0 and later".
  `GenerateSupportedOSPlatformAttribute` (and `GenerateTargetPlatformAttribute`) set to `false`
  restores it: the 19041 call goes silent and one needing 26100 warns against "10.0.22000.0 and
  later". Neither switch is among the `GenerateAssembly*Attribute` properties, so narrowing
  generation by that list leaves both on.
- **`git describe --match "v[0-9]*.[0-9]*.[0-9]*"` matches a pre-release tag.** The pattern is a
  glob and its last `*` takes anything, so `v2.2.0-rc.1` passes it; measured 2026-10-07 in a
  scratch repository with `v2.1.0` and, a commit later, `v2.2.0-rc.1`: describe answered
  `v2.2.0-rc.1-1-g...`. `ComputeVersionFromGit` cannot parse that and fell back to the seed,
  `2.1.0`, without a warning. `--exclude "*-*"` makes describe skip it and answer
  `v2.1.0-2-g...`. See [ADR-0030](adr/0030-derive-the-version-from-git-tags.md).

---

## Changing a setting's default

Measured 2026-12-11 on .NET 10 (`net10.0-windows`, System.Configuration.ConfigurationManager 10.0)
with a throwaway console app: one `ApplicationSettingsBase` class on `LocalFileSettingsProvider`,
as `Settings` is, with a `bool` setting defaulting to `True` and an `int` beside it, run against a
fresh `user.config`
(for #457, which turned `SwitchToMCOnInformation`'s default off; the setting is gone since #517).

- **A setting that is only read is not written.** Read the `bool`, change the `int`, `Save()`:
  the file holds the `int` alone. The same without reading the `bool` at all.
- **A setting assigned its own value is written.** `Flag = Flag`, then `Save()`: the file holds
  `<value>True</value>`. That is what every Options page does on OK, for every setting on it:
  `SaveSettings` copies each checkbox back whether it changed or not, and `OptionsForm` saves once
  after the last page.
- **A stored value wins over a changed default; an absent one takes it.** Rebuilt with the default
  `False` at the same path: the file from the step above still read `True`, a file without the
  setting read `False`.
- **A stored value whose setting no longer exists is ignored.** Measured 2026-12-30 for #517, the same
  way: two values without a property beside the `int`, one of them no valid number. The `int` loaded,
  changed and saved with no exception.

So a default change reaches every installation where Options was never confirmed, and none where
it was, and a stored `True` cannot be told apart from a default the user merely accepted. There is
nothing to migrate on: a migration would overwrite choices it cannot recognise.

---

## Installer

Windows Installer and WiX 5, measured on Windows 11 26200 while chasing an MSI that refused the
machine it was built on — see [ADR-0016](adr/0016-wix-5-and-the-desktop-runtime.md).

- **Inside `msiexec.exe`, `VersionNT` is 603 and `WindowsBuild` is 9600 on every Windows 10 and
  11 machine.** msiexec's compatibility manifest declares only the Windows 8.1 `supportedOS`
  GUID (`{1f676c76-80e1-4239-95bb-83d0f6d0da78}`), so the version APIs it calls are shimmed to
  6.3.9600, and a launch condition on those properties is evaluated against Windows 8.1 numbers.
  The real build is in `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\CurrentBuildNumber`
  (`REG_SZ`), which a `RegistrySearch` reads unshimmed.
- **Opening the package from PowerShell does not test a condition.** The
  `WindowsInstaller.Installer` COM object runs the session in the calling process, and PowerShell
  is manifested for Windows 10, so `WindowsBuild` reads 26200 there and 9600 in msiexec. That is
  how the first Windows 11 floor was "verified" and shipped broken. Check conditions through
  msiexec: `msiexec /i package.msi /qn /l*v probe.log REQUIREDDOTNETMAJORVERSION=99` fails a
  launch condition on purpose (`REQUIREDDOTNETMAJORVERSION` is a public property the runtime
  check reads) and the log ends with every property value as msiexec saw it.
- **A property compared with an integer literal is compared numerically.** `"26200" >= 22000` is
  True; `"19045"`, `""` and `"abc"` are False. A registry value that is missing or malformed
  therefore fails a `>=` floor closed, not open.
- **An unelevated silent run stops at `Privileged`** before any later launch condition is
  evaluated, and a reduced-UI run (`/qr`) blocks on a modal message box whose log is only flushed
  when the client exits. The silent run is still enough: the property dump at the end of a `/l*v`
  log is written even when the run stops at the first condition.
- **ICE validation needs the Windows Installer service, which a build agent without
  administrative rights cannot open.** The build fails with
  `WIX0217: Error executing ICE action 'ICE78'`, quoting "The Windows Installer Service could not
  be accessed". That is not an ICE78 problem - ICE78 is simply the first ICE to run, so
  `-sice:ICE78` moves the failure to the next one and nothing narrower than all of validation
  helps. WiX 5 runs validation as its own MSBuild target, `WindowsInstallerValidation` in
  `wix.targets`, gated on `$(SuppressValidation)`; measured, `-p:SuppressValidation=true` skips the
  target entirely on a full rebuild and leaves the MSI otherwise unchanged. CI passes that switch,
  so **a local `-c "Release Installer"` build is the only place ICE runs, and the check to run
  before tagging a release.** `wix msi validate` exists as a standalone command (`-ice`, `-sice`,
  `-cub`) if the check is ever wanted as a step of its own.
- **Windows Installer ignores the fourth version field when comparing packages.** Two builds
  that differ only there are the same version to it, so with `ProductCode="*"` the newer one
  installs *alongside* the older instead of upgrading it: two entries in Programs and
  Features. `MajorUpgrade AllowSameVersionUpgrades="yes"` fixes it by setting
  `msidbUpgradeAttributesVersionMaxInclusive`; verified by reading the built package's
  `Upgrade` table, which then holds `VersionMax 2.1.0.0`, `Attributes 513`
  (`MigrateFeatures | VersionMaxInclusive`). It raises ICE61, which `<SuppressIces>ICE61</…>`
  silences by name without disabling the rest of validation. The cost is that downgrade
  protection stops applying between two builds of the same `major.minor.patch`.
- **The installer only builds under the `Release Installer` solution configuration:**
  `dotnet build mRemoteUG.slnx -c "Release Installer"`. Plain `Release` skips the project.
- **Corrected 2026-10-01: a lone `.wixproj` build does work, given `-p:SolutionDir=`.** This
  entry used to end "and building `Installer.wixproj` directly fails with WIX0150 because
  `$(var.SolutionDir)` is only defined by the solution build". True, and the mechanism is worth
  having, because it is a sentinel rather than an empty string.
  `Microsoft.Common.CurrentVersion.targets:347` assigns `SolutionDir` the literal value
  `*Undefined*` when nothing else has set it, at the *end* of evaluation, and WiX guards on
  exactly that sentinel - `wix.targets:691`:
  `<SolutionDefineConstants Condition=" '$(SolutionDir)'!='*Undefined*' ">$(SolutionDefineConstants);SolutionDir=$(SolutionDir)</SolutionDefineConstants>`.
  In a project build the condition is false, so the preprocessor is never given `SolutionDir` at
  all and `$(var.SolutionDir)` is genuinely undefined. `wix.targets:601` concatenates the four
  constant groups rather than replacing them, so the wixproj's own
  `<DefineConstants>HarvestPath=…</DefineConstants>` was never the cause.
  **There is a second breakage in the same place, and it is silent.** The wixproj body is
  evaluated *before* that `*Undefined*` assignment runs, so `$(SolutionDir)` is still empty
  there and `HarvestPath` comes out as the relative `src\mRemoteUG\bin\Release` - which resolves
  under `src\mRemoteUG.Installer\` and harvests nothing. Both are fixed by passing it as a global
  property, which no `<PropertyGroup>` can override and nothing here declares
  `TreatAsLocalProperty` for. Measured by evaluation alone, `-getProperty` with no targets run:
  `SolutionDir` `*Undefined*` and `HarvestPath` relative without the switch, both absolute with
  it. Measured by building: `dotnet build src\mRemoteUG.Installer\mRemoteUG.Installer.wixproj
  -c Release -p:Platform=x64 -p:SolutionDir=<repo>\ -p:BuildProjectReferences=false` produces
  the package, correctly named, without rebuilding the application. The trailing backslash is
  load-bearing - every `.wxs` concatenates it straight onto `src\`. `Configuration` needs no
  help; it comes from `ProjectDefineConstants` at `wix.targets:672`. CI relies on all of this to
  sign the payload between the two builds ([ADR-0032](adr/0032-sign-on-the-signing-server.md)).
- **`-p:BuildProjectReferences=false` is the load-bearing switch, and not for the reason it
  looks like.** Nothing WiX reads comes from project-reference metadata - the `.CA.dll` is a
  literal path in `mRemoteUG.wxs` and the harvest is a directory glob - so it is not needed to
  make the preprocessor work. It is needed because the wixproj's `ProjectReference` to
  `mRemoteUG.csproj` would otherwise rebuild the application and put the unsigned payload back.
  With it, only `GetTargetPath` runs on the referenced projects, and that target has no
  dependencies at all: `GetTargetPathDependsOn` is never assigned anywhere in the SDK. WiX still
  gets `@(_WixResolvedProjectReference)` from it, because `wix.targets:121-128` sets
  `OutputItemType` and the `<Output>` that honours it carries no `ReferenceOutputAssembly`
  condition.
- **The same switch does not work on the solution.** `-c "Release Installer"
  -p:BuildProjectReferences=false` rebuilds the application anyway: a solution build feeds its
  projects to an explicit `<MSBuild>` task in a generated metaproject rather than through
  `ResolveProjectReferences`, and that path the property does not reach. The project-scoped
  target `-t:'Installer\mRemoteUG_Installer:Build'` does exist (`.` becomes `_`, and the solution
  folder becomes an `Installer\` prefix) but has the same problem by a different route: the
  slnx `<BuildDependency>` builds `mRemoteUG.Installer.CustomActions` first, through an
  `<MSBuild>` task the property also cannot reach.
- **`bin\Release\en-US\*.msi` is a hard link to the package in `obj`.** `wix.targets:883`
  turns `CreateHardLinksForCopyFilesToOutputDirectoryIfPossible` on by default, and
  `fsutil hardlink list` on the intermediate package lists both paths. So an **in-place** MSI
  signer mutates the intermediate as well; a signer that writes a staged copy and moves it over
  the destination breaks the link and leaves `obj` alone. CI does the latter.

- **An upgrade scheduled `afterInstallExecute` keeps any file whose version did not rise.** The
  new files go in over the old installation and `RemoveExistingProducts` runs afterwards, so
  Windows Installer's file-versioning rules decide per file, and a versioned file is replaced only
  by a higher version. The interop assemblies are `1.0.0.0` in every build, so they were never
  replaced: observed 2026-10-07, unsigned interop DLLs from an earlier unsigned build were still
  installed after the upgrade to the signed v2.1.0, while `mRemoteUG.exe` and `mRemoteUG.dll` -
  whose version moves with every build - were replaced. Read from the built package's
  `InstallExecuteSequence`: `InstallFiles` 4000, `RemoveExistingProducts` 6501. With
  `Schedule="afterInstallInitialize"` it reads `InstallInitialize` 1500,
  `RemoveExistingProducts` 1501, `InstallFiles` 4000: the old product is gone before a file is
  copied, so every file is installed fresh. The schedule was inherited from upstream, not chosen.
- **HEAT5151 under `dotnet build` is heat's registry harvesting, and it can never work there.**
  `dotnet build` runs the `net6.0` heat (`dotnet exec …\tools\net6.0\heat.dll`, from the build
  log), and for every `.dll` and `.exe` registry harvesting tries a reflection-only load to read
  the registry entries regasm would write. .NET does not support that load, so each assembly
  warned "Operation is not supported on this platform" and contributed nothing. `heat -sreg`
  (`SuppressRegistry="true"` on the `HarvestDirectory` item) clears all five; `-scom` alone does
  not. Measured 2026-11-09: the harvested `_MandatoryComponents_dir.wxs` is byte-identical with
  and without `-sreg`, so the package built from it is too.
- **WIX5437: `ProgramFiles64Folder` is a `StandardDirectory`, and that changes one cell.** A
  `<Directory Id="ProgramFiles64Folder">` written out by hand got `DefaultDir` `.`; the
  `StandardDirectory` WiX 5 asks for gets WiX's own `PFiles64`. Measured 2026-11-09 by costing
  both packages in-process through `WindowsInstaller.Installer` (`CostInitialize`, `FileCost`,
  `CostFinalize`, no install): every directory resolves to the same target, `INSTALLDIR`
  `C:\Program Files\mRemoteUG\`. `DefaultDir` of a system folder is only the source-side name,
  and the package is compressed with its cab embedded, so only an administrative image
  (`msiexec /a`, not run here) would lay its files out under `PFiles64\mRemoteUG` rather than
  `mRemoteUG`.

---

## Code signing

Measured on 2026-10-01 while wiring the Forgejo build to the signing service
([ADR-0032](adr/0032-sign-on-the-signing-server.md)). The signing service itself is available only
to CI, so these were established against a stand-in signer driven by a
throwaway self-signed certificate - which is enough for all three, because none of them is about
the certificate.

- **A build that runs after signing silently unsigns the output.** MSBuild's `Copy` task skips
  only files that match the source in *both* size and last-write time, and an Authenticode
  signature changes both, so `CopyFilesToOutputDirectory` copies `obj\Release\mRemoteUG.dll` over
  the signed `bin\Release\mRemoteUG.dll` again on the next build. Measured by appending 22 bytes
  to each file and rebuilding `-c Release`: `mRemoteUG.dll` (1055254 -> 1055232),
  `Interop.MSTSCLib.dll`, `AxInterop.MSTSCLib.dll` and
  `mRemoteUG.Installer.CustomActions.CA.dll` all lost the marker. **The apphost,
  `mRemoteUG.exe`, kept it**, which is why a half-signed output directory is a shape this can
  actually produce. Three of the five have no incrementality to hide behind at all:
  `CopyFilesToOutputDirectory` and `_CopyFilesMarkedCopyLocal` carry no `Inputs`/`Outputs`, so
  they run on every build and the `Copy` task decides per file. The apphost goes a different
  way - `_CreateAppHost` writes `obj\Release\apphost.exe` and a `PreserveNewest` item copies it
  through `_CopyOutOfDateSourceItemsToOutputDirectory`, which *is* incremental - so it survives
  only a build that recompiles nothing, and a build that recompiles the assembly clobbers it
  too. The custom action stub survives on a similar accident: `PackCustomAction` populates
  `@(AddModules)` inside its own body, so when it is up to date the copy that consumes it is
  conditioned out. Neither exception is worth relying on. `dotnet test` rebuilds
  `mRemoteUG.csproj` through its `ProjectReference`, so signing has to come after the last build
  that touches the application, not next to the build.
- **An Authenticode signature does not change the size of an MSI.** It grows a PE file - by 1432
  bytes with the test certificate - but a signed package came back byte-for-byte the same length
  as the one that went in, 2068480 both ways, because the signature goes into a stream inside the
  package's existing structured storage. Any check of the form "a signature only makes a file
  larger" therefore passes for every DLL and fails for the package; compare hashes instead.
- **`Get-AuthenticodeSignature` reports `UnknownError` for a signature whose issuer the checking
  machine does not trust**, with `StatusMessage` "A certificate chain processed, but terminated in
  a root certificate which is not trusted by the trust provider". The file is signed and the
  signer certificate is readable; only the chain is the problem, and the problem is the machine's.
  That was measured with a stand-in certificate. With the real one the runner reports `Valid` for every signed file, timestamped (observed
  2026-10-07), so the CI check now requires `Valid`, the expected signer's thumbprint and a
  timestamp. A runner whose trust store lacked the root would fail it; that is the runner to fix.
- **What the package carries is whatever is on disk when the wixproj compiles.** Verified by
  reading the built MSI's `File` table through `WindowsInstaller.Installer`: after signing the
  payload, the recorded `FileSize` for `mRemoteUG.exe` read 175000 against 173568 unsigned, and
  `mRemoteUG.dll` 1056664 against 1055232, while `Serilog.dll` - deliberately left alone - still
  read 163840. Reading the `File` table is the cheap way to ask what went into a package without
  extracting the cab; `msiexec /a` for an administrative install produced nothing on this machine.
  `Tools/verify-msi-payload.ps1` does exactly that, and CI runs it on every package.
- **Embedding the symbols does not make the package smaller.** With `DebugType=embedded`
  (ADR-0041) the `File` table loses `mRemoteUG.pdb` (220892 bytes) and `mRemoteUG.dll` grows from
  1060864 to 1160704 bytes; every other row is unchanged, `mRemoteUG.exe` included - it is the
  apphost, and the managed code and its symbols live in the DLL. Yet the MSI grew, 2039808 to
  2052096 bytes (measured 2026-11-09, unsigned local builds): the embedded PDB is stored
  deflate-compressed inside the DLL, so the cab compresses it worse than it did the loose file.
- **`DebugType` given on the command line breaks the installer build.** `dotnet build mRemoteUG.slnx
  -c "Release Installer" -p:DebugType=portable` fails with WIX0268, because a global property
  reaches the wixproj too and `wix.exe -pdbType` accepts only `full` or `none`. Build the
  application with the override and the wixproj on its own, as CI does.

---

## The self-test exit code is not the verdict

**`--selftest` exits non-zero on a run in which every check passed.** `SelfTest.Run` returns 0
or 1 from the failure count, but the process then dies during shutdown, *after* the report has
been written whole by `SelfTest.Emit`. It is intermittent — three consecutive runs on the
development machine exited 0xC000041D, then 0, then 0 — but when it does happen it is always the
same value, on the Forgejo runner and on the development machine alike:

```
Self-test exit code: -1073740771  =  0xC000041D  =  STATUS_UNHANDLED_EXCEPTION
```

That is Windows terminating the process on a managed exception with no handler, not the
self-test returning a verdict. The primary exception is never logged — nothing reaches
`mRemoteUG.log` after the `RESULT:` line. The next subsection takes that apart: the exception in
the log is the *second* one, the handler that hid the first has been fixed, and the first is still
unidentified. Either way the report is what is trustworthy.

**So grade the `RESULT:` line, not the exit code.** `Tools\run-selftest.ps1` does, and CI calls
it. Three things it has to get right, and only the first is obvious:

- A run that reports `RESULT: PASS` and then exits non-zero is a pass, with a warning. A run that
  reports `RESULT: FAIL` is a failure whatever it exits.
- **A missing `RESULT:` line is a failure.** The report is one `File.WriteAllText` at the end of
  the run, so its RESULT line existing *is* the evidence that the run reached the end. A report
  that stops mid-way means the process died during the checks, which is a real regression and the
  one thing the old exit-code test would have caught.
- **The previous report has to be deleted before the run.** The self-hosted runner is not clean
  between jobs, so a run that dies early otherwise gets graded against whatever passed last week.
- **Each run needs its own report and registry key.** Builds of two branches may overlap on one
  runner, under one account. With a fixed report path and a fixed `HKCU\Software\mRemoteUG\SelfTest`
  key, one run could delete the key the other was watching, or replace the report the other was
  about to be graded on. So the script passes `--selftest-id <run>-<job>` (a GUID locally), and the
  self-test names its key `HKCU\Software\mRemoteUG\SelfTest\<id>` and its report
  `%LOCALAPPDATA%\mRemoteUG\mRemoteUG-selftest-<id>.log`. The shared `mRemoteUG.log` cannot be
  split that way - its line format carries no process ID - so the script reads only the lines
  stamped while its run was going; an overlapping run's exception can still land in that window,
  which costs a misplaced warning, never a verdict.

Before this, the CI step both branched on the exit code and carried `continue-on-error: true`,
with a throw message telling the reader to ignore the value it had just branched on. It was
permanently red and therefore ignored, which is the failure mode worth avoiding: a verification
tier nobody reads is weaker than none.

### What kills the process, and what is still unknown

Two exceptions, and only the second one was ever visible. The Windows event log has the whole
picture that `mRemoteUG.log` did not (`.NET Runtime`, event 1026):

```
System.ComponentModel.Win32Exception (1406): Error creating window handle.
   at System.Windows.Forms.NativeWindow.CreateHandle(CreateParams cp)
   ...
   at System.Windows.Forms.PictureBox.OnVisibleChanged(EventArgs e)
   ...
   at System.Windows.Forms.Form.ShowDialog(IWin32Window owner)
   at System.Windows.Forms.Application.ThreadContext.OnThreadException(Exception ex)
   at System.Windows.Forms.NativeWindow.Callback(HWND, UInt32, WPARAM, LPARAM)
```

Read it from the bottom. Something throws inside a **window procedure** — `NativeWindow.Callback`
is the last frame, and WinForms catches anything raised there and hands it to
`Application.ThreadContext.OnThreadException`. That is the **primary** exception, and nothing
records it. `OnThreadException` then shows `ThreadExceptionDialog`, whose error-icon `PictureBox`
cannot get a window handle during teardown; 1406 is `ERROR_TLW_WITH_WSCHILD`. *That* exception —
the **secondary**, about a dialog nobody asked for — escapes, and the process dies at
`0xC000041D`.

**The secondary is a defect of ours, and it is fixed.** `CrashLogger.Install` used to subscribe
`Application.ThreadException` only on the interactive path, reasoning that a modal dialog on a
non-interactive run never gets answered. That reasoning inverts: leaving the handler off does not
avoid a dialog, it hands the dialog to WinForms. Subscribing is what *suppresses* the built-in
dialog. So the handler now goes on unconditionally, and the non-interactive path logs the
exception, counts it, and lets the run continue. `--selftest` grew a last check, `UI thread`,
that fails the run if the count is non-zero — an exception inside a window procedure never
reaches the `Check` whose code provoked it, so without that check a run could raise one and still
report `RESULT: PASS`.

**The primary is still unknown**, and this is the honest state of it:

- It is thrown inside a window procedure, after `SelfTest.Run` has returned and written the
  report. The likely window is CLR shutdown on an STA thread, which pumps messages while
  releasing COM objects — the RDP ActiveX control among them — so a queued message can reach a
  control that is already disposed. That is a hypothesis, not a measurement.
- **The reproduction was lost before it could be caught.** It ran at **12 crashes in 30 runs**
  between 08:23 and 08:25 on 2026-09-28, then stopped: 0/30 on a pristine binary, 0/55 with
  in-process instrumentation, 0/30 under six concurrent processes, 0/30 after the fix — about 145
  runs with no recurrence. Instrumentation is *not* proven to be what perturbed it, because the
  pristine control is equally silent. Something environmental closed the window and this does not
  yet know what.
- **WER has no dump to read.** `HKLM\...\Windows Error Reporting\LocalDumps` is not configured, so
  the 26 archives under `ReportArchive` hold only `Report.wer` — fault parameters that say no more
  than event 1026 does. Configure `LocalDumps` *before* hunting it again; a minidump would carry
  the primary exception object that the log never sees.
- **Still dormant on 2026-10-07:** 30 more runs here, all `RESULT: PASS` with exit code 0, and
  a CI run read back the same day, likewise. About 175 runs since 2026-09-28 without it.
- After the fix, a recurrence documents itself: the primary lands in `mRemoteUG.log` with its
  stack, the run reports `FAIL` if it happened during the checks, and `Tools\run-selftest.ps1`
  warns off the log if it happened after them.

A loop worth keeping for the next attempt: run `--selftest` N times, deleting the report each
time, and assert the pair *report says PASS* **and** *process exited non-zero*. Nothing else
distinguishes this crash from an ordinary failure.

## Tests that pass for the wrong reason

Four tests in the HiDPI and font work passed against deliberately broken code before being
fixed. The pattern is always the same — **asserting something that is true for the wrong
reason**:

- Asserting a control's font *family* matches the system font passes for "Segoe UI 8.25pt",
  because the family is the system family and only the size differed.
- Asserting a derived font's size tracks the window's passes when the derivation is **deleted**,
  because the control then simply inherits. Assert the *difference* — ratio, style, family.
- A fixture that walks containers never reaches a `ToolStrip`, which is not a `ContainerControl`,
  whose only host is an excluded form.
- Asserting a hosted control is *no larger* than its parent passes for one that is short of it,
  which is half the defect. And a scenario that drives a window to a new size must assert the size
  it got: Windows clamps a window to the screen, so a harness window larger than the screen
  silently runs a different scenario from the one its label names. Both were in the "DPI change
  on a hosted RDP control" self-test check (see "Anchored controls in a connection window"
  above).

**Always reintroduce the defect and watch the test fail before trusting it.** The process failure
in the nested-submenu episode above was shipping a fix on a plausible mechanism without a red
loop — the instrumentation round was right; acting on it without a failing test was not.

Two traps when checking a hand-laid-out window:

- **`Control.Visible` returns false for every child of a form that has never been `Show()`n**,
  whatever its own setting — so an unshown form measures as having no controls and every check
  passes vacuously. Show it off-screen at `Opacity = 0`.
- **`Rectangle.Intersect(a, b).IsEmpty` is not an overlap test.** `IsEmpty` is true only when x,
  y, width and height are *all* zero, so controls whose edges merely touch (stacked radio
  buttons) read as overlapping. Test `shared.Width > 0 && shared.Height > 0`.

Pumping messages in a test (measured, issues #224 and #370):

- **`Thread.Sleep(5)` sleeps a whole timer tick, 15.6 ms** at the default resolution. The old
  `40 x { DoEvents; Sleep(5) }` pump cost about 625 ms whatever there was to do, and was most of
  the suite's run time. `MessagePump.UntilIdle` in the test project pumps until the queue has
  been empty for a few rounds instead, with no sleep.
- **`Application.DoEvents` does not raise `Application.Idle`** on the test thread, so no pump
  gives an idle turn. Work queued for one (the deferred disposal) is driven by hand with
  `DeferredControlDisposal.RunOneIdleTurnForTests`.
- **A pump only matters for posted work.** A tab close runs its teardown synchronously on the UI
  thread, so most pumps after a `Close()` are not load-bearing. Where a test asserts that
  something did *not* happen, check it against a mutation that does the wrong thing in a posted
  callback: with no pump, or one that stops too early, such a test passes against the defect.

Two things that cannot be tested directly, and what stands in:

- **`FrmMain` cannot be constructed in a test at all**, so the DPI sweep lives in
  `DpiScaling.FollowDpiChange` and is tested on a stand-in. `DpiChangeTests` drives
  `RescaleConstantsForDpi` by reflection, which is the only way to make a DPI change happen
  without a second monitor and a hand.
- **A font assigned after construction does not re-run the auto-scale pass**, because
  `CurrentAutoScaleDimensions` is already cached — the factor comes out 1.0 and only auto-sizing
  controls move. Testing a larger system font therefore requires `Application.SetDefaultFont`
  before any control exists, which is what `--selftest --largefont` does.

An exception in a UI thread's callback during a test (measured on WinForms 10.0.16, issue #423):

- **`Application.ThreadException` is one slot per thread.** A second `+=` replaces the first
  handler rather than adding to it, removing the second leaves the thread with none, and one added on
  one thread is not there on another. With none, WinForms answers the exception with its modal
  dialog, and the test host waits for a click.
- **`Application.SetUnhandledExceptionMode(mode)` sets only the calling thread**, even without
  `threadScope`: the process-wide flag stays 0, and a thread started afterwards is unaffected. It
  throws once the calling thread has constructed any control, a handle or not. So a mode set once
  at the start of a test run does not reach the threads STA fixtures run on.
- **`ThrowException` is no safer.** It bypasses the handler, so an exception from a posted
  callback comes out of the pump in the test, but one from a callback Windows makes from the
  kernel - a `Resize` raised by `SetWindowPos` - ends the process.

So the test project puts a recording handler on each test's thread before the test and checks it
after (`FailTheTestOnAUiThreadExceptionAttribute`), and `MessageLoopThread` puts one on its own.

Which thread a test runs on depends on the test host (measured with NUnit adapter 5.2, issue #436):

- **Under VSTest, Stryker's runner, each `[Apartment(STA)]` fixture got a thread of its own**,
  because the host's thread is MTA, and that thread ended with the fixture. Under Microsoft
  Testing Platform (`dotnet test`) every fixture ran on the same thread.
- **Windows destroys a window when the thread that created it ends, and WinForms does not
  notice.** `FrmMain.Default.Handle` went on returning the handle, but `IsWindow` was false and
  its owner thread 0, so a message sent to it was lost and what `BeginInvoke` posted to it never
  ran. Nine activation tests failed in Stryker's initial run that way while passing under
  `dotnet test`, looking like a defect in the code they test.
- **`GetForegroundWindow` returned 0 in the VSTest host** and a window of another process under
  MTP. Not the cause: the failing tests read the foreground through a seam they set, or not at
  all, and pass under VSTest once the window is alive.

So the test assembly runs on one STA thread (`[assembly: Apartment(STA)]` in the test project's
`AssemblyInfo.cs`), as the application's UI does, and `MainWindowThread.RequireTheCallingThread`
fails a fixture that would reach a dead main window, saying why.

---

## Publishing to GitHub

Measured on 2026-10-07 while building the release publish
([ADR-0035](adr/0035-publish-releases-to-github-as-snapshots.md)), against local repositories:
nothing here touched GitHub.

- **`git archive` into a clone and `git add -A` reproduces every blob exactly.** The archive
  applies `.gitattributes` on the way out, so with `* text=auto eol=crlf` every text file arrives
  in the target's work tree with CRLF; the same `.gitattributes`, published alongside, normalizes
  them back on `git add`. Published into a bare repository from the tagged tree, all 1193 files
  came out byte-identical to their source blobs - `git ls-tree` hashes compared one for one. The
  round trip depends on `.gitattributes` being in the allowlist; leave it out and the published
  blobs carry CRLF.
- **That same rule would break the publish scripts on Linux.** `* text=auto eol=crlf` checks
  every text file out with CRLF on every platform, a Linux runner included, and bash reads the
  CR as part of each line. `*.sh text eol=lf` pins the scripts. The configuration files the
  scripts read (`include`, `denylist`, `protect`) stay CRLF and have the CR stripped on read.
  Inferred from how git applies `eol`, not yet observed on the runner - the first publish run
  executes `test-sync.sh` there before anything else.
- **`git archive <commit> -- <path>` fails on a path that matches nothing** - `pathspec ... did
  not match any files`, non-zero - so a stale allowlist entry stops the publish instead of
  publishing less. Inside a pipeline the error only surfaces with `pipefail`.
- **The private-address patterns do not match version strings.** `\b10\.[0-9]{1,3}\.[0-9]{1,3}\.
  [0-9]{1,3}\b` passes `10.0.22000.0` and `net10.0-windows10.0.22000.0`, which appear throughout
  the tree: the third field is five digits, and `\b` stops a partial match inside `windows10`.
  The same patterns behave identically under `grep -iE` and JavaScript `RegExp(..., 'i')`, which
  is why one file serves both scripts.
- **A descending range in PowerShell is not empty.** `$lines[5..4]` returns two elements, in
  reverse. The draft step's changelog extraction guards on it, for a section with nothing under
  its header.
- **The runner sets `NODE_OPTIONS=--use-system-ca`, and Node 20 will not start with it.**
  Observed on the first dispatch of `publish-github.yml`, 2026-10-07: `node: --use-system-ca is
  not allowed in NODE_OPTIONS`, exit 9, before any of the job's own code ran. The flag makes Node
  trust the system certificate store, which is how it accepts the instance's certificate, so the
  answer is a Node that knows it - 22.15 or 23.8 onwards, by Node's changelog - rather than
  clearing it. The job image is `node:22-bookworm`.
- **Behind a proxy, `fetch` needs `NODE_USE_ENV_PROXY=1`.** The second dispatch failed its first
  call to GitHub with a bare `fetch failed`; git in the same job honours `HTTPS_PROXY` without
  being told, `fetch` does not. With the variable set, Node logs `[UNDICI-EHPA] Warning:
  EnvHttpProxyAgent is experimental` and the call goes through - observed 2026-10-07.
- **A draft's assets are not served to the job token; a published release's are.** Observed
  2026-10-07 on the `v2.1.0` draft: every way of fetching its MSI with the job token answered
  404 - `browser_download_url` (the web path `/{owner}/{repo}/releases/download/{tag}/{name}`)
  and `/attachments/{uuid}`, each with Basic auth (`x-access-token:<token>`, how
  `actions/checkout` presents the same token to clone) and with the `Authorization: token`
  header. The same token read the release and its assets through the API in the same run.
  Published, the same release went through: the real run downloaded the MSI with the job token
  and uploaded it to GitHub. The draft was the whole cause - no second token is needed. What
  served it was the first way tried: `/attachments/{uuid}` with Basic auth, 2097152 bytes, the
  other two never asked. A dry run against a draft therefore reports its assets without fetching them; the checksum and the
  signature check run on the real run.
- **A manual run reads the workflow from the branch, and a checkout of the tag brings that
  tag's scripts.** Observed 2026-10-07: three fixes to `release.mjs` merged after `v2.1.0` was
  tagged had no effect on dispatches of `publish-github.yml`, while fixes in the workflow file
  itself did - the job checked out `refs/tags/v2.1.0` and ran the scripts from there. The job now
  checks out twice: `tooling` at the workflow's own commit for the scripts, `source` at the tag
  for what is published and the configuration that decides it. On a release event the two are
  the same commit, so a tag is published by the tooling it was tagged with.

Not measured - from GitHub's documentation, recorded because it fails the push rather than
warning: **a token without the Workflows permission cannot push a change under
`.github/workflows/`.** The overlay publishes `.github/` without a workflow in it, so Contents
alone is enough today; adding a GitHub Actions workflow to the overlay needs Workflows: read and
write on the token as well.

Not measured, and only a real release can show it: that publishing a Forgejo draft fires
`release: published`; that the job token may create a release, attach to it, and download the
attachment through `browser_download_url` (a private instance answers an unauthorised attachment
request with its sign-in page and a 200, which `release.mjs` refuses by content type); and that
GitHub accepts the token as an `http.extraheader` for the push.
