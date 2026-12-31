---
date: 2026-12-10
status: accepted
---

# Remove the MAC address property, and let a save drop it from shared files

Amends [ADR-0014](0014-delete-rather-than-keep.md) by one entry on its list of removals.

Every connection carried a **MAC Address** in the config panel's Miscellaneous category, with an
inheritance flag, a default in the settings (`ConDefaultMacAddress`, `InhDefaultMacAddress`), and
a column in the XML connection file and the CSV export. Upstream filled it in for Wake-on-LAN and
for the external-tool variables. This fork has neither, so nothing read the value: it could be
typed in, saved and loaded, and had no effect anywhere. All of it is removed: the property and its
inheritance flag, the two settings, the two strings, the config panel rules, and the serializer
attributes and columns.

**This removal drops data from shared files, and that was accepted deliberately.** A connection file
from mRemoteNG, or one saved by an earlier build of this fork, still loads: `MacAddress` and
`InheritMacAddress` are not read and are not reported. Saving it again writes neither attribute, so
anyone who opens the same file in mRemoteNG afterwards finds every MAC address empty. The value
cannot be recovered from a file this build has saved. The XML schema keeps `MacAddress` as an
optional attribute, as it already does for the removed VNC and external-application attributes, so
a file written by mRemoteNG is still valid against it.

The code is one `git revert` away; the values a save has dropped are not.

## Alternatives considered

- **Hide it, keep it as a round-trip field** (`[Browsable(false)]`, still read and written): files
  shared with mRemoteNG would keep their MAC addresses. It would mean carrying a property, an
  inheritance flag, two settings and two serializer columns that this application never uses, on
  behalf of another application, which is the kind of residue ADR-0014 exists to remove. The fork
  makes no promise to round-trip mRemoteNG-only fields, and does not do so for the VNC and
  external-application attributes either.
- **Keep it visible as it was:** a field that invites input and does nothing with it.
