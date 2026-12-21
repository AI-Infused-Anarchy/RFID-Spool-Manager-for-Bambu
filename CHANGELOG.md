# Windows Beta 14 (0.1.0-beta.14)

Read Tag now checks for a programmed spool or a blank chip in one step. Removed the separate read-mode prompt, diagnostic log file and log viewer. Reader setup, actionable errors, bounded read-only inspection retries, encrypted transfers and local recovery records remain available. Writes are never automatically retried.

This unsigned Windows x64 beta is for testing. Keep Windows protections enabled. Test on expendable tags only and keep your recovery files.

# Preview 10 (0.1.0-beta.13)

Based on Preview 9 Transfer. Adds decoded client failures, inspection stage reporting, local diagnostic events and bounded read-only inspection retries. Removes the older sector write retry. Tested with synthetic fixtures only.

# Preview 9 Transfer (0.1.0-beta.12-transfer.1)

Reset shows a prominent warning and separate local and imported history comparisons when the reader reports <n/a>. Unlike standard Preview 9, both reset and rewrite require a matching complete chain in this case. An operator must physically identify the expendable CUID and confirm the target. Existing version 1 restores are recognized. The Windows x64 build passed synthetic tests only.

# 0.1.0-beta.8

RFID Spool Manager for Bambu retains the existing local data folder for compatibility with earlier builds. Initial public source candidate from AI Infused Anarchy. Includes grouped catalog browsing, favorites, scan review, local backup management, confirmed writes and reset, programming history, blank checks and optional support link. Reader setup now requires explicit client selection on first use. Includes corresponding source and GPLv3 license.

Unsigned Windows x64 build. [Code signing policy](CODE_SIGNING.md). Read QUICKSTART.txt before use. No client or public scan library is bundled.
