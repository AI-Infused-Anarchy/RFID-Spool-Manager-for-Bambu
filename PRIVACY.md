# Privacy

Beta 14 does not create a reader diagnostic log. Existing files from earlier previews remain untouched. Programming history and recovery journals are still stored locally.

Portable .bsmbackup files contain private library and recovery data, including tag keys. Keep them private. The password-based envelope uses Windows PBKDF2-HMAC-SHA256 (600,000 iterations), separate AES-256-CBC and HMAC-SHA256 keys, a random salt and IV, and authentication before decryption. Windows account protection is reapplied to imported private records. Local favorites and journal text remain readable.

Manual backup passwords are not saved by the app. Opting into daily backups stores the folder and password under Windows current-user protection in daily.dat. Turning the feature off removes that configuration and leaves backups intact. A last-backup timestamp stays on this PC. Pre-restore backups use the password entered for restore. A folder synchronized by other software may upload files independently.

No app account, telemetry or automatic updater. Reader setup, favorites, cached catalog data, saved tags and recovery records live under %LOCALAPPDATA%\BambuSpoolManager. Other editions using the same Windows account can share that directory. Saved scan payloads and recovery bundles use Windows current-user data protection. Local configuration, some identifiers and job status are readable. Anyone with access to your logged-in account may access your data. Preserve the original Windows profile for recovery.

The external Iceman process and application use temporary files that can contain keys or tag contents. Failed cleanup, client logs and client preferences can leave additional local files. Never post these files. The app does not upload local backups, keys or programming history.

Sync, public detail retrieval and preparing a write from a public profile can request repository metadata and public scan files over HTTPS from GitHub. Requests can reveal IP address, requested public paths and request headers. [GitHub privacy statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement). Clicking Buy Me a Coffee opens the external site in your browser, subject to its [privacy policy](https://www.buymeacoffee.com/privacy). No contribution is required.

To uninstall, exit and remove the extracted application folder. Removing it leaves local data intact. Only retire the user data directory after safeguarding any needed backups, settings and recovery records. Deletion can prevent future tag identification. The external reader software is managed separately.
