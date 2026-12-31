---
date: 2026-12-10
status: accepted
---

# SecureString is not used

The crypto API took its password as a `SecureString`. Nothing it protected stayed protected: the
password lives in `RootNodeInfo.PasswordString`, a plain `string`, so every caller made a
`SecureString` from that string just to call `Encrypt` or `Decrypt`, and
`AeadCryptographyProvider` turned it straight back into a `string` for PBKDF2. Most of those
`SecureString`s were never disposed. Microsoft's own guidance is not to use `SecureString` in new
code ([DE0001](https://github.com/dotnet/platform-compat/blob/master/docs/DE0001.md)): it cannot
keep a secret out of process memory, because every use of it turns it back into plain text, and
on .NET Core it gives less protection than it did on .NET Framework.

The password is a `string` throughout the crypto and serializer chain: `ICryptographyProvider`,
`PasswordAuthenticator`, `XmlConnectionsDecryptor`, the XML serializers and deserializer, and the
password requestor delegates they take. What can be wiped is wiped: the key derived from the
password is zeroed with `CryptographicOperations.ZeroMemory` as soon as the AES-GCM operation has
used it, and so is the byte copy of the password that PBKDF2 reads. A managed `string` cannot be
wiped reliably (it is immutable, may be interned, and the GC moves it), and that is accepted.

Nothing on disk changes: the file format, the envelope and the key derivation are the same, and
the existing ciphertext fixtures and known-answer tests pass unchanged.

The change is in two parts. This record goes with the first, the crypto API (#292). The UI
(`PasswordForm`, `MiscTools.PasswordDialog`, `ConfigWindow`, `Runtime.EncryptionKey`) still holds
a `SecureString` and converts it at the boundary, and `SecureStringExtensions` stays, until the
second part (#319) removes them.

Consequences:

- **The password is in managed memory as long as the root node is.** This was already true; the
  `SecureString` round trip only added copies.
- **Derived keys do not outlive the call.** `AeadCryptographyProviderTests` checks that the key
  array is all zeros afterwards, a wrong password included.

Alternatives considered:

- **Keep `SecureString`.** It protects nothing here, because the clear text is a `string` on
  both sides of every call, and it costs undisposed handles and conversions.
- **`ReadOnlySpan<char>` or a pinned, wiped `char[]` all the way from the password box.** WinForms
  `TextBox.Text` is a `string`, and so is `RootNodeInfo.PasswordString`, which the property grid
  and the serializers use. A span-only API would add ceremony without removing a single copy.
