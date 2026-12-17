# Mac hardware roadmap

## Current qualification target

One Proxmark3 Easy (AT91SAM7S512 Rev A or Rev B, PM3 GENERIC) with matching Iceman da509461b and personally owned Bambu spool tags. Experimental writes are restricted to positively identified, verified blank Gen 2 CUIDs. Windows recovery records are not portable. No firmware changes.

## Before expanding support

1. Verify the native client build, dependencies and reported version on each Mac. Check USB discovery and a read-only connect first. Use no real scan data in issues or CI.
2. Validate reading an owned spool and blank detection on a physical Mac. Check local save and reopen after relaunch, duplicate protection, and a locked or unavailable Keychain. Verify that an ineligible target is refused without mutation.
3. Require separate approval before any physical test write. Use only an expendable blank chip. Check recovery backup, readback, printer recognition and post-use inspection. Record only hardware model, versions and redacted pass/fail results.
4. Design a Mac-specific verified write history and recovery process before supporting reuse or reset. Do not infer physical chip identity from UID.

## Later milestones

Track other Proxmark models and Gen 4 tags separately. Each combination needs documented compatibility, its own read-only identification evidence, simulation coverage, safe recovery design and physical qualification. Keep unrecognized combinations disabled. No generic RFID command interface.
