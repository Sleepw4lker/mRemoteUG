---
date: 2026-12-10
status: accepted
---

# An export opens with no less than the open file needs: a password slot only where a save would write one

[ADR-0057](0057-an-export-keeps-the-files-certificate-slots.md) carried the open file's
certificate slots into the "mRemoteUG XML" export but kept writing a password slot whenever the
root has a password. A file whose only slots are `certificate+password` needs the certificate and
the password to open ([ADR-0056](0056-certificate-key-slots.md)); its export, under that password,
got a password slot as well and opened with the password alone. The weaker-export guard did not
catch it, because it only asked whether the export was obfuscated (#415). The maintainer chose on
2026-12-10 that an export writes a plain password slot only if the open file has one, and that the
guard compares what each file needs rather than looking for an obfuscated slot. This amends
ADR-0057.

## Decisions

- **A 3.0 export has the slots a save of the open file under the root's password would write**,
  under a new file key of the export's own. That is the file's own slot list: a password slot
  where the file has one, every `certificate` slot, and every `certificate+password` slot while
  the password is known. A file protected only by `certificate+password` slots therefore exports
  only those, wrapped again with the password, and the export opens only with the certificate and
  the password. A file with a password slot as well still exports both.
- **A password set since the file was opened counts as the save would count it.** A
  certificate-only file given a password gets a password slot on its next save (ADR-0056), and its
  export gets one too. A `certificate+password`-only file whose password was changed does not.
- **The guard's rule: warn when the export opens with less than the open file needs.** Each slot is
  a way in, needing the password, one certificate's private key, both, or nothing (an obfuscated
  slot). A 2.9-compatible export has one way in: the root's password, or nothing without one. The
  export is weaker when one of its ways in needs less than every way into the open file. The open
  file's ways in are its slots as read, and those its next save would write; an obfuscated slot
  that a save falls back to when the password was removed does not count, so removing the
  password before exporting still warns, as ADR-0057 has it. A 2.9 open file is still not compared.
- **What the rule catches.** A 3.0 export now has no way in that the file lacks, so it warns only
  when it is obfuscated (the password removed since opening), as before. A 2.9-compatible export
  warns as before when it is readable by anyone, and now also when it opens with the password
  alone while every way into the file needs a certificate: a `certificate+password`-only file, or
  one with `certificate` and `certificate+password` slots and no password slot. The two cases get
  their own wording; Cancel writes nothing, as before.

## Alternatives considered

- **Only the narrow fix, the export's slot shape, with the guard left as "is it obfuscated?".**
  Enough for the 3.0 export, but the 2.9-compatible export of a `certificate+password`-only file
  would still open with the password alone, without a word. The wider rule is one comparison and
  covers both.
- **Compare against the file's slots as read only.** Simpler to say, but a certificate-only file
  given a password since it was opened would warn on every export, although its next save opens
  with that password as well.
- **Leave it and document it.** The export silently weaker than the file it came from was the
  defect ADR-0057 set out to fix.
