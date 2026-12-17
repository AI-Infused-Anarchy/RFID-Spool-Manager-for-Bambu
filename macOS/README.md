# RFID Spool Manager for Bambu • Mac preview 4

Independent GPLv3 project by AI Infused Anarchy. macOS 13+ on Apple Silicon or Intel. Experimental hardware support. No affiliation with Bambu Lab.

For the native bundled prerelease see BUNDLED.md in the repository or README.md at the top of the extracted package. The following setup is for the universal external-client edition only.

Extract the ZIP and move the app to Applications. This development package is ad hoc signed only. No Apple Developer ID or notarization. Gatekeeper can block it. Keep protections enabled. Build locally from Source.zip or branch codex/macos with a current Xcode command-line toolchain (CI uses macOS 15). From the extracted source root:

    bash macOS/build.sh

No Git checkout, reader, package manager, external packages or signing account is needed to build the app from Source.zip. The script writes the universal app ZIP, SHA256SUMS.txt and Source.zip under out/mac. It runs synthetic tests with isolated temporary storage. Use a current Xcode Swift compiler and SDK. End users only need a compatible macOS to browse, plus the external native client for hardware.

Sync GitHub explicitly to download the 53 MB pinned public catalog. The app verifies its hash and caches the archive for offline browsing. Catalog changes require a new reviewed pin. Buy Me a Coffee opens a third-party page in your browser. No telemetry. No local scans or keys are transmitted by this app. No client, catalog dump, drivers or firmware are bundled.

Inspect original 1024-byte hf-mf-UID-dump.bin files via Import. Never select a key file. Read Tag and Import offer review before saving. Originals stay unchanged. Windows encrypted records cannot be imported. The library and recovery copies are encrypted using a local Keychain secret. Keep the original files and Keychain safe. Losing this secret may make recovery impossible. Data is in ~/Library/Application Support/AIInfusedAnarchy/SpoolManager. Favorites and client location use preferences. Client commands use a temporary directory that can contain sensitive files. Never share diagnostic logs or temporary files. If a crash leaves files under SpoolManager-Sessions in your user temporary directory, reader operations stop. Quit the app and client before examining the abandoned folder. Preserve encrypted Recovery records. Remove only confirmed abandoned temporary sessions. A missing Keychain entry with existing backups blocks creation of a replacement key.

For hardware use a separately trusted native proxmark3 client built from Iceman da509461b and matching PM3 GENERIC bootrom/OS, AT91SAM7S512 Rev A or Rev B. No flashing. Verify the native executable and its linked libraries independently. Compare its SHA-256 with the trusted build record. Select the executable in Reader setup and connect one USB modem device. Reader setup records the digest and checks it again before each execution. Pinning detects changes to the file but cannot establish trust in a malicious initial build or verify its dependencies. No macOS client digest has been independently certified. A different client or firmware may be rejected. No physical Mac reader or tag has been tested. Use a single personally owned tag only. Read first. For Write Tag use one expendable, blank Gen 2 CUID only, with all genuine tags removed. Confirm the displayed target, source and warning. Keep the app open and the tag still through readback. A failed operation can permanently damage the tag. Isolate it and preserve Recovery if verification fails. No automatic rollback, reset or rewriting programmed tags in this preview. Metadata is unverified. Confirm physical material and slicer settings independently.

To uninstall, quit and remove the app. Preserve user data and Keychain records needed for recovery. See THIRD_PARTY_NOTICES.md in the source for catalog and preset provenance.

## Preview 2 development notes

The pinned catalog has 9,572 display records. Some records are unsuitable for hardware. Structural checks allow an empty optional block 41 while keeping checks on other required blocks. Repeated UIDs are flagged. Conflicting records are blocked for writing. The app cannot verify material authenticity. See [qualification plan and future devices](ROADMAP.md).
