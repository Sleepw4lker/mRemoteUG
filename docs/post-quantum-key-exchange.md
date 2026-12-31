# Post-quantum key exchange for SSH and RDP

An attacker who records encrypted traffic today could decrypt it later, if a quantum computer
ever breaks the key exchange that protected it ("harvest now, decrypt later"). For mRemoteUG
that traffic is the SSH and RDP sessions themselves. Their encryption is negotiated by PuTTY
and by Windows, not by mRemoteUG, and both can use a post-quantum **hybrid** key exchange: a
lattice-based method run together with a conventional elliptic-curve one.

This page says what to switch on, where, and what the other end has to support. Every
version number and setting is taken from the source linked beside it; where something could
not be checked, the page says so.

## SSH through PuTTY

mRemoteUG starts the PuTTY you point it at and passes the Connection's **PuTTY Session**
setting with `-load`; the default is PuTTY's `Default Settings`. So the key exchange is
whatever that PuTTY Profile says.

**What PuTTY offers.** The manual for PuTTY 0.85, section 4.18.1 "Key exchange algorithm
selection", lists three post-quantum hybrids on the Kex panel:

- *NTRU Prime / Curve25519 hybrid*: Streamlined NTRU Prime, "run in parallel with a
  conventional Curve25519-based method ... in such a way that it should be no *less* secure
  than that commonly-used method".
- *ML-KEM / Curve25519 hybrid* and *ML-KEM NIST ECDH hybrid*: ML-KEM "hybridised with
  Curve25519" in the first, "with NIST P384 or P256" in the second.

**What 0.85 sends by default.** Measured with PuTTY 0.85 (signed release build) against a
local listener that recorded the client's key-exchange offer, with no saved
`Default Settings`. The post-quantum methods come first:

```
sntrup761x25519-sha512
sntrup761x25519-sha512@openssh.com
mlkem768x25519-sha256
mlkem1024nistp384-sha384
mlkem768nistp256-sha256
curve448-sha512
curve25519-sha256
...
```

So a PuTTY 0.85 profile left at its defaults already prefers a post-quantum hybrid. Use
PuTTY 0.85 or later. Which release first added each method is in PuTTY's change log; this
page was checked against 0.85 only.

**Check a saved profile.** A profile created or changed earlier keeps its own order. In
PuTTY, load the profile, open **Connection > SSH > Kex**, and in "Algorithm selection policy"
move *NTRU Prime / Curve25519 hybrid* and the two *ML-KEM* entries to the top, above the
"warn below here" line. The list works like the cipher list (manual section 4.20): drag an
entry, or use the Up and Down buttons, and PuTTY "will search down the list from the top
until it finds an algorithm supported by the server". Save the profile.

**The server has to offer one too.** SSH picks a method both ends support. If the server
offers no post-quantum hybrid, PuTTY falls back to the next method on its list, without a
warning as long as that method is above the "warn below here" line. Check the server's own
documentation for which of the names above it supports.

Sources:

- PuTTY 0.85 manual, sections 4.18.1 and 4.20, as shipped in the release (`putty.chm`); the
  same manual online: <https://the.earth.li/~sgtatham/putty/0.85/puttydoc.txt>
- PuTTY change log: <https://www.chiark.greenend.org.uk/~sgtatham/putty/changes.html>

## RDP

mRemoteUG hosts the Remote Desktop client control that ships with Windows, so its TLS is the
machine's Schannel configuration, set by an administrator for the whole machine, not per
Connection. (That the hosted control follows the machine-wide setting is assumed from how
Windows works, not tested; see "Not confirmed here" below.)

**What Windows offers.** Microsoft's page "TLS Supported Groups in Windows 11 versions 24H2,
Windows Server 2025, and later" lists these ML-KEM groups for the Microsoft Schannel
Provider. All are TLS 1.3 only and none is available in the legacy FIPS mode:

| Group | Kind |
|---|---|
| `x25519_mlkem768` | hybrid, X25519 + ML-KEM-768 |
| `secp256r1_mlkem768` | hybrid, P-256 + ML-KEM-768 |
| `secp384r1_mlkem1024` | hybrid, P-384 + ML-KEM-1024 |
| `mlkem512`, `mlkem768`, `mlkem1024` | ML-KEM alone, no classical part |

The hybrids are the ones this page is about. Microsoft's blog post on RDP (linked below)
describes the point of a hybrid: the handshake stays protected if either the classical or the
post-quantum part remains secure.

**Off by default.** The same page: "These groups are disabled by default, and must be
enabled using one of the configuration methods linked at the end of this article." The
groups enabled by default on Windows 11 24H2 and later are `curve25519`, `nistP256` and
`nistP384`.

**Which Windows.** At the time of writing (page updated 2026-10-20), Microsoft describes the
groups as available "in the latest Windows Insider Preview builds", with these minimum
builds:

- Windows 11 24H2 and 25H2: 26100.8514
- Windows 11 26H2: 28000.2173
- Windows Server 2025: 29550 (a Windows Server preview build)

Both ends need it: the machine running mRemoteUG and the RDP server. TLS 1.3 itself is
supported "starting in Windows 11 and Windows Server 2022"; an older server, or one that does
not have the groups enabled, negotiates a classical group.

**Switching them on.** Microsoft documents two ways, both machine-wide:

- **Group Policy.** Computer Configuration > Administrative Templates > Network > SSL
  Configuration Settings > **ECC Curve Order**, in Microsoft's words "with the priority list for
  all supported groups you want enabled", so list the classical groups as well as the new
  ones. Microsoft's TLS management page says a new curve priority list becomes "active on the
  next reboot after receiving the policy settings".
- **PowerShell**, the TLS module: `Get-TlsEccCurve` shows the current order and
  `Enable-TlsEccCurve -Name <group> -Position 0` puts a group first. Microsoft's post-quantum
  blog post on RDP enabled a hybrid on a Windows Server 2025 host with
  `Enable-TlsEccCurve -Name SecP384r1_MLKEM1024 -Position 0`, and states that the client
  "must also support TLS 1.3 and the same hybrid group".

The setting is system-wide: it changes TLS for every program on the machine that uses
Schannel, not only for RDP. Microsoft's blog post presents RDP over a hybrid group as possible
rather than recommended for that reason, and warns that changing the group order can cause
regressions. Test on one machine first.

**Not confirmed here.** mRemoteUG has not been tested against an RDP server with these
groups enabled. Microsoft's pages do not say whether the RDP UDP transport, RD Gateway
connections or Network Level Authentication change anything; they cover the TLS connection
only.

Sources:

- TLS Supported Groups in Windows 11 versions 24H2, Windows Server 2025, and later:
  <https://learn.microsoft.com/en-us/windows/win32/secauthn/tls-supported-groups-in-windows-11-24h2-and-later>
- Protocols in TLS/SSL (Schannel SSP):
  <https://learn.microsoft.com/en-us/windows/win32/secauthn/protocols-in-tls-ssl--schannel-ssp->
- Manage Transport Layer Security (TLS) in Windows Server, "Manage TLS ECC order":
  <https://learn.microsoft.com/en-us/windows-server/security/tls/manage-tls>
- Enable-TlsEccCurve:
  <https://learn.microsoft.com/en-us/powershell/module/tls/enable-tlsecccurve>
- Microsoft Post Quantum Crypto Tech Blog, "Remote Desktop Protocol and PQC TLS 1.3 Hybrid"
  (2026-10-05):
  <https://techcommunity.microsoft.com/blog/post-quantum-crypto-tech-blog/remote-desktop-protocol-and-pqc-tls-1-3-hybrid/4562178>

## What mRemoteUG does not do

mRemoteUG does not change any of these settings. It does not edit PuTTY Profiles or the
Windows TLS configuration, and it does not report which key exchange a session negotiated.

## The connections file

The connections file is a different matter: it is encrypted symmetrically (AES-GCM, with a
key derived from a password) and involves no key exchange. File format 3.0
([ADR-0051](adr/0051-connections-file-format-3-0.md)) defines a `certificate+password` slot,
which needs both a certificate and the password to open the file. It is the recommended
choice for a file that has to stay safe against a future quantum computer.
