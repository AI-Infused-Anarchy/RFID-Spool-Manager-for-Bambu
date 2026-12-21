# RFID Spool Manager for Bambu

**Windows 11 x64 · 0.1.0-beta.14 · Unsigned · GPL-3.0-only**

Manage your own filament spools from a Windows desktop. Search by material, color or UID, compare scans by production date, save favorites and review a spool before saving it locally. The app groups matching profiles while preserving individual scan choices. A newer production date does not guarantee a different filament formulation.

## Start here

1. Extract the complete portable ZIP to a local folder. Launch RFIDSpoolManagerForBambu.exe. Keep Windows protections enabled. Stop if Windows blocks this unsigned build.
2. Browse the samples or select **Sync GitHub** to fetch the pinned public catalog. The first sync can take several minutes. Browsing cached metadata works offline.
3. For hardware, see [setup and limitations](QUICKSTART.txt). Choose **Reader setup** and select the compatible client from a trusted installation. Use **Connect reader** before scanning. The reader and firmware are separate.

This is an independent community project with no affiliation with or endorsement by Bambu Lab. The catalog represents tag data. It cannot verify the actual filament manufacturer, composition, print safety or authenticity.

## Reader setup and inspection

Reader setup shows the saved path, executable validation and last manual USB check this session. Opening the panel does not contact hardware. Choose **Check reader** for a fresh read-only check. **Choose client** changes the saved selection for this Windows account. Settings and programming history stay on the PC.

The first tag poll allows up to three attempts for an empty field. Selected client errors (-4, -7, -18, -21) can trigger a single retry during detection or the initial read-only type and snapshot inspection after 500 ms. The target is rechecked. History, authentication, confirmation, all post-confirmation operations and writes do not automatically retry. An uncertain sector write can be checked by readback without resending it. Stop and keep recovery files if completion is uncertain.

Read Tag compares programmed spools against local and imported records separately. Existing version 1 backups work without conversion. Each line uses the latest recorded operation for that UID, including resets and rewrites. A conflict can mean the backup is older. Check the original PC before relying on either record. A match describes data only.

## Back up or move your library

1. Close other copies of the app. On the source PC open **Backup & Restore**, check the totals, enter a unique passphrase of 12–256 characters twice and choose **Create backup**. Keep the password separately. Use a new filename. Wait for verification before removing a USB drive.
2. On the destination PC, sync the public catalog separately for matching names and public favorites. Open **Backup & Restore**, enter the password once and choose **Restore backup**. Review the creation date, counts and additions before confirming. Only open files you trust.
3. Compare Favorites, Local library and **Programming history → Imported history**. Restart and check the counts again. This edition checks restored and local jobs together before and after confirmation when capability is unavailable. A complete chain from a blank tag and a matching live scan are required in this case. Only proceed if you independently recognize your expendable chip. A genuine tag can contain the same data. Keep the original PC and backups intact.

The version 1 format includes favorites, saved scans, recovery bundles and journals, creation time and catalog revision. It excludes session-only imports, the downloadable catalog cache, device settings and scheduled backup settings. Identical records are skipped. A different scan with the same UID or a different job with the same ID stops the merge. Limits are 10,000 scans, 1,000 jobs, 32 MiB of job data and 1 MB of favorites. Unreadable saved data stops the operation.

Before a merge, the destination saves an encrypted snapshot under %LOCALAPPDATA%\BambuSpoolManager\Backups with the incoming password. Restore is additive. A snapshot cannot automatically remove later additions. Keep manual copies off the PC. Optional daily backups run on normal exit, once per day, retaining five files in a dedicated folder on a fixed drive.

## Before using hardware

Read Tag inspects the tag before offering a local save. Only a verified empty Gen 2 CUID is reported as blank. Write Tag and Reset Tag require separate confirmation. Use only your own expendable Gen 2 CUID with genuine tags removed. A previously programmed chip may require verified local write history. Reset preserves the manufacturer block and current UID. A matching UID alone cannot establish chip identity.

Earlier builds were tested with one Proxmark3 Easy and a limited set of tags. This edition has synthetic test coverage. Compatibility with other hardware, tag batches and printer firmware is unverified. Failure can permanently damage a tag. Keep original backups and recovery files. There is no automatic rollback or firmware flashing.

## Build and test

Use PowerShell 7 on Windows x64 with .NET Framework 4.8 and WPF. The scripts use the installed Framework compiler. Run from the extracted source root.

    ./package.ps1

The script runs synthetic tests, builds the x64 GUI, checks the layout and executable header, then verifies the ZIP by extraction. The portable package includes its matching source archive, license and SHA-256 manifest. Outputs go to out/. No reader, downloaded scans or private build files are required. To build just the application, run ./build.ps1 -Portable. The icon is included. Its generator is make-icon.ps1.

[Quick start](QUICKSTART.txt) · [Security](SECURITY.md) · [Privacy](PRIVACY.md) · [Code signing policy](CODE_SIGNING.md) · [Third-party notices](THIRD_PARTY_NOTICES.md) · [Changes](CHANGELOG.md)

## License and support

Copyright © 2026 AI Infused Anarchy. You may redistribute and modify this software under the [GNU General Public License version 3 only](LICENSE). Distributed without warranty, including implied warranties of merchantability or fitness for a particular purpose. Preserve license notices when redistributing.

[Buy Me a Coffee](https://buymeacoffee.com/ai_infused_anarchy) is optional. No features require a payment.
