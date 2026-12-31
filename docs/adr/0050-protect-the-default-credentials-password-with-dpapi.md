---
date: 2026-12-10
status: accepted
---

# Protect the default-credentials password with DPAPI, in user.config only

The default credentials (Options > Credentials) are kept in `user.config`. Their password was
encrypted with AES-GCM under `"mR3m"`, the fixed key in the public source, so anyone who could
read the user's profile could decrypt it (#315).

It is now protected with Windows data protection: `ProtectedData` with
`DataProtectionScope.CurrentUser` and a fixed, application-specific entropy. The stored value
starts with `dpapi1:`, so loading tells it from an old value without trial decryption. Startup
converts an old value once, after the settings upgrade: it is decrypted with `"mR3m"`, stored
again with DPAPI, and the settings are saved. An old value that does not decrypt is cleared, and
the log says so without the value. The old reader stays for at least two releases, as the
format-3.0 decision does for readers.

`ProtectedData` ships in the `Microsoft.WindowsDesktop.App` shared framework, which the
application already requires, so no package is added and ADR-0015 holds.

Consequences:

- **The password does not travel with `user.config`.** Copied to another account or machine, or
  after the user's DPAPI keys are lost (an administrator's password reset, for one), it reads as
  empty and has to be entered again. `user.config` belongs to one user on one machine anyway, so
  nothing that worked before stops working.
- **Two protections side by side.** The connections file still uses its own key and AES-GCM,
  deliberately: it is meant to be moved between machines and shared, which DPAPI would break.

Alternatives considered:

- **A key derived from something on the machine, kept in the source.** Anything the source can
  derive, an attacker with the profile can derive too.
- **DPAPI for the connections file as well.** It would tie the file to one user on one machine,
  which is the opposite of what the file is for.
- **Trial decryption instead of a prefix.** It works, but it cannot tell "old format" from
  "corrupt" or "another user's DPAPI value", and the conversion needs exactly that distinction.
