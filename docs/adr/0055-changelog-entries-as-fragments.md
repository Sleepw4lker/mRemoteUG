---
date: 2026-12-10
status: accepted
---

# PRs record changelog entries as fragments in changelog.d, collected into CHANGELOG.TXT before a release

[ADR-0037](0037-agents-record-changes-in-changelog-txt.md) had every PR add its entry to the
`Unreleased:` section of `CHANGELOG.TXT`. With several PRs open at once, every one of them adds
its line at the same place, the top of the same section, so each merge put every other open PR
that also adds an entry in conflict on that file. On 2026-12-10 that happened after nearly every
merge; each cost a hand merge of master into the branch and a new CI run per PR, and the hand
merges left `Unreleased:` with two `Removed:` sections.

`CHANGELOG.TXT merge=union` in `.gitattributes` was tried first. A local `git merge` honours it,
but Forgejo's mergeability check does not apply merge drivers (measured on Forgejo 17.0.2: a PR
whose branch merged cleanly with the attribute was still shown as conflicting), so PRs still
showed conflicts and still needed a merge commit each. The attribute stays, for the local merges
it does help.

Each PR now adds its entry as a file of its own, `changelog.d/<issue>-<words>.<section>.txt`, and
does not edit `CHANGELOG.TXT`. Two PRs never touch the same file, so neither can conflict with the
other over the changelog. Before a release is tagged, `Tools/Collect-Changelog.ps1` moves every
fragment into the `Unreleased:` section, under its section in a fixed order (Security, Added,
Changed, Removed, Fixed), and deletes it; the maintainer then tidies the section and renames it
to the version, as before. The release workflow keeps reading `CHANGELOG.TXT`, unchanged.

Every CI run checks that the fragments would collect, and a tag build fails at its start while
any are left, so a release cannot be drafted with entries missing from its notes.

Alternatives: a single `CHANGELOG.TXT` with the union driver (above: Forgejo does not apply it);
generating the notes from Conventional Commit titles (they are written for developers, and the
changelog is written for users); towncrier or a similar tool (a new dependency for what one short
script does).

The cost: between releases, `CHANGELOG.TXT` and the About window's changelog do not show the
unreleased changes; they are in `changelog.d` until collected.

This amends ADR-0037: the rule to record each user-visible change in the same PR stands, but the
entry goes into a fragment, not into `CHANGELOG.TXT` itself.
