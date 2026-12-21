# Code signing policy

**Unsigned release candidate.** No signing certificate or SignPath approval has been obtained. The build workflow creates unsigned test artifacts only. A checksum detects differences from the published bytes. It does not establish publisher identity.

AI Infused Anarchy is the proposed maintainer, reviewer and release approver. Require multi-factor authentication on repository and signing accounts. Review external changes before merging. Require manual approval for each signing request. Sign only the application built from reviewed repository source via a verified build. Never sign an external client, library, firmware or scan. Record the commit, release version and checksums. See [Privacy](PRIVACY.md).

Before enabling signing, confirm provider eligibility, identify maintainers and approvers, configure artifact and identity restrictions, and add any required attribution. Verify the signed executable before packaging and generating final checksums. A file review by Microsoft does not sign the executable.
