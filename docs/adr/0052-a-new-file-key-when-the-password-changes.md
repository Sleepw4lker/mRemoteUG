---
date: 2026-12-10
status: accepted
---

# A new file key when a 3.0 file's password changes, not the old key re-wrapped

[ADR-0051](0051-connections-file-format-3-0.md) keeps a 3.0 file's random file key for the
session, "generated when the file is created", and re-wraps it "only when the password, the slots
or the strength change". Its reason is cost: a fresh key on every save would add a full PBKDF2,
about 135 ms at the default, to every autosave.

Re-wrapping the same key when the password changes keeps two doors open that a user changing the
password means to close:

- **A file that had no password.** Its obfuscated slot wraps the file key under a key anyone can
  compute from the public source. If setting a password only re-wrapped that key, anyone holding a
  copy of the file from before would read every later save, password or not.
- **A password that was shared and then changed.** Whoever knew the old password could unwrap the
  file key from an old copy, and that key would still decrypt every value of the new file.

So a 3.0 save generates a new file key, in a new slot, whenever the password is set, changed or
removed (`ConfVersion30FileCryptography.ForSave`). The cost ADR-0051 guards against does not arise:
the new slot needs its one derivation either way, and re-encrypting the values under the new key is
AES-GCM only, which a save does anyway because it writes every value from memory. While the
password stays the same, the key and the slot stay as they are, as ADR-0051 says, and a save
derives nothing.

What ADR-0051 says about adding a slot is unchanged: a certificate slot (#327) added beside a
password slot wraps the same file key, because nobody loses access in that case. The file also keeps
its own iteration count while the password stays the same; the setting applies to a new slot only,
so saving a file someone wrote at a higher count does not lower it.

## Alternatives considered

- **Re-wrap the key, as ADR-0051 wrote it.** No new key to write values under, but both cases above
  stay open, and the first one is the default case for every file that starts without a password.
- **A new key only when leaving the obfuscated slot.** Closes the first case and leaves the second,
  for no saving: the derivation is paid either way.
