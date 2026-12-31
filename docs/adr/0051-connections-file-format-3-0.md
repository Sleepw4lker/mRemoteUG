---
date: 2026-12-10
status: accepted, amended by ADR-0052, ADR-0053 and ADR-0056
---

# Connections file format 3.0: a random file key in named slots, full-file encryption, and a reader for 2.9 as well

The connections file is at ConfVersion 2.9: every stored password is AES-256-GCM, each with its
own salt and its own PBKDF2-HMAC-SHA1 derivation at a default of 1,000 iterations, and a file
with no password is encrypted under `"mR3m"`, a key anyone can read in the public source. A
cryptography review of master at `e1f3179`, with an adversarial critique of it, is in
[../crypto-review-2026-12.md](../crypto-review-2026-12.md). Its findings that shape this record:

- **The key derivation is the weak point, not the cipher.** AES-256-GCM is sound. 1,000
  iterations of SHA-1 cost about 13 ms per guess (measured on the development machine), and every
  stored password is an equally good oracle, because a GCM tag either verifies or it does not.
- **2.9 cannot afford a strong derivation.** It derives once per stored value, so load time grows
  with values × iterations ([ADR-0018](0018-show-the-window-before-loading-the-connections.md)
  already names it). The format reads up to 1,000,000 iterations; load time, not the format, is
  what rules that out.
- **Only the passwords are protected.** Hostname, protocol and the other attributes are neither
  encrypted nor authenticated, so anyone who can write the file can point a stored password at a
  host of their own.
- **A file without a password is only obfuscated.**

Raising the iteration count inside 2.9 fixes none of the structure. Fixing it changes the bytes
on disk, so it is a new format, and a new format means deciding what this build reads, what it
writes, and how a user's existing file gets from one to the other. The maintainer made these
decisions on 2026-12-10. This record writes them down.

## Versions

- **The new format is ConfVersion `3.0`, always written as X.Y.** Older builds parse the
  attribute with `Convert.ToDouble`: `3.0` is above their maximum of 2.9 and gets the existing
  incompatible-version dialog. `3.0.0` would throw a `FormatException` with no dialog, and
  `2.10` would read as 2.1 and be refused as a legacy file. An older build that refuses a 3.0
  file at startup never marks a file as loaded, so its autosave cannot overwrite it.
- **The rule "a build reads exactly one version" becomes "every format this build writes, it can
  read".** That rule lives in [platform-findings](../platform-findings.md#encryption) and in the
  test `ConfVersionSerializedIsTheOnlySupportedVersion`, not in
  [ADR-0014](0014-delete-rather-than-keep.md). ADR-0014 deleted the formats older than 2.9 and
  stays as it is: pre-2.9 files and upstream mRemoteNG files are still refused by version.
- **The 2.9 reader stays until a separate decision. The 2.9 writer** (the "2.9 compatible"
  format setting, the 2.9 export, and saving a 2.9 file as 2.9) **is removed two releases after
  the release that first ships 3.0** (#328). Without an end date, the writer would be one more
  thing that has to keep building for good, which is the cost
  [ADR-0001](0001-fork-to-do-one-thing.md) and ADR-0014 exist to avoid.
- **The root `ConfVersion` alone chooses the decoder.** 2.9 and 3.0 values are never told apart
  by their bytes: a 2.9 envelope starts with a random salt, so about one 2.9 value in 256 starts
  with the byte a 3.0 envelope starts with. An import or a merge does not inspect values either.

## Key derivation and keys

- **PBKDF2-HMAC-SHA512, default 210,000 iterations.** The Options page allows 100,000 to
  2,000,000; a file is read up to 10,000,000. This is a new setting. The existing iteration
  setting holds a SHA-1 count and is used for 2.9 only.
- **The password is encoded as UTF-8 after NFKC normalization, with a strict encoder**
  (`new UTF8Encoding(false, true)`). `string.Normalize` throws on a lone surrogate, and the
  default encoder silently turns one into U+FFFD, so two different passwords could collide.
  Passwords with broken Unicode are therefore rejected when they are set; #338 already does this
  in the password dialog. A password typed to open an existing 2.9 file is not checked, and the
  2.9 path keeps its low-byte encoding unchanged.
- **One derivation per file, not per value.**
- **No Argon2id or scrypt.** Neither is in the .NET base library or in CNG, so either would mean a
  third-party package or hand-written cryptography, which
  [ADR-0015](0015-purge-third-party-dependencies.md) rules out. The file records its KDF by name,
  so a memory-hard KDF can be added later without a format change.
- **A random 256-bit file key**, generated when the file is created and kept for the session. It
  is re-wrapped only when the password, the slots or the strength change, not on every save: a
  fresh key per save would add a full derivation, about 135 ms at the default (measured on the
  development machine), to every autosave. Subkeys come from the file key through HKDF.

## Slots

- **Named key slots each wrap the file key, and any one slot opens the file.**
- **Each slot authenticates its own parameters** (KDF, iterations, salt) as the associated data
  of its wrap. Values never carry slot data, so adding a slot or changing the password does not
  re-encrypt a single value. If the slot list itself needs protecting, that is an HMAC under an
  HKDF subkey of the file key.
- **Slot types:**
  - `password`.
  - `obfuscated`, for a file with no password. It replaces today's trial decryption with
    `"mR3m"`: the loader knows from the slot type that no prompt is needed, and runs no
    210,000-iteration derivation over a public string. The user is warned that such a file is
    only obfuscated.
  - `certificate`: RSA-OAEP-SHA256, falling back to OAEP-SHA1 where the key's provider offers
    nothing better, never PKCS#1 v1.5; or ECDH on P-256 or P-384, then HKDF, then an AES-GCM wrap.
  - `certificate+password`: the wrapping key comes from both secrets, so opening needs the token
    **and** the password. It is the recommended choice for a file that has to stay safe against a
    future quantum computer: the password half is symmetric only.
  - `mlkem-hybrid` (ML-KEM-768 + ECDH): reserved by name, and implemented once ML-KEM keys can
    live in the certificate store or on a token.
- **The file is only as strong as its weakest slot.** The UI says so when it adds a classical
  certificate slot.
- **An unknown cipher, KDF or slot type is refused by name**, never treated as AES. In 2.9 an
  unparseable engine or mode name silently became AES/GCM.

## Encryption

- **A file protected by a password or a certificate is fully encrypted by default**
  (AES-256-GCM), so every attribute is confidential and authenticated, and the "point a password
  at my host" attack no longer works. Per-value encryption remains as an explicitly labelled
  option, with a warning that hostnames and the other attributes are not protected. Binding the
  attribute name (below) does not close that gap; only full-file encryption does.
- **Inside a fully encrypted file, `Password` and `RDGatewayPassword` stay encrypted on their
  own (nested)**, with the per-value envelope below, under an HKDF subkey of the file key.
  Full-file decryption yields the whole document as one `string` (`XmlConnectionsDeserializer`,
  the `FullFileEncryption` branch assigns the decrypted text to `InnerXml`). Without nesting,
  every stored password would be in clear in that one string, and decrypting a password only
  when its connection starts (#339) could not work. 2.9 already nests: with "encrypt the complete
  file" on, `XmlConnectionNodeSerializer` encrypts the two passwords per value before
  `XmlConnectionsDocumentEncryptor` encrypts the document (read from the code, not run). A save
  may write an unchanged value's ciphertext back as it is, so an autosave does not re-encrypt
  every value.
- **The per-value envelope** is version byte || nonce (12) || ciphertext || tag (16). Its
  associated data is `mRemoteUG/3.0|AES-256-GCM|<file-key id>|<attribute name>`. It does not bind
  the connection `Id`, because the reader generates an `Id` when it is missing, and a value bound
  to one could then never be decrypted.
- **No menu of ciphers.** ChaCha20-Poly1305 adds nothing on processors with AES instructions.
- **No DPAPI for the connections file**, because the file has to stay portable between users and
  machines. The default-credentials password in `user.config` is a different case: a per-user
  setting that never travels, which
  [ADR-0050](0050-protect-the-default-credentials-password-with-dpapi.md) protects with DPAPI.
  The two are separate decisions.

## Migration

- **A 2.9 file loads as before and is saved as 2.9 until the user agrees to upgrade.** Otherwise
  the first edit after an update would upgrade the file silently, and an older build sharing it
  would lose it. When a 2.9 file is opened, the user is asked: "Upgrade now / Later / Never for
  this file". "Never" is remembered per file path. The Options page sets the policy: Ask (the
  default), Automatically, or Never.
- **Precedence**, from the most specific rule to the least:
  1. "Never for this file" keeps that file at 2.9, whatever the global policy says.
  2. Otherwise an existing file is saved in the format it was read in, until the user upgrades
     it through the prompt or the policy is Automatically.
  3. A new file, `NewConnectionsFile` included, which writes at once, follows the global format
     setting. Its default is 3.0.

  **The "2.9 compatible" format setting applies only to new files.** An existing 3.0 file always
  stays 3.0 and is never saved back as 2.9. The only way down is the explicit 2.9 export, which
  writes a separate file.
- **Before upgrading, the 2.9 file is copied into a `pre-3.0` subfolder next to the connections
  file.** A fixed name such as `confCons.xml.pre-3.0.bak` beside the file would not do: the
  rolling backup finds its files through the user's backup name format, and a format of
  `{0}.{1}.bak` matches that name, so the pruner would delete it once it fell out of the newest
  N. The subfolder can never match, whatever format is set.
- **Ways back:** the `pre-3.0` copy; the "2.9 compatible" format setting, for files created from
  then on; and the 2.9 export, for an existing 3.0 file. Both writers last until the 2.9 writer is
  removed (#328).

## Passwords and post-quantum cryptography

- **File password rules:** at least 8 characters, with a warning below 15. They apply only when a
  password is set or changed, so a file with a shorter password still opens.
- **Post-quantum:** nothing for the file beyond the slots above. The file's cryptography is
  symmetric only: AES-256 keeps about 128-bit strength against Grover's algorithm, and there is no
  key exchange for a quantum computer to break. Transport, where "harvest now, decrypt later"
  does apply, is PuTTY's and Windows' business, and is documented separately in
  [../post-quantum-key-exchange.md](../post-quantum-key-exchange.md).

## Consequences

- **The file key is held for the session.** [ADR-0048](0048-securestring-is-not-used.md) zeroes
  derived keys after use; under 3.0 the file key, or the key that wraps it, has to stay in memory
  as long as the file is open. Keeping it, and the decrypted passwords, protected in memory is
  future work in #339; nothing here decides it.
- **The implementation follows in five steps**, each with its own PR: one crypto object per file
  behind a seam, with 2.9 output byte-identical (#323); the version gate that reads {2.9, 3.0}
  and refuses unknown names (#324); the 3.0 writer and reader with the password and obfuscated
  slots and full-file encryption (#325); the upgrade flow, the Options page and the password
  rules (#326); the certificate slots (#327).
- **Load time must be measured against ADR-0013 and ADR-0018.** One derivation per file should
  make a large 3.0 file load faster than the same file at 2.9's default, but that is a
  prediction; #325 measures it.

## Alternatives considered

- **Stay at 2.9 and raise the iteration count.** No format change, but load time grows with
  values × iterations, and the attributes stay unprotected.
- **Change only the engine or mode names, without a version bump.** An older build would read the
  unknown name as AES/GCM and then loop on a password prompt that can never succeed.
- **Derive the file key from the password directly, with no slots.** Simpler, but every later key
  type (certificate, token, ML-KEM) would be another format break.
- **Argon2id or scrypt:** out under ADR-0015, as above.
- **A DPAPI slot as the default for files without a password**, which the review recommended.
  Rejected: a DPAPI-protected file opens only for one user on one machine, and the connections
  file has to stay portable.
- **Per-value encryption as the default, with a file MAC for the attributes.** Full-file
  encryption protects the attributes' confidentiality as well, with less format to define.
- **Silent upgrade on first save:** an older build sharing the file would lose it.
- **Full-file encryption alone, with the passwords as plain attributes inside it.** One layer
  fewer, but the decrypted document would hold every password in clear, and #339 could not
  decrypt them on demand.
