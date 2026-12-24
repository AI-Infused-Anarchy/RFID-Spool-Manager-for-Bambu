# RFID Spool Manager for Bambu

**AI Infused Anarchy** • Windows 11 x64 • GPL-3.0-only • Public beta 8 (unsigned)

Manage your own filament spools from a Windows desktop. Search by material, color or UID, compare scans by production date, save favorites and review a spool before saving it locally. The app groups matching profiles while preserving individual scan choices. A newer production date does not guarantee a different filament formulation.

## Start here

Download the **win-x64.zip** asset from [GitHub Releases](https://github.com/AI-Infused-Anarchy/RFID-Spool-Manager-for-Bambu/releases). Beta builds appear under **Pre-release**.

1. Extract the complete portable ZIP to a local folder. Launch RFIDSpoolManagerForBambu.exe. Keep Windows protections enabled. Stop if Windows blocks this unsigned build.
2. Browse the samples or select **Sync GitHub** to fetch the pinned public catalog. The first sync can take several minutes. Browsing cached metadata works offline.
3. For hardware, see [setup and limitations](QUICKSTART.txt). Choose **Reader setup** and select the compatible client from a trusted installation. Use **Connect reader** before scanning. The reader and firmware are separate.

This is an independent community project with no affiliation with or endorsement by Bambu Lab. The catalog represents tag data. It cannot verify the actual filament manufacturer, composition, print safety or authenticity.

## Before using hardware

Read Tag inspects the tag before offering a local save. Only a verified empty Gen 2 CUID is reported as blank. Write Tag and Reset Tag require separate confirmation. Use only your own expendable Gen 2 CUID with genuine tags removed. A previously programmed chip may require verified local write history. Reset preserves the manufacturer block and current UID. A matching UID alone cannot establish chip identity.

Earlier builds were tested with one Proxmark3 Easy and a limited set of tags. This edition has synthetic test coverage. Compatibility with other hardware, tag batches and printer firmware is unverified. Failure can permanently damage a tag. Keep original backups and recovery files. There is no automatic rollback or firmware flashing.

## Publish a Windows release

Set `AssemblyInformationalVersion` in `Setup.cs` to a new version and commit the change. Push a matching tag with a lowercase `v` prefix. For example, for version `1.0.0-beta.1`, run `git tag v1.0.0-beta.1` and `git push origin v1.0.0-beta.1`.

After tests and packaging pass, GitHub Actions publishes the unsigned Windows ZIP, matching source ZIP and both SHA-256 checksums. A suffix such as `-beta.1` marks a prerelease. Use a tag like `v1.0.0` for a stable release. The Windows workflow skips `-mac-preview.` tags. Branch pushes, pull requests and manual runs only build and test.

## Build and test

Use PowerShell 7 on Windows x64 with .NET Framework 4.8 and WPF. The scripts use the installed Framework compiler. Run from the extracted source root.

    ./package.ps1

The script runs synthetic tests, builds the x64 GUI, checks the layout and executable header, then verifies the ZIP by extraction. The portable package includes its matching source archive, license and SHA-256 manifest. Outputs go to out/. No reader, downloaded scans or private build files are required. To build just the application, run ./build.ps1 -Portable. The icon is included. Its generator is make-icon.ps1.

[Quick start](QUICKSTART.txt) · [Security](SECURITY.md) · [Privacy](PRIVACY.md) · [Code signing policy](CODE_SIGNING.md) · [Third-party notices](THIRD_PARTY_NOTICES.md) · [Changes](CHANGELOG.md)

## License and support

Copyright © 2026 AI Infused Anarchy. You may redistribute and modify this software under the [GNU General Public License version 3 only](LICENSE). Distributed without warranty, including implied warranties of merchantability or fitness for a particular purpose. Preserve license notices when redistributing.

[Buy Me a Coffee](https://buymeacoffee.com/ai_infused_anarchy) is optional. No features require a payment.
