---
date: 2026-12-10
status: accepted
---

# Authenticate a 3.0 file's header with an HMAC under the file key

[ADR-0051](0051-connections-file-format-3-0.md) left one thing open: "If the slot list itself
needs protecting, that is an HMAC under an HKDF subkey of the file key." Implementing 3.0 (#325)
showed what is left unauthenticated without it (#358):

- **The root's own attributes.** Full-file encryption covers every connection, but not the root
  element: its `Name` and `Export` are plain text, and so are `FullFileEncryption`, `ConfVersion`
  and the cipher names.
- **The slot list.** Each slot binds its own parameters into its wrap, but nothing binds the list:
  a slot can be removed or added, and a slot the load does not open can be changed, without the
  file failing to load.

The maintainer decided on 2026-12-10 to close this in format 3.0 itself, before any 3.0 file
exists, so that no 3.1 is needed for it.

A 3.0 file carries one more root attribute, `HeaderMac`: an HMAC-SHA256 under
HKDF-Expand(SHA-256, file key, `mRemoteUG/3.0|header-mac`). It covers a canonical form of every root
attribute and the complete slot list, each slot with all its parameters. The load checks it right
after the file key is unwrapped from a slot and before anything else in the file is trusted; a
mismatch fails the load with a message that the file has been modified. The canonical form is
defined in [platform-findings](../platform-findings.md#format-30-on-disk) and pinned by a
known-answer test.

The MAC needs the file key, so it can only be checked after a slot has opened. A changed slot
parameter of the slot that opens still presents as a wrong password, as before; the MAC catches
everything else. Adding a slot later, such as a certificate slot (#327), means writing the MAC
again, which needs only the file key, not another derivation and not a single value re-encrypted.

## Alternatives considered

- **Leave the root unauthenticated and document it.** The only effect found was renaming the root
  node, but the slot list would stay open as well, and closing it later is a format change.
- **Move `Name` inside the encrypted document.** Covers the name in full-file files only, and
  leaves the slot list and the per-value files as they were.
- **Bind the header into each value's associated data.** ADR-0051 rejected that already: a new
  slot or password would change every value's associated data.
