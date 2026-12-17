# RFID Spool Manager for Bambu • Mac preview 1

Independent GPLv3 project by AI Infused Anarchy. macOS 13+ on Apple Silicon or Intel. Experimental hardware support. No affiliation with Bambu Lab.

Extract the ZIP and move the app to Applications. This development package is ad hoc signed only. No Apple Developer ID or notarization. Gatekeeper can block it. Keep protections enabled. Build locally from the included source with Xcode tools and bash macOS/build.sh from a Git checkout.

Sync GitHub explicitly to download the 53 MB pinned public catalog. The app verifies its hash and caches the archive for offline browsing. Catalog changes require a new reviewed pin. Buy Me a Coffee opens a third-party page in your browser. No telemetry. No local scans or keys are transmitted by this app. No client, catalog dump, drivers or firmware are bundled.

Inspect original 1024-byte hf-mf-UID-dump.bin files via Import. Never select a key file. Read Tag and Import offer review before saving. Originals stay unchanged. Windows encrypted records cannot be imported. The library and recovery copies are encrypted using a local Keychain secret. Keep the original files and Keychain safe. Losing this secret may make recovery impossible. Data is in ~/Library/Application Support/AIInfusedAnarchy/SpoolManager. Favorites and client location use preferences. Client commands use a temporary directory that can contain sensitive files. Never share diagnostic logs or temporary files.

For hardware use a separately trusted native proxmark3 client built from Iceman da509461b and matching PM3 GENERIC bootrom/OS, AT91SAM7S512 Rev B. No flashing. Select the executable in Reader setup and connect one USB modem device. A different client or firmware may be rejected. No physical Mac reader or tag has been tested. Use a single personally owned tag only. Read first. For Write Tag use one expendable, blank Gen 2 CUID only, with all genuine tags removed. Confirm the displayed target, source and warning. Keep the app open and the tag still through readback. A failed operation can permanently damage the tag. Isolate it and preserve Recovery if verification fails. No automatic rollback, reset or rewriting programmed tags in this preview. Metadata is unverified. Confirm physical material and slicer settings independently.

To uninstall, quit and remove the app. Preserve user data and Keychain records needed for recovery. See THIRD_PARTY_NOTICES.md in the source for catalog and preset provenance.
