# Architecture decision records

Why this fork is built the way it is. Each record states a decision that was hard to reverse,
surprising without context, and the result of a real trade-off — so that nobody, including a
future me, "fixes" something that was deliberate.

**These were written retroactively on 2026-09-23**, from the commit history and working notes of
the fork's first four days (2026-09-20 to 2026-09-23). The `date:` in each record is when the
decision was actually made, not when it was written down. Every factual claim was re-checked
against the code at the time of writing.

Every record states its status in its front matter: `accepted`, with how a later record changed
it where one did (`accepted, amended by ADR-0002`), or `superseded by ADR-nnnn` once a later
record replaces it. A new record is written in the pull request that makes the decision, and the maintainer's merge accepts it.

Measured platform behaviour that constrains the code but is not itself a decision lives in
[../platform-findings.md](../platform-findings.md). Project vocabulary is in
[../../CONTEXT.md](../../CONTEXT.md).

## Scope

| # | Decision | Date |
|---|---|---|
| [0001](0001-fork-to-do-one-thing.md) | Fork mRemoteNG and strip it to one job — *amended by 0002* | 2026-09-20 |
| [0002](0002-restore-the-putty-protocols.md) | Restore the PuTTY-driven protocols; RDP and SSH are the product, Telnet/rlogin/RAW are incidental | 2026-09-21 |
| [0014](0014-delete-rather-than-keep.md) | Delete rather than keep — the standing policy and the explicit no-s — *amended by 0047, 0061, 0062, 0066, 0067* | 2026-09-22 |
| [0024](0024-rename-to-mremoteug.md) | Take the name mRemoteUG, and move the projects under `src/` | 2026-09-24 |
| [0047](0047-remove-the-mac-address-property.md) | Remove the MAC address property, which nothing used, and let a save drop it from files shared with mRemoteNG - *amends 0014* | 2026-12-10 |
| [0062](0062-remove-the-quick-connect-toolbar.md) | Remove the Quick Connect toolbar, and fix the menu bar at the top of the window - *amends 0014, supersedes 0029, amended by 0066, 0067* | 2026-12-29 |
| [0063](0063-tabs-in-the-title-bar.md) | Put the Tabs in the title bar, drawn by a strip of our own, with the window style kept - *amends 0062, amended by 0066, 0067* | 2026-12-29 |

## Build and packaging

| # | Decision | Date |
|---|---|---|
| [0003](0003-target-net-10.md) | Target .NET 10, SDK-style, and drop the Portable edition | 2026-09-22 |
| [0004](0004-commit-the-mstsc-interop.md) | Commit the MSTSCLib interop assemblies instead of generating them | 2026-09-22 |
| [0015](0015-purge-third-party-dependencies.md) | Reduce the runtime dependency set to one logging library — *amended by 0019* | 2026-09-22 |
| [0016](0016-wix-5-and-the-desktop-runtime.md) | Build the installer with WiX 5 and require the .NET Desktop Runtime | 2026-09-22 |
| [0025](0025-release-on-a-tag.md) | Build every push on Forgejo, and move the version only on a release tag - *superseded by 0030* | 2026-09-24 |
| [0026](0026-generate-the-icons-at-build-time.md) | Replace Silk with Fluent, rasterized at build time and committed | 2026-09-25 |
| [0027](0027-tint-the-glyphs-once-at-load.md) | Ship the glyphs colourless and tint them once, at load | 2026-09-25 |
| [0030](0030-derive-the-version-from-git-tags.md) | Derive the version from the git tags, and release by tagging - *supersedes 0025* | 2026-09-29 |
| [0032](0032-sign-on-the-signing-server.md) | Sign on the runner, against a signing server, and split the build to make room for it - *amends 0030, amended by 0038* | 2026-10-01 |
| [0035](0035-publish-releases-to-github-as-snapshots.md) | Publish each release to GitHub as a snapshot, not a mirror - *amends 0030* | 2026-10-07 |
| [0036](0036-agents-follow-the-organisations-working-agreement.md) | Agents follow the organisation's working agreement: prefixed branches, Conventional Commits, PRs opened by the agent - *amended by 0037, 0039, 0040* | 2026-10-21 |
| [0037](0037-agents-record-changes-in-changelog-txt.md) | Agents record user-visible changes in `CHANGELOG.TXT`, under `Unreleased:` - *amends 0036; amended by 0055* | 2026-10-21 |
| [0038](0038-sign-with-this-repositorys-own-key.md) | Sign with this repository's own ssh key, and name the signing server in the forge's Actions variables - *amends 0032* | 2026-10-27 |
| [0039](0039-powershell-follows-the-organisations-conventions.md) | PowerShell follows the organisation's conventions in full, linted in CI, with one exception for the git guard - *amends 0036* | 2026-11-09 |
| [0040](0040-csharp-follows-the-organisations-conventions.md) | C# follows the organisation's conventions, brought in line one rule per PR, with three exceptions - *amends 0036* | 2026-11-09 |
| [0041](0041-embed-the-symbols-in-the-application.md) | Embed the application's symbols in `mRemoteUG.dll` instead of shipping a `.pdb` | 2026-11-09 |
| [0042](0042-mutation-testing-by-hand-with-stryker.md) | Run mutation testing with Stryker.NET, by hand, on a runner of its own - *amended by 0043* | 2026-11-09 |
| [0043](0043-twelve-mutation-test-hosts.md) | Run twelve mutation test hosts on the performance runner - *amends 0042* | 2026-11-10 |
| [0049](0049-generate-the-language-class-at-build-time.md) | Generate the `Language` string class at build time from `Language.resx`, and commit only the `.resx` | 2026-12-10 |

## Sessions and protocols

| # | Decision | Date |
|---|---|---|
| [0005](0005-park-rdp-controls-before-disposing.md) | Park RDP controls off-screen and dispose them once their session is down | 2026-09-22 |
| [0006](0006-floor-the-rdp-client-at-v11.md) | Drive the RDP control through `IMsRdpClient10`, floored at v11 | 2026-09-22 |
| [0023](0023-host-stock-putty-as-a-maximised-child.md) | Host stock PuTTY as a maximised, non-child window: PuTTY reinstates its caption on every `SIZE_RESTORED`, and a child window cannot take the keyboard — *amended by 0031* | 2026-09-24 |
| [0028](0028-declare-the-display-scale-before-connecting.md) | Declare the display scale before connecting, through the extended-settings property bag | 2026-09-29 |
| [0031](0031-retry-the-putty-chrome-strip-once.md) | Retry the PuTTY chrome strip once, after reading the result back: `SetParent` can itself trigger the `SIZE_RESTORED` that puts the caption back — *amends 0023* | 2026-09-30 |
| [0033](0033-refresh-putty-profiles-on-the-ui-thread.md) | Refresh the PuTTY Profiles on the UI thread, and serialise the registry notification: one PuTTY save raised the change event on 6–8 pool threads at once | 2026-10-01 |
| [0044](0044-tell-hosted-putty-its-dpi.md) | Tell a hosted PuTTY its DPI with a `WM_DPICHANGED` of our own: Windows sends it to top-level windows only, and user32 copies its `RECT` across processes | 2026-11-18 |
| [0054](0054-the-rdp-reconnect-connects-on-the-ui-thread.md) | The application's own RDP reconnect checks the port on the pool thread and connects on the UI thread, once; a failed connect comes back unticked, with no automatic retry - *amended by 0064* | 2026-12-10 |
| [0064](0064-a-dropped-rdp-session-keeps-its-tab.md) | A dropped RDP Session keeps its Tab and shows the reason in it; after a fatal error it does not offer the same control again - *amends 0054* | 2026-12-30 |

## User interface

| # | Decision | Date |
|---|---|---|
| [0007](0007-static-layout-instead-of-dockpanelsuite.md) | Replace DockPanelSuite with a static split/tab layout — *amended by 0061, 0067* | 2026-09-22 |
| [0008](0008-treeview-instead-of-objectlistview.md) | Replace the connection tree's ObjectListView with a TreeView | 2026-09-22 |
| [0009](0009-system-colour-theme-at-startup.md) | Take the colour theme from Windows, once, at startup | 2026-09-22 |
| [0010](0010-per-monitor-v2.md) | Make the application Per-Monitor V2 DPI aware — *amended by 0023* | 2026-09-22 |
| [0011](0011-take-fonts-from-windows.md) | Take fonts from Windows, and leave `AutoScaleDimensions` alone | 2026-09-22 |
| [0012](0012-task-dialog-on-comctl32.md) | Re-implement the task dialog on the comctl32 `TaskDialog` | 2026-09-22 |
| [0018](0018-show-the-window-before-loading-the-connections.md) | Show the main window before loading the connections | 2026-09-23 |
| [0029](0029-no-autocomplete-on-the-quick-connect-box.md) | Drop autocomplete from the quick connect box: with it, a DPI change recreates the hosted window and the process dies - *superseded by 0062* | 2026-09-29 |
| [0045](0045-auto-hide-the-left-column-as-an-overlay.md) | Auto-hide the left column as a child overlay over the sessions, opened by polling the cursor at the left edge - *amended by 0059, 0066; superseded by 0067* | 2026-12-05 |
| [0046](0046-show-the-main-window-by-maximizing-it-last.md) | Show the main window by maximizing it as the last step of Load, not by hiding it with `Opacity` - *amended by 0067* | 2026-12-10 |
| [0059](0059-show-the-notifications-panel-as-an-overlay.md) | Show the notifications panel as a strip over the sessions that never takes the keyboard; errors stay, the rest close themselves, and the left column's flyout stays in front - *amends 0045, amended by 0065; superseded by 0066* | 2026-12-11 |
| [0065](0065-message-boxes-for-failures.md) | Show failures in message boxes, one at a time, and let the call site say which - *amends 0059, amended by 0066* | 2026-12-30 |
| [0066](0066-remove-the-notifications-panel.md) | Remove the notifications panel and the old pop-up: a message is in the log, and in a message box if its call site gives it one - *supersedes 0059, amends 0014, 0017, 0045, 0062, 0063, 0065; amended by 0067* | 2026-12-30 |
| [0067](0067-the-connections-in-a-permanent-first-tab.md) | Show the connection tree and the config grid in a permanent first Tab instead of a column, as a Tab type that no Session code sees - *supersedes 0045, amends 0007, 0014, 0046, 0062, 0063, 0066* | 2026-12-30 |

## Diagnostics

| # | Decision | Date |
|---|---|---|
| [0013](0013-selftest-as-the-verification-mechanism.md) | Build verification into the application as `--selftest` | 2026-09-22 |
| [0017](0017-one-filtered-writer-for-every-log-line.md) | Route every log line through one filtered writer; Information is bounded by sessions and starts, the rest is Debug behind `--verbose` - *amended by 0066* | 2026-09-23 |
| [0019](0019-serilog-instead-of-log4net.md) | Replace log4net with Serilog, and write the file sink by hand | 2026-09-23 |
| [0020](0020-carry-the-exception-and-the-event-time.md) | Carry the exception and the event time to the log, instead of flattening them away | 2026-09-23 |
| [0021](0021-log-unhandled-exceptions.md) | Log unhandled exceptions before the process goes down | 2026-09-23 |
| [0022](0022-nullable-a-directory-at-a-time.md) | Enable nullable reference types a directory at a time, with the build as the ratchet — *amended by 0025* | 2026-09-24 |
| [0034](0034-log-outside-the-roaming-profile.md) | Write the log under `%LOCALAPPDATA%`, keep settings under `%APPDATA%` | 2026-10-01 |
| [0060](0060-dump-a-hung-teardown-from-a-second-instance.md) | Dump a hung session teardown from a second instance of the application: stacks only, unasked, at most once per run | 2026-12-28 |

## Security

| # | Decision | Date |
|---|---|---|
| [0048](0048-securestring-is-not-used.md) | Pass passwords as `string`, not `SecureString` (DE0001), and zero the derived keys after use | 2026-12-10 |
| [0050](0050-protect-the-default-credentials-password-with-dpapi.md) | Protect the default-credentials password in `user.config` with DPAPI for the current user; the connections file keeps its own key | 2026-12-10 |
| [0051](0051-connections-file-format-3-0.md) | Connections file format 3.0: a random file key in named slots, PBKDF2-HMAC-SHA512, full-file encryption by default, and a reader for 2.9 as well - *amended by 0052, 0053, 0056* | 2026-12-10 |
| [0052](0052-a-new-file-key-when-the-password-changes.md) | A new file key when a 3.0 file's password is set, changed or removed, not the old key re-wrapped - *amends 0051* | 2026-12-10 |
| [0053](0053-authenticate-the-format-3-0-header.md) | Authenticate a 3.0 file's root attributes and key slot list with an HMAC under the file key - *amends 0051* | 2026-12-10 |
| [0055](0055-changelog-entries-as-fragments.md) | PRs record changelog entries as fragments in `changelog.d`, collected into `CHANGELOG.TXT` before a release - *amends 0037* | 2026-12-10 |
| [0056](0056-certificate-key-slots.md) | Certificate key slots: found by thumbprint, carrying the whole certificate, wrapping a secret made by RSA-OAEP or ECDH - *amends 0051, amended by 0057* | 2026-12-10 |
| [0057](0057-an-export-keeps-the-files-certificate-slots.md) | An XML export carries the open file's certificate slots, wrapped again from their public keys, and a weaker export needs confirming - *amends 0056, amended by 0058* | 2026-12-10 |
| [0058](0058-an-export-opens-with-no-less-than-the-file-needs.md) | An XML export opens with no less than the open file needs: a password slot only where a save would write one, and a guard comparing what each way in needs - *amends 0057* | 2026-12-10 |
| [0061](0061-one-session-area-instead-of-panels.md) | One session area with one row of Tabs instead of Panels, and a save drops the panel names - *amends 0007 and 0014* | 2026-12-29 |

## Writing a new one

Number sequentially from the highest here. Record a decision only when all three hold: it is
hard to reverse, it is surprising without context, and there were genuine alternatives. If a
decision is easy to reverse, skip it — you will just reverse it.
