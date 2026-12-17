# RFID Spool Manager for Bambu • Mac preview 4

Choose arm64 for Apple Silicon or x86_64 for Intel. Extract the ZIP and move the app to Applications. Built for macOS 13+, tested in CI on macOS 15 only. The app and included native helper are ad hoc signed, without Apple Developer ID or notarization. Gatekeeper may block the download. Keep security protections enabled. Developers can build from the included source.

Connect one Proxmark3 Easy (PM3 GENERIC, AT91SAM7S512 Rev A or Rev B) with matching bootrom and OS v4.21611-636-gda509461b, optionally suffixed -suspect. Start with Connect and no tag. No separate Iceman installation or firmware flashing. No physical Mac reader or tag has been tested. Hardware support is experimental. The independent helper includes upstream features beyond this app. Use the app controls for personally owned filament tags only.

Sync retrieves pinned public data on request. No catalog, local backups or firmware images ship in this package. Private scans and recovery data use the Mac Keychain. Preserve original backups. Write only to expendable blank Gen 2 CUIDs after confirmation. An AMS may damage Block 0. Verification cannot guarantee future use. Mac reset and rewriting are unavailable. See Source/macOS/README.md for storage, privacy and recovery details. Its external client setup applies to the separate universal edition.

## License and corresponding source

Copyright 2026 AI Infused Anarchy. Independent application and icon under GNU GPL v3 only, provided without warranty. No vendor affiliation. Product names belong to their owners. The executable distribution includes its corresponding source, build scripts and notices. From the extracted Source folder on the same architecture with Apple command line tools run

    bash macOS/build-local.sh --offline

The script uses vendor/pm and vendor/lz, keeps the generated version record, skips unneeded Lua data products and regenerates the helper fingerprint so modified builds can run. Signatures and fingerprints can vary. To build from the pinned upstream repositories instead use the instructions in Source/macOS/LOCAL-BUILD.md.

* Iceman Proxmark3 by Proxmark3 contributors, GPLv3 or later, separate executable. https://github.com/RfidResearchGroup/proxmark3/commit/da509461b734a61994f8e430e3151e9084bf9718
* AI Infused Anarchy modified the Intel build on 2026-12-17 to select fallback implementations for two optional AVX modules. The modified sources and Intel.patch are included in the Intel ZIP. The Intel client reports -dirty-suspect. The unmodified ARM client reports -suspect. The app checks the packaged helper hash, client version and device firmware independently.
* LZ4 library, BSD-2-Clause, https://github.com/lz4/lz4/tree/ebb370ca83af193212df4dcbadcc5d87bc0de2f0/lib
* See the app Contents/Resources for GPL, Iceman authors, LZ4, Apache 2.0 (mbed TLS), and other component notices. Original copyright notices and license terms remain in Source/vendor. Included GPL components use version 3 where a choice is available. Apple system libraries are provided by macOS.
* Source/THIRD_PARTY_NOTICES.md describes external data and the Windows distribution. The Mac bundle includes the Iceman client as described here.
