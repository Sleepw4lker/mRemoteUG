---
date: 2026-12-10
status: accepted, amended by ADR-0058
---

# An export carries the open file's certificate slots, and a weaker export needs confirming

The "mRemoteUG XML" export writes a 3.0 file under a new file key of its own, so that an export
never shares a key with the connections file. Until #407 that key went into a password slot from
the root's password, or into an obfuscated slot when the root showed none. It never carried the
open file's certificate or `certificate+password` slots
([ADR-0056](0056-certificate-key-slots.md)), with two results:

- A file protected by a certificate and a password exported with the password slot only.
- A file opened with its certificate does not know its password (ADR-0056), so its root shows
  none, and its export was only obfuscated: anyone could read the hostnames and the rest of it.
  Passwords are left out of an export by default (#330), but not the rest.

The maintainer chose on 2026-12-10, of three answers (carry the slots; refuse or warn; document
it), to carry the slots and warn where they cannot help. This amends ADR-0056.

## Decisions

- **Plain `certificate` slots are always carried.** Each is wrapped again around the export's new
  file key from the certificate the slot holds, with its public key only, as ADR-0056 made
  possible by keeping the whole certificate in the slot. The slot keeps its method (RSA-OAEP with
  SHA-256 or SHA-1, ECDH on P-256 or P-384). No private key is used, so no token, card or PIN is
  needed to export, and the export opens with each of these certificates.
- **`certificate+password` slots are carried only while the password is known**: the root shows a
  password, because the file was opened with it, or through a `certificate+password` slot, or one
  has been set since. They are wrapped again with that password, at the 3.0 strength setting.
  Otherwise they are left out: their wrapping key needs the password. The log says how many.
- **The password slot is written as before**, whenever the root has a password, at the 3.0
  strength setting. A file whose only slot is `certificate+password` therefore exports with a
  password slot as well and opens with the password alone, as every export of a file with a known
  password has; nothing here changes that.
- **An obfuscated slot only when none of these applies.**
- **The weaker-export guard.** When the export could be read by anyone while the open 3.0 file
  needs a password or a certificate, Export says so and asks; Cancel writes nothing. With the
  slots carried, a 3.0 export ends up like that only when the file password has been removed since
  the file was opened. The 2.9-compatible export has no slots at all, so it ends up like that
  whenever the root shows no password: a file opened with its certificate, or a file whose
  password was removed. A 2.9 open file is not compared: its protection is the root's password,
  which either export takes as it is.
- **The header MAC (ADR-0053)** is computed over the export's own slots, as for any 3.0 file.

## Alternatives considered

- **Refuse, or warn, without carrying the slots.** Simpler, but every export of a file opened with
  a certificate would be either refused or readable by anyone, and a file with a password and a
  certificate would lose the certificate in its export.
- **Leave it and document it.** The export silently weaker than the file it came from was the
  defect.
- **Copy the open file's slots and key unchanged.** No re-wrapping, but the export would share the
  connections file's key: whoever got that key out of an export, through a slot or password the
  export has and the file no longer has, would read the file's saves until its key next changes
  (ADR-0052's reasoning).
- **Leave the password slot out when the file has only `certificate+password` slots.** Closer to
  the file's protection, but a change to what exports of password files have always written, and
  not asked for; a separate decision if wanted.
