# Code signing policy

**Unsigned release candidate.** No signing certificate or SignPath approval has been obtained. The build workflow produces unsigned artifacts and publishes them to GitHub Releases on matching Windows version tags. A checksum detects differences from the published bytes. It does not establish publisher identity.

AI Infused Anarchy is the proposed maintainer, reviewer and release approver. Require multi-factor authentication on repository and signing accounts. Review external changes before merging. Require manual approval for each signing request. Sign only the application built from reviewed repository source via a verified build. Never sign an external client, library, firmware or scan. Record the commit, release version and checksums. See [Privacy](PRIVACY.md).

Before enabling signing, confirm project eligibility with SignPath, identify the actual GitHub maintainers and approvers here, configure artifact and identity restrictions, and add the required provider attribution to this policy and release links if approved. Verify the signed executable before packaging and generating final checksums.
