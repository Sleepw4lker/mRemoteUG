# Cryptography review of the connections file, December 2026

A read-only review of how mRemoteUG protects stored passwords, written on 2026-12-10 as input
to the connections file format 3.0 decision. It has two parts: a synthesis of three
independent reviews, and an adversarial critique of that synthesis. Nothing in the code was
changed by either.

How to read it:

- **Every file and line reference is to master at commit `e1f3179`.** The code has moved
  since; see "Since this review" below. Paths are under `src/mRemoteUG/` unless they start with
  `docs/` or `src/mRemoteUG.Tests/`.
- **Where the synthesis and the critique disagree, the critique's corrections apply.** Points
  the critique corrects are marked *[corrected: critique N]* in the synthesis.
- **The decisions are in [ADR-0051](adr/0051-connections-file-format-3-0.md).** They follow
  this review in most places and depart from it in some, notably: no DPAPI slot for the
  connections file (the file must stay portable), an explicit `obfuscated` slot for files
  without a password, full-file encryption by default, certificate slots, and the backup copy in
  a `pre-3.0` subfolder. Where the ADR and this review differ, the ADR wins.
- "Development machine" means the Windows 11 machine the review was run on. Measurements taken
  there say so.

## Since this review

Changes on master after `e1f3179` that address findings below:

- The FIPS-policy startup warning was removed (#305).
- The dead `EncryptedSecureString` was deleted (#311).
- CSV and XML export leave passwords out by default, and a CSV export warns (#330).
- `SecureString` was removed from the crypto API (#331) and the UI (#338); derived keys and the
  password bytes PBKDF2 reads are zeroed after use
  ([ADR-0048](adr/0048-securestring-is-not-used.md)). #338 also rejects lone surrogates when a
  new password is set.
- Default connection passwords are no longer stored in `user.config` (#332).

In progress at the time of writing: the SSH password through PuTTY's `-pwfile` (#291, PR #317),
and DPAPI for the default-credentials password (#315, PR #336). Keeping passwords encrypted in
memory until a connection needs them is #339.

---

# Part 1: Synthesis

The three reviews agree on the main points. The synthesis checked them against
`docs/adr/0014`, `0015`, `0018`, `0001` and the Encryption section of
`docs/platform-findings.md` (around lines 1065-1090).

**Short answer on PQC: it adds no protection to the password-protected connections file.** The
file uses only symmetric crypto: AES-256-GCM with a key derived from a password. No public-key
step exists for a quantum computer to break. Grover's algorithm leaves AES-256 at about 128-bit
strength, and NIST IR 8547 (initial public draft) keeps AES-256 approved
(https://csrc.nist.gov/pubs/ir/8547/ipd). The real weak points are the key derivation, the
hard-coded fallback key, and the SSH password on PuTTY's command line. Fix those first. Then
design the new format so a PQC key slot can be added later without another format change.

## 1. Current state

| Severity | Finding |
|---|---|
| **High** | **SSH password on PuTTY's command line (#291).** `Connection/Protocol/PuttyBase.cs:111-136` passes `-pw <password>`. Any process running as the same user can read it, and process-creation auditing (event 4688) can log it. This undoes the at-rest encryption for every SSH connection that is opened, whatever KDF or PQC choice is made. |
| **High** | **Files without a password are only obfuscated.** The key is the public string "mR3m" (`Tree/Root/RootNodeInfo.cs:48-62`; `XmlRootNodeSerializer.cs:36-39`). Anyone with the file and the public source recovers every password. This is the default case. |
| **High** | **The key derivation is far too weak.** PBKDF2-HMAC-SHA1 at a default of 1000 iterations (`Security/KeyDerivation/Pkcs5S2KeyGenerator.cs:37-41,57-60`; `Properties/Settings.settings:374-376`; `KeyDerivationIterationLimits.cs:15-29`). The Options page stops at 50,000, and files are read up to 1,000,000. OWASP's figure for SHA-1 is 1,300,000 (https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html). The OWASP figures came from secondary sources because the page could not be fetched, so check them against the live page. The `Protected` marker gives an attacker a cheap offline test for each password guess (`Config/Serializers/XmlConnectionsDecryptor.cs:40-57`). *[corrected: critique 2]* |
| **High (structural)** | **One key derivation per stored value.** Every value gets its own salt and a full PBKDF2 (`AeadCryptographyProvider.cs:102-113`). Load time therefore grows with (number of passwords × iterations), as ADR-0018 already notes. Modern iteration counts cannot be reached inside the 2.9 format. *[corrected: critique 3]* |
| **Medium** | **Default credentials in `user.config` use the public "mR3m" key.** `Security/DefaultCredentials.cs:22-48`; `App/Runtime.cs:26-27`. |
| **Medium** | **Default connection passwords are probably stored in cleartext in `user.config`.** `ConDefaultPassword` and `ConDefaultRDGatewayPassword` (`Connection/DefaultConnectionInfo.cs:65-102`). This was inferred from the code and not observed at run time. |
| **Medium** | **Ciphertexts are not bound to their place in the file.** The associated data is only the salt (`AeadCryptographyProvider.cs:108-113,139,208,228,249`). Plaintext attributes such as Hostname and Protocol are not authenticated. Someone who can write the file can point a stored password at their own host. |
| **Medium** | **Non-Latin passwords are weakened.** The password is converted to bytes by keeping the low byte of each character (`Pkcs5S2KeyGenerator.cs:43-55`), so non-Latin-1 characters collide. Separately, the UI accepts a 3-character file password and the provider accepts 1 (`UI/Forms/PasswordForm.cs:133-153`; `AeadCryptographyProvider.cs:38`). |
| **Low** | Dead `EncryptedSecureString` (`Security/EncryptedSecureString.cs`). Keys and passwords are never zeroed (#292). CSV export writes passwords with `SavePassword` on by default (`Security/SaveFilter.cs:5-16`). The FIPS check is probably stale (`App/CompatibilityChecker.cs:22-81`). An unparseable engine or mode name silently becomes AES/GCM (`XmlConnectionsDeserializer.cs:286-289,435-440`). |
| **OK** | **AES-256-GCM is sound.** Random 96-bit nonce, 128-bit tag, a fresh key per value (`AeadCryptographyProvider.cs:25-275`; SP 800-38D). Randomness comes from `RandomNumberGenerator`. RDP credentials stay in-process and are protected by CredSSP/NLA (`RdpProtocol.cs:1189-1193`). The build and signing hashes are appropriate. |

## 2. Recommended target

**ConfVersion 3.0.** Keep writing `EncryptionEngine="AES"` and `BlockCipherMode="GCM"` so that
older builds parse the root cleanly and then refuse the file by version. A version bump is
required: if only the engine or mode names changed, an older build would read the unknown name
as AES/GCM and then loop on the password prompt (`XmlConnectionsDeserializer.cs:192-198,435-440`;
platform-findings, Encryption).

**KDF.**
- PBKDF2-HMAC-SHA512 at a default of 210,000 iterations. PBKDF2-HMAC-SHA256 at 600,000 is the
  equivalent alternative.
- The password is encoded as UTF-8 after NFKC normalization, as SP 800-63B asks.
  *[corrected: critique 9]*
- One derivation per file, not per value.
- Allowed range: at least 100,000. The Options page allows up to 2,000,000; files are read up to
  10,000,000.
- Use a new setting (`ConnectionFileKdfIterations`). Do not reuse
  `EncryptionKeyDerivationIterations`, whose stored 1000 is a SHA-1 count; keep it for the 2.9
  path only.
- **Argon2id and scrypt are out under ADR-0015.** They are not in the BCL or in CNG. Adding them
  means a package or hand-written, unaudited crypto, which needs an ADR-0015 amendment. Leave
  `Kdf` as a named attribute so Argon2id can be added later.

**Keys: random file key plus key slots.** This is the synthesis's refinement of the reviews.
- Each save generates a random 256-bit file key. *[corrected: critique 10]*
- Each key slot wraps that file key with AES-256-GCM, with the header as associated data.
- In 3.0, the password slot's wrapping key comes from PBKDF2 over the password and a per-file
  salt. HKDF splits the file key into value and full-file subkeys.
- **Why slots now:** a DPAPI slot, and later TPM or ML-KEM recipient slots, can then be added
  without another format break or re-encrypting the values. In 3.0, the "no file password" case
  can keep the current behaviour (the fixed default key) until the protection-mode decision
  (Decision 3) is made. *[corrected: critique 14]*

**AEAD.**
- AES-256-GCM, random 96-bit nonce, 128-bit tag.
- Value envelope: `0x03 || nonce12 || ciphertext || tag16`.
- Associated data: a canonical header, e.g.
  `mRemoteUG/3.0|AES-256-GCM|PBKDF2-HMAC-SHA512|<iterations>|<salt>|<slot ids>`, followed by the
  attribute name. *[corrected: critique 5]*
- Do not bind the connection `Id`. The reader invents a GUID when `Id` is missing
  (`XmlConnectionsDeserializer.cs:443-450`), and those values could then never be decrypted.
- No menu of ciphers. ChaCha20-Poly1305 adds nothing on CPUs with AES instructions.

**Configurability.** The file records its own algorithm and work factor. The user chooses:
- Format: "3.0 (recommended)" or "2.9 (compatible)".
- KDF strength.
- Upgrade older files: Ask (default), Automatically, or Never.
- Later: protection mode (password, or DPAPI for the current user).

An unknown `Cipher`, `Kdf` or slot type in a 3.0 file is refused by name, never treated as AES.

**Migration.**
- Read 2.9 and 3.0. The 2.9 path stays byte-for-byte on the existing `AeadCryptographyProvider`
  and `Pkcs5S2KeyGenerator`. Write 3.0.
- Save in the format the file was read in until the user agrees to upgrade. Otherwise the first
  edit after an update would silently upgrade the file, and older builds would lose it
  (`XmlConnectionsSaver.cs:32`).
- "Upgrade now" saves at once and writes a fixed `confCons.xml.pre-3.0.bak` that the rolling
  backup never rotates out. *[corrected: critique 6]*
- An older build refuses a 3.0 file with its version dialog. At startup no file is then marked as
  loaded, so autosave does not overwrite it (`Connection/ConnectionsService.cs:251`).
- Ways back: the `.bak`, the "2.9 (compatible)" format setting, and a "2.9 compatible" XML export.
- Upstream and pre-2.9 files stay refused under ADR-0014
  (`docs/adr/0014-delete-rather-than-keep.md:65-77`).

**ADR position.**
- **Reading two current versions does not contradict ADR-0014.** ADR-0014 deleted older formats;
  it does not require that only one version be readable. One review says the change amends
  ADR-0014. The synthesis disagrees, because the "exactly one version" rule lives in
  `docs/platform-findings.md` (Encryption) and in the test
  `ConfVersionSerializedIsTheOnlySupportedVersion`
  (`src/mRemoteUG.Tests/Config/Serializers/ConnectionSerializers/Xml/XmlRootNodeSerializerTests.cs:115`).
- That rule should become "every format this build writes, it can read". This needs a new ADR
  plus an update to platform-findings.
- **ADR-0015 stays as it is.** `ProtectedData` ships in the WindowsDesktop shared framework, so
  DPAPI needs no `PackageReference`. One of the reviews checked this in the installed framework.

**PQC.**
- **Connections file:** no benefit, as explained at the top.
- **Where PQC would add real protection** (all future scope, each needing its own ADR and a check
  against ADR-0001's "lean" goal):
  1. **Sharing a file between users through public keys.** A recipient slot per user: hybrid
     ML-KEM-768 + ECDH P-256, through HKDF, wrapping the file key. This is the case "harvest now,
     decrypt later" applies to. `MLKem.IsSupported` is True on the development machine, and
     Microsoft made ML-KEM generally available in CNG with KB5068861
     (https://techcommunity.microsoft.com/blog/microsoft-security-blog/-/4469093). Windows cannot
     export ML-KEM keys as PKCS#12, so the private keys would need DPAPI or TPM protection.
     *[corrected: critique 4]*
  2. **Admin-signed connection files.** ML-DSA-65 or CompositeMLDsa, both `[Experimental]` under
     SYSLIB5006. SLH-DSA is not supported on Windows. *[corrected: critique 1]*
  3. **Transport, which mRemoteUG does not control:**
     - PuTTY 0.83+ offers hybrid ML-KEM key exchange, if the server supports it
       (https://lists.tartarus.org/pipermail/putty-announce/2025/000041.html).
       *[corrected: critique 17]*
     - RDP over TLS 1.3 can use Schannel's ML-KEM groups. They are off by default and switched on
       machine-wide
       (https://learn.microsoft.com/en-us/windows/win32/secauthn/tls-supported-groups-in-windows-11-24h2-and-later,
       https://techcommunity.microsoft.com/blog/post-quantum-crypto-tech-blog/remote-desktop-protocol-and-pqc-tls-1-3-hybrid/4562178).
     - At most, mRemoteUG can document these settings or detect them.
  - TPM key wrapping has no PQC algorithms (TPM 2.0 offers RSA and ECC only).
    *[corrected: critique 16]*

## 3. Staged plan (one issue each, in dependency order)

1. **#291: pass the SSH password to PuTTY without `-pw`.** Use `-pwfile` (PuTTY 0.77+) with a
   short-lived file restricted by ACL, or a named pipe. Whether PuTTY accepts a pipe path is
   unverified. **needs-a-lab.** A PuTTY 0.85 loopback probe works on the development machine; a
   real server needs a lab test.
2. **Leave Password and RDGatewayPassword out of the `ConDefault*` settings,** and clear any value
   already stored. Confirm the cleartext write first, since it was inferred. **ready-for-agent.**
3. **Store the DefaultCredentials password with DPAPI (`ProtectedData`, CurrentUser).** Migrate
   once: read the old "mR3m" envelope, then rewrite with DPAPI. **ready-for-agent.**
4. **Delete the unused `EncryptedSecureString` (ADR-0014),** and zero derived keys and password
   bytes with `CryptographicOperations.ZeroMemory` (part of #292). **ready-for-agent.**
5. **ADR: connections format 3.0.** Covers the KDF, key slots, associated data, UTF-8/NFKC, the
   read-2.9-and-3.0 rule, the upgrade policy and the fixed backup, why PBKDF2 and not Argon2id
   (ADR-0015), and the platform-findings update. **needs a decision** (Section 4).
6. **Refactor without changing behaviour:** add an `EncryptionProfile` value and one crypto object
   per file behind a seam. 2.9 output must stay byte-identical, and the golden-vector and envelope
   tests must stay green. **ready-for-agent** after step 5.
7. **Version gate:** read the set {2.9, 3.0}, refuse unknown Cipher/Kdf/slot names, and replace
   the pinning test with "every format written is readable" plus "3.0 is refused by a 2.9-only
   gate" (add 3.1 to `AFileAtAnUnsupportedVersionIsRefused`). **ready-for-agent**, depends on
   step 6.
8. **3.0 writer and reader:**
   - Random file key, password slot, PBKDF2-SHA512 over UTF-8/NFKC, the 3.0 envelope, header
     bound into the associated data.
   - New `mremoteng_confcons_v3_0.xsd`.
   - Committed 3.0 fixtures, a known-answer vector that includes a non-ASCII password, tamper
     tests, and a test that counts derivations (one per file).
   - **ready-for-agent.** Add a `--selftest` timing for a large file at the default strength to
     check ADR-0013 and ADR-0018; that timing is **needs-a-lab** only if the development machine
     is not representative.
9. **Upgrade flow and Options page:**
   - Save in the format read; the Ask/Automatically/Never prompt; "Never" remembered per file
     path.
   - The fixed `.pre-3.0.bak`.
   - Format and strength controls on the Security page; the "2.9 compatible" export.
   - Lifecycle tests in `XmlSerializationLifeCycleTests`.
   - **ready-for-agent**, then a **needs-a-lab** check on a file shared between an old and a new
     build.
10. **File-password policy:** a higher minimum length and a warning. **needs a decision**
    (length).
11. **DPAPI key slot ("no master password" mode),** replacing "mR3m" for new files. It needs a
    recovery or password slot alongside, or an explicit warning. **needs a decision**, then
    **needs-a-lab** for roaming profiles and administrator password resets.
    *[see critique 15]*
12. **FIPS check:** run 3.0 on a machine with the FIPS policy enabled, then remove or reword the
    warning. **needs-a-lab.**
13. **CSV export:** turn `SavePassword` off by default, or warn. **needs a decision** (small).
14. **Document the transport options** (PQC key exchange in PuTTY sessions, Schannel ML-KEM groups
    for RDP). Docs only. **ready-for-agent**, low priority. *[corrected: critique 17]*
15. **Later, out of 3.0:** an ML-KEM hybrid recipient slot for shared files. It needs its own ADR
    and an ADR-0001 scope check. **needs a decision.**

## 4. Decisions for the maintainer

1. **Approve ConfVersion 3.0 and reading two versions** (amends the platform-findings rule, not
   ADR-0014)? **Recommended: yes.** Without it, the KDF can only be raised as a count, and only up
   to 1,000,000 SHA-1 iterations per value.
2. **Which KDF and default?** **Recommended:** PBKDF2-HMAC-SHA512 at 210,000. Do not add an
   Argon2id package; keep ADR-0015 and leave the `Kdf` name open for later.
3. **What protects a file with no password?** **Recommended:**
   - New files get a DPAPI-CurrentUser slot by default.
   - "Portable, obfuscated only" stays as an explicitly labelled choice, because a DPAPI file
     cannot be opened by another user or on another machine.
   - Ship this after 3.0 (step 11), not inside the first 3.0 release.
4. **How do files get upgraded?** **Recommended:** Ask by default, never silent, with a fixed
   `.pre-3.0.bak` and a "2.9 compatible" format and export to go back.
5. **What does the header authenticate?** **Recommended:**
   - Bind the format header and the attribute name into each value's associated data now.
   - Do not bind the connection Id.
   - Leave a canonical-XML file MAC out of 3.0. Users who need the plaintext attributes such as
     Hostname protected should use full-file encryption.
6. **Minimum file-password length?** **Recommended:** at least 8 characters enforced, with a
   warning below 15 (SP 800-63B rev.4).
7. **PQC?** **Recommended:**
   - Nothing in the file format now beyond the key-slot hook.
   - ML-KEM only with a future file-sharing-by-public-key feature, under its own ADR.
   - For transport, document the PuTTY and Schannel settings.
   - Treat #291 as the urgent item: it exposes passwords today, whatever the format.

Not verified by the synthesis: the OWASP iteration figures, the Windows KB numbers for ML-KEM in
CNG and Schannel, whether PuTTY's `-pwfile` accepts a named pipe, and whether default connection
passwords really reach `user.config` at run time.

---

# Part 2: Adversarial critique

**Verdict: the recommendation mostly holds. Five things need fixing before it turns into an
ADR.** They are the ML-DSA "experimental" claim, slot ids inside each value's associated data,
the claim about the `Protected` marker, the backup-name collision, and the unhandled
lone-surrogate passwords. The critique checked the synthesis against the code, the .NET 10.0.16
runtime and reference packs on the development machine, ADR-0001/0014/0015/0018 and
platform-findings (Encryption).

## Factual errors

1. **ML-DSA is not experimental in .NET 10.** Checked by reflection on runtime 10.0.16:
   - `MLKem`: not experimental, `IsSupported=True`.
   - `MLDsa`: not experimental, `IsSupported=True`.
   - `CompositeMLDsa`: experimental (SYSLIB5006), `IsSupported=True`.
   - `SlhDsa`: experimental, `IsSupported=False`.

   Correction: "ML-DSA-65 is a stable API and supported on this Windows build; only
   CompositeMLDsa and SLH-DSA are `[Experimental]` (SYSLIB5006); SLH-DSA is not supported on
   Windows."
2. **The `Protected` marker is not a cheap offline test.** `XmlConnectionsDecryptor.cs:40-57`
   decrypts it with the same per-value PBKDF2 as any other value. Every stored password is an
   equally good oracle, because a GCM tag either verifies or it does not. Each guess costs one
   PBKDF2-SHA1 at 1000 iterations (about 13 ms measured on the development machine), and that low
   cost is the real weakness. Correction: drop the marker from the finding and keep the iteration
   count as the cause. In 3.0 the password-slot wrap is the oracle anyway.
3. **"Modern iteration counts cannot be reached inside the 2.9 format" is overstated.** 2.9 reads
   `KdfIterations` up to 1,000,000 (`KeyDerivationIterationLimits.ReadMaximum`). The limit is load
   time (number of values × derivation cost, ADR-0018), not the format. Decision 1 already says
   this correctly; the table row should too.
4. **The ML-KEM PKCS#12 remark is unverified and beside the point.** The decapsulation key (or its
   seed) would be DPAPI-wrapped anyway. Drop the remark or mark it unverified.

## Format and migration risks

5. **Slot ids in each value's associated data break the reason for slots.** The proposed header
   `...|<iterations>|<salt>|<slot ids>` is bound into every value. Adding a DPAPI slot, or
   changing the password (new salt or iterations), then changes the associated data of every
   value, so every value has to be re-encrypted. That contradicts "added without another format
   break or re-encrypting the values". The KDF parameters also belong to the password slot, not to
   values: with a random file key, values are never derived from PBKDF2. Correction:
   - Value associated data: `mRemoteUG/3.0|AES-256-GCM|<file-key id>|<attribute name>`.
   - Each slot authenticates its own parameters (kdf, iterations, salt) as the associated data of
     its wrap.
   - If the slot list itself needs authenticating, use an HMAC under an HKDF subkey of the file
     key.
6. **The fixed `.pre-3.0.bak` can be pruned.** `FileBackupLookup` finds backups with
   `string.Format(BackupFileNameFormat, fileName, "*")`, and the user can change that format. The
   default (`{0}.{1:...}.backup`) does not match `confCons.xml.pre-3.0.bak`. A user format of
   `{0}.{1}.bak` does, and `FileBackupPruner` would then delete the file once it falls out of the
   newest N, since a name that does not parse falls back to the file's write time. Correction:
   choose the name or folder so it can never match the search pattern (for example a `pre-3.0`
   subfolder), or exclude it explicitly, and add a test with a `.bak` format.
7. **Keep `ConfVersion` in X.Y form.** Older builds parse it with `Convert.ToDouble`
   (`XmlConnectionsDeserializer.cs:175`):
   - "3.0" is refused cleanly by `MaxSupportedConfVersion=2.9` through the incompatible-version
     dialog.
   - "3.0.0" throws `FormatException`, with no dialog.
   - "2.10" reads as 2.1 and is refused as legacy.

   Write this into the ADR.
8. **Do not tell 2.9 and 3.0 values apart by their leading byte.** The `0x03` envelope byte
   cannot do it: a 2.9 envelope starts with a random salt, so about 1 in 256 2.9 values also start
   with 0x03. Correction: the root `ConfVersion` alone selects the decoder, and an import or merge
   never sniffs per value.
9. **Normalization can throw on passwords 2.9 accepted.** `string.Normalize(FormKC)` throws
   `ArgumentException` on a lone surrogate (checked), and default `Encoding.UTF8` silently turns
   one into U+FFFD, so two passwords can collide. Correction: the password form rejects
   ill-formed UTF-16, and the 3.0 path uses `new UTF8Encoding(false, true)`. The 2.9 low-byte path
   stays as it is.
10. **"Random file key on each save" adds a PBKDF2 to every autosave.** At the proposed default
    that is about 135 ms each time (SHA-512 at 210,000 measured on the development machine;
    SHA-256 at 600,000 was 327 ms). Saves run on a background thread (`SaveConnectionsAsync`), so
    this is cost, not a UI freeze. Correction:
    - Keep the file key and the password slot stable for the session.
    - Re-wrap only when the password or KDF changes.
    - Random 96-bit nonces stay far inside the 2^32 limit per key.

    It conflicts somewhat with #292 (zeroing): the key-encryption key or file key has to be held
    for the session, so say so.
11. **Global format setting versus per-file behaviour.** The plan does not say which wins: the
    global "Format 3.0/2.9" setting, "save in the format read", or "Never" remembered per path. It
    also leaves out `NewConnectionsFile`, which writes at once with `forceSave` and would create
    3.0 files that an older build on a shared path cannot open. Define the precedence, and state
    that new files follow the global setting.
12. **Checked and correct:** an older build refuses a 3.0 startup file and calls
    `Application.Exit()` (`Runtime.cs` around line 160). `IsConnectionsFileLoaded` is set only
    after a successful load (`ConnectionsService.cs:149`), so autosave cannot overwrite the file.
    One residual path: "Create New" in `ShowLoadConnectionsFailedDialog` lets the user choose the
    same path, behind the standard overwrite prompt. That is acceptable.

## Security design

13. **Binding the attribute name does not fix the Medium "redirect to my host" finding.** An
    attacker can still edit the plaintext Hostname of the same connection. Only full-file
    encryption or a file MAC covers that. Say explicitly that the associated-data change does not
    close the finding. Better: offer an HKDF-keyed HMAC over the canonical attribute set in 3.0, or
    make full-file encryption the 3.0 default.
14. **The "no password" case is wasteful in 3.0.** Running a 210k-iteration derivation over the
    public "mR3m", and trial-decrypting with "mR3m" before prompting
    (`ConnectionsFileIsAuthentic`), costs time for nothing. Use an explicit slot type
    (`obfuscated`/`none`) instead of a trial decrypt.

## PQC: overstated and understated points

15. **DPAPI is not quantum-irrelevant on domain-joined machines.** The master key is backed up
    under the domain's RSA backup key, and that blob sits in the user profile. A DPAPI slot
    (Decision 3, step 11) therefore does have a public-key step that "harvest now, decrypt later"
    applies to there. Mention it in step 11. This is from general knowledge of DPAPI and was not
    checked on the development machine.
16. **The TPM line is misleading.** "TPM has RSA and ECC only" implies a quantum exposure. A
    TPM-sealed blob's private part is protected symmetrically under the parent's seed, so
    harvest-now does not apply to local sealing; only import and duplication use asymmetric
    wrapping. The TPM point should say "no PQ algorithms for attestation and import, not a weakness
    for local sealing". Also from general knowledge, not checked.
17. **Transport is understated.** Transport is where harvest-now exposes the very passwords the
    file protects: SSH password auth, and CredSSP over TLS. PuTTY has offered a PQ hybrid
    (sntrup761x25519) since 0.78, not only ML-KEM from 0.83, so most of the SSH side needs no
    action. From recollection, not checked against PuTTY's changelog. Step 14 (document and
    detect) is right; raise it above "low priority".
18. The core claim holds: the file's crypto is symmetric only, AES-256 is about 128-bit strength
    against Grover, and the KDF and #291 come first. One nit: cite NIST IR 8547 as the initial
    public draft.

## ADRs

19. **ADR-0014: no contradiction**, as the recommendation says. The rule that exactly one version
    is readable lives in platform-findings and in `ConfVersionSerializedIsTheOnlySupportedVersion`
    (`XmlRootNodeSerializerTests.cs:115`); the comment on `CreateDecryptor` ("one supported file
    version") also needs updating. There is a tension with the spirit of ADR-0014 and ADR-0001: a
    permanent 2.9 writer (the format setting plus the export) is code that must keep building. The
    new ADR should give the 2.9 writer an end date (for example removed in N+2) instead of keeping
    it open-ended.
20. **ADR-0015: holds.** `System.Security.Cryptography.ProtectedData.dll` is in both
    `Microsoft.WindowsDesktop.App` 10.0.15/10.0.16 and
    `Microsoft.WindowsDesktop.App.Ref/10.0.x/ref/net10.0`, so no `PackageReference` is needed.
    `HKDF` is in the base library. Argon2id and scrypt are in neither the base library nor CNG, so
    ruling them out is correct.

## Holds as written

- AES-256-GCM parameters; the envelope; associated data is only the salt today
  (`AeadCryptographyProvider.cs`).
- PBKDF2-HMAC-SHA1, low-byte password encoding, minimum 1000 and default 1000; Options page
  maximum 50,000, read maximum 1,000,000.
- An unparseable engine or mode name falls back to AES/GCM with only a warning.
- The default credentials use the "mR3m" key (`Runtime.EncryptionKey`). `ConDefaultPassword` and
  `ConDefaultRDGatewayPassword` exist as plain string settings, and `GetSerializableProperties`
  does not exclude Password, so the cleartext write is likely; runtime is still unconfirmed.
- `-pw` is in `PuttyBase.cs`, and work on #291 had started at the time of the review.
- `PasswordForm` minimum 3; `SaveFilter.SavePassword = true`; Id is generated when missing
  (line 450).
- OWASP figures: SHA-1 1.3M, SHA-256 600k, SHA-512 210k (from memory, not re-fetched).
- `MLKem.IsSupported` is True. KB5068861 was not checked.
