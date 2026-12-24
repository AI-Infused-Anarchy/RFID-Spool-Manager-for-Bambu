# Setup guide: RFID Spool Manager for Bambu with a self-built Iceman client

This fork accepts a self-compiled Iceman Proxmark3 client and an
AT91SAM7S512 Rev A chip. Upstream pins one exact client binary by SHA-256 and
requires a Rev B chip, so a client you build yourself is rejected. See
"What this fork changes" below.

The full process is: build the Proxmark3 firmware and client, flash the
device, package the client so it runs on its own, build this app, and point it
at the client.

Tested with a Proxmark3 Easy (PM3 GENERIC, AT91SAM7S512 Rev A), Iceman
v4.23346, ProxSpace on Windows 11.

## 0. Prerequisites

- Windows 10 or 11.
- A Proxmark3 Easy or generic PM3 (AT91SAM7S512, Rev A or Rev B).
- .NET Framework 4.8 (included with current Windows), needed to build this app.
- A USB data cable, not charge-only.

## 1. Install ProxSpace

ProxSpace provides the MSYS2/mingw toolchain used to compile the Proxmark3.

1. Download ProxSpace from https://github.com/Gator96100/ProxSpace
2. Extract it to a path with no spaces, for example `C:\ProxSpace`. A path such
   as `C:\My Projects\...` will not work.
3. Run `runme64.bat`. It opens a shell with a `pm3 ...$` prompt. Sections 2 to
   7 run in this shell.

## 2. Get the Proxmark3 (Iceman) source

In the ProxSpace shell:

```bash
cd ~
git clone https://github.com/RfidResearchGroup/proxmark3.git
cd proxmark3
```

This repo is both the device firmware and the PC client. Iceman is the name of
this fork of the Proxmark3 project.

## 3. Configure for a generic Proxmark3 Easy

The default build targets the RDV4. For a Proxmark3 Easy or clone:

```bash
echo "PLATFORM=PM3GENERIC" > Makefile.platform
```

## 4. Compile the firmware and client

```bash
make clean && make -j
```

This produces `bootrom/obj/bootrom.elf`, `armsrc/obj/fullimage.elf`, and
`client/proxmark3.exe`.

## 5. Flash the device

If the device still has old firmware, the client refuses to talk to it (for
example `unknown command: 0x...`), which is why you flash.

1. Enter bootloader mode: unplug the Proxmark3, hold its button, plug it back
   in, and keep holding. Two lit LEDs means bootloader mode. If the LEDs go out
   when you release, the bootloader is very old, so hold the button through the
   entire flash.
2. Find the COM port in Device Manager. It can change in bootloader mode.
3. Flash both images, replacing `COMx`:

   ```bash
   ./client/proxmark3.exe COMx --flash --unlock-bootloader \
     --image bootrom/obj/bootrom.elf --image armsrc/obj/fullimage.elf
   ```

   Warnings such as "Your bootloader is outdated, but this operation will
   update it" and "Available memory... UNKNOWN" are expected on a first flash
   from old firmware. Do not unplug or release the button until it finishes.

## 6. Verify the device

```bash
./client/proxmark3.exe -p COMx
```

At the `pm3 -->` prompt:

- `hw version`: client, Bootrom, and OS should show the same version (for
  example `v4.23346`), Memory should read `512 KB`, and Target should read
  `PM3 GENERIC`. A `-suspect` suffix means the build came from a zip rather
  than a clean git checkout and is harmless.
- `hw tune`: with no card on the antennas, both LF and HF should report `ok`.

## 7. Package the client so it runs on its own (make-libs.sh)

The app launches `proxmark3.exe` outside the ProxSpace shell, so the client
needs its runtime DLLs beside it in a `libs` folder. A ProxSpace build does not
create one.

From the proxmark3 repo root, in the ProxSpace shell:

```bash
bash /path/to/RFID-Spool-Manager-for-Bambu/make-libs.sh
```

`make-libs.sh`, included in this repo:

- walks the client's dependencies with `ldd` and copies every mingw or ucrt
  DLL into `client/libs`.
- copies the Qt platform plugin `qwindows.dll` into `client/libs/platforms/`
  and `client/libs/`. Qt loads this plugin at runtime, so `ldd` does not list
  it. Without it the client fails to start with the message "no Qt platform
  plugin could be initialized".

Afterwards `client/` contains `proxmark3.exe`, `libs/` with the DLLs, and
`libs/platforms/qwindows.dll`. Your toolchain may be `ucrt64` or `mingw64`;
the script detects which from where `Qt6Core.dll` resolves.

## 8. Build this app

In PowerShell, not the ProxSpace shell, from this repo:

```powershell
cd path\to\RFID-Spool-Manager-for-Bambu
./build.ps1 -Portable
```

Output: `out\release\RFIDSpoolManagerForBambu.exe`.

If you get `csc.exe not found`, .NET Framework 4.8 is not where the script
expects it (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`). Install the
.NET Framework 4.8 Developer Pack.

## 9. Connect

1. Run `out\release\RFIDSpoolManagerForBambu.exe`.
2. Open Reader setup, browse to your `client\` folder, and select
   `proxmark3.exe`.
3. Click Check reader.

A working result shows `COMx verified`, `Client and firmware match`, and
`USB port released`.

## What this fork changes

Only the compatibility checks were relaxed. The tag read and write logic is
unchanged.

- `Setup.cs`: removed the pinned 7,323,963-byte and SHA-256 check that only
  matched the author's prebuilt binary. A basic MZ (PE) check remains, so a
  non-executable is still rejected.
- `Reader.cs`: target version set to `v4.23346`; `Validate()` accepts
  AT91SAM7S512 Rev A or Rev B and allows the `-suspect` suffix.
- `make-libs.sh`: new helper, described in section 7.

## Keeping it working

Client and firmware must report the same version. If you reflash a different
firmware version later, update the `Version` constant in `Reader.cs` to match
and rebuild.

## Safety

- Write Tag and Reset Tag are for your own expendable Gen 2 CUID tags only.
  Remove genuine spools first.
- A bad block 0 write can permanently brick a Gen 2 tag. Practise on the blank
  cards from your kit first.
- There is no automatic rollback. Keep the recovery files the app produces.
