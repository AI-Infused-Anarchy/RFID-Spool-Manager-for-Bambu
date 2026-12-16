# Security

Keep Windows protection settings enabled. Check the source of the external reader software and all DLLs before use. The client hash check does not authenticate its runtime libraries. Do not run scripts from a catalog, mix tags on the reader or change the target after confirmation. Keep backups separate from build and support files.

If a write is interrupted, isolate the target, retain the encrypted recovery folder and stop. Do not assume the chip is blank or repeatedly retry. Review a failure using synthetic data whenever possible.

For sensitive findings use GitHub private vulnerability reporting when enabled. If unavailable, ask the maintainer for a private channel without posting technical details. Never send key material, actual dumps, recovery files, local paths or unredacted logs.
