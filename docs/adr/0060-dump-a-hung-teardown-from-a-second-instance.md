---
date: 2026-12-28
status: accepted
---

# Dump a hung session teardown from a second instance of the application

`TeardownWatchdog` names the teardown stage that has stopped returning
([ADR-0005](0005-park-rdp-controls-before-disposing.md)). That was not enough: two hangs inside
the release of an RDP control whose session had already disconnected (#495) left a log that says
where the UI thread was stuck, but not what it was waiting for. Both processes were ended before
anyone thought of a dump, and the hang cannot be reproduced at will.

So the watchdog now writes one itself. When a stage has run for 10 seconds, the process is dumped
to `%LOCALAPPDATA%\mRemoteUG\mRemoteUG-hang-<process id>.dmp`, and the log names the file.

**Decision: a second instance writes it**, started as `mRemoteUG.exe --write-hang-dump <pid>`.
`MiniDumpWriteDump` suspends every other thread of its target, and Microsoft advises calling it from
another process. Here that matters more than usual: the thread being examined is stuck in native
teardown and may hold the loader or heap lock, and a writer inside the process would then join it.

**Decision: stacks, not the heap.** The dump holds the threads' stacks, the module list and the
handle table. The heap is where the decrypted connections are. A stack can still hold a password or
a host name, so the log line says to treat the file as sensitive, and it goes to the machine-local
directory of [ADR-0034](0034-log-outside-the-roaming-profile.md) even when the log has been moved
elsewhere. Nothing is ever sent anywhere.

**Decision: unasked, and bounded.** There is no option to turn it on, because an option nobody has
switched on is no better than the missing dump. At most one dump per run, and the newest three are
kept. 10 seconds is a compromise: in one of the two hangs the log ends after 16 seconds, while a
release that is merely slow, up to 47.5 seconds in ADR-0005's measurements, is dumped as well and
then carries on.

## Alternatives considered

- **Windows Error Reporting's `LocalDumps`.** Needs a machine-wide registry key, and covers crashes,
  not a hung process that is ended from Task Manager.
- **`MiniDumpWriteDump` inside the hung process.** Less code, with the deadlock described above.
- **`createdump.exe` from the .NET runtime.** An internal tool of the runtime, whose command line is
  no contract.
- **A diagnostics NuGet package.** A new dependency (ADR-0015) for one call.

`--selftest` has a second instance dump the running one on every run, so the path that is otherwise
only taken during a hang stays proven.
