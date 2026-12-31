---
date: 2026-12-10
status: accepted, amended by ADR-0057
---

# Certificate key slots: found by thumbprint, carrying the whole certificate, wrapping a secret rather than the file key

[ADR-0051](0051-connections-file-format-3-0.md) names the `certificate` and
`certificate+password` slots and their primitives: RSA-OAEP-SHA256 with an OAEP-SHA1 fallback and
never PKCS#1 v1.5, or ECDH on P-256 or P-384, then HKDF, then an AES-GCM wrap. It leaves open how a
slot finds its certificate, what exactly RSA encrypts, how the ECDH secret becomes a key, when the
SHA-1 fallback is chosen, and what adding or removing a slot does to the file key. Implementing the
slots (#327) settled these. The private key never leaves the Windows certificate store, CNG or a
smartcard key storage provider: the program only asks it to decrypt or to agree a key, and Windows
asks for a smartcard's PIN itself.

## Decisions

- **A slot finds its private key by the certificate's SHA-1 thumbprint in `CurrentUser\My`.** That is
  what the store indexes and what certmgr shows, and smartcard certificates are propagated there
  while the card is inserted. The subject key identifier was the alternative: it would also match a
  renewed certificate with the same key, but the extension is optional, its derivation is not fixed,
  and a renewal usually brings a new key anyway, which no lookup can follow. The thumbprint is only
  a locator: what binds the slot is that the private key decrypts it, and SHA-1's collisions do not
  give anyone that key.
- **The slot carries the whole certificate (DER), as well as its thumbprint and subject.** A new file
  key (a new password, ADR-0052; a removed slot, below) has to be wrapped again for every remaining
  slot, and with the certificate in hand that needs only its public key, not the token. The expiry
  is known without the store, for the warning on save. The thumbprint and subject attributes must
  be the certificate's own, or the slot is refused. The cost is a kilobyte or two per slot, and the
  certificate's contents are readable in the file, as its subject would have been anyway.
- **RSA and ECDH each produce a 32-byte secret, and the slot wraps the file key under a key made
  from it**, rather than RSA-OAEP encrypting the file key directly. RSA-OAEP encrypts a random
  secret; ECDH's secret is SHA-256 over the shared secret. The wrapping key is HKDF-SHA256 over the
  secret, or over the secret followed by the PBKDF2 password key for `certificate+password`, so both
  slot types share one shape, and the AES-GCM wrap binds the slot's parameters (method, certificate
  hash, key exchange, and for `certificate+password` the KDF, count and salt) as its associated data,
  as the password slot does. ADR-0051's "RSA-OAEP-SHA256 wraps the file key" is met one step removed.
- **ECDH uses CNG's hash KDF (`BCRYPT_KDF_HASH`, SHA-256), not the raw secret.** The smartcard
  minidriver specification lists the hash, HMAC, TLS-PRF and SP800-56A KDFs for a card's secret
  agreement, and not the raw secret, which CNG only offers from Windows 10 on. The ephemeral key is
  stored as a SubjectPublicKeyInfo.
- **The OAEP-SHA1 fallback is chosen once, when the slot is added**, by asking the private key to
  open the new slot: SHA-256 first, SHA-1 only if the provider refuses it. A legacy CryptoAPI key
  (`RSACryptoServiceProvider`) is one that does. The method is recorded in the slot and bound into
  its wrap, so opening never guesses and nothing downgrades a slot. A slot the key cannot open is
  never written; this is also why adding a slot may show a PIN prompt.
- **Adding a slot keeps the file key**, as ADR-0052 says, except on a file that was only
  obfuscated: anyone could compute that key, so the certificate slot gets a new file key and the
  obfuscated slot goes. No obfuscated slot is ever written beside a certificate slot.
- **Removing a slot gives the file a new key**, with every remaining slot wrapped again: whoever
  held the removed slot's secret, with an old copy of the file, must not open the next save. That
  is ADR-0052's reasoning applied to slots; it needs the password when a remaining slot needs one.
- **A file opened with a certificate does not know its password.** Its root then shows no
  password, a save leaves every slot as it is, and setting a password is a password change
  (ADR-0052): the certificate slots are wrapped again from their public keys, a
  `certificate+password` slot with the new password. Removing the password drops the
  `certificate+password` slots, with a warning, and leaves the plain certificate slots.
- **Opening tries, in order, the obfuscated slot, each certificate slot whose certificate is
  present, then the password slots and the `certificate+password` slots with up to three prompts.**
  A file whose every slot needs a certificate that is not here fails to load, naming the
  certificates; nothing is loaded, so nothing can overwrite it.
- **Expiry and revocation never block opening.** A save warns once per session and certificate.
  Revocation is checked offline only, from what Windows has cached, because the check runs on every
  autosave and must not wait for the network.

## Alternatives considered

- **Subject key identifier, or the public key, as the locator.** Discussed above; a missing
  certificate is answered by adding a current one, which the expiry warning asks for.
- **Only the thumbprint in the slot.** Smaller, but every new password or removed slot would need
  every certificate's token to be present, or would have to drop those slots.
- **RSA-OAEP over the file key directly.** One step fewer for `certificate`, but the slot parameters
  would be bound only by the header MAC, and `certificate+password` would need a second construction.
- **ECDH's raw secret with HKDF.** The cleaner textbook input, but not what smartcard minidrivers
  offer.
- **Choosing the RSA padding at each open by trial.** It would accept whatever the provider offers,
  and a provider that started refusing SHA-256 would silently downgrade the file.
