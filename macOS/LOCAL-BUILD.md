# Local developer build with Iceman

Use the full codex/macos branch. The standard universal app and its Source.zip use an external client. This alternative builds a self-contained app for the native architecture of the Mac doing the build.

Use a native Terminal with current Xcode command line tools on macOS 15. Review build-local.sh first. The script downloads pinned upstream Iceman and LZ4 source with Git and runs their build tools under your user account. No Homebrew installation, administrator access, reader or firmware operation is needed. From the repository root run

    bash macOS/build-local.sh

Open the app in the output folder printed at the end. Look for “Iceman included”. Keep macOS security protections enabled. This is a locally built, ad hoc signed preview. It has no Apple Developer ID or notarization. Share the source link with other developers. Binary redistribution and third-party source packaging are still under review.

Each build pins the SHA-256 of its signed helper inside the app executable. Intel builds disable two unrelated AVX backends using the upstream fallback and require the resulting modified version string. Firmware checks stay the same. The build uses the PM3 GENERIC client target and does not flash firmware.

For a first hardware check, attach only the matching Proxmark3 Easy and use Connect with no tag present. Stop on a mismatch. Real USB operation is unverified. Read the safety notes in README.md before using any tags. An AMS may damage Block 0 on susceptible tags. Only expendable blank Gen 2 tags are eligible for writing. The app cannot repair Block 0.
