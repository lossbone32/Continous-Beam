# Continuous Beam Calculator — v0.5.2 **BETA**

Beam reactions, shear, moment and deflection, drawn straight into BricsCAD.

> **This is a beta.** Check the numbers before anything goes out the door. Do not use the
> results on issued drawings without a hand check or a second opinion.

## Before you start

| Requirement | Note |
| --- | --- |
| **BricsCAD V26 (64-bit)** | V25 and older will not work — V26 changed to a .NET 8 plug-in host. |
| **.NET 8 Desktop Runtime (x64)** | Free from Microsoft. Get the **Desktop** runtime, not the plain one. |
| **Administrator rights** | The install step writes one registry key so BricsCAD finds the plug-in at startup. |

## Install

1. **Before extracting**, right-click the downloaded zip → **Properties** → tick **Unblock** →
   **OK**. Windows blocks files that came from the internet, and BricsCAD will refuse to load
   an unblocked DLL either way.
2. Extract the zip anywhere — Desktop, Downloads, it doesn't matter. Keep all the extracted
   files together in the same folder.
3. Open **PowerShell as Administrator**: click Start, type `PowerShell`, right-click
   **Windows PowerShell** → **Run as administrator** → **Yes** on the prompt.
4. In that admin PowerShell window, run (adjust the path to wherever you extracted the zip):

   ```powershell
   powershell -ExecutionPolicy Bypass -File "C:\path\to\extracted\install.ps1"
   ```

   For example, if you extracted the zip to
   `C:\00 Work\04 Lisp\Continous Beam\artifacts\ContinuousBeam-v0.5.2-beta`:

   ```powershell
   powershell -ExecutionPolicy Bypass -File "C:\00 Work\04 Lisp\Continous Beam\artifacts\ContinuousBeam-v0.5.2-beta\install.ps1"
   ```

   You should see:

   ```
   Registered ContinuousBeam -> C:\ProgramData\ContinuousBeam\ContinuousBeam.BricsCAD.dll
   Restart BricsCAD, then run CBEAMABOUT.
   ```
5. Fully close BricsCAD — check Task Manager for a lingering `bricscad.exe` if you're not
   sure — then reopen it.

## Use it

1. Type `CBEAMABOUT` and press Enter. You should see the version line in the command bar —
   that confirms it is installed.
2. Type `CBEAMCALC`.
3. Select your Dummy beam, support and load blocks, then press Enter.
4. Reactions, deflection, shear and moment are drawn as their own blocks at the beam origin,
   and the numbers are printed in the command bar.

Re-running `CBEAMCALC` on the same beam replaces that beam's previous result blocks. Other
beams in the drawing are left alone.

### New in v0.4: CBPANEL

Type `CBPANEL` for a window that builds the model for you instead of drafting the blocks by
hand: pick a beam section from a built-in library (or define a custom one), add pinned/fixed
supports, add UDL/triangular/point loads, then run the analysis — all from the same panel. It
drives the same `CBEAMCALC` command underneath, so the results are identical either way.

### New in v0.5

- **CBPANEL now docks** to the drawing window edges like the native Properties palette,
  instead of floating as a separate window — drag it to the left or right edge to snap it in.
- **Triangular load orientation fix.** A triangular load flipped to read left-to-right
  increasing (Q max at the far end) now analyses correctly — previously the flipped case could
  compute the wrong span, or the wrong end, or fail with "A support or load lies outside the
  beam length."
- **Increasing/Decreasing option added to the Triangular Load section of CBPANEL** — no more
  needing to flip the block by hand afterward in the drawing.
- **A length ruler** is now drawn above the Deflection band on every result, with tick marks
  and the overall span called out, so it's easy to judge how long the beam actually is before
  reading the diagrams.
- Fixed a text-overlap glitch in the CBPANEL header.

### New in v0.5.1

- The length ruler now marks 0 m at the left end too, so the scale reads start-to-end instead
  of appearing to begin mid-air.

### New in v0.5.2

- **CBPANEL now accepts rigidity EI directly** as an alternative to separate Modulus E and
  Inertia I — useful for sections (like Truform LVL) whose datasheet publishes EI rather than
  E and I. Fill in EI and it overrides E/I for that beam; leave it blank and E/I are used as
  before.
- **New "(Truform)" LVL presets** (95 X 47, 95 X 65, 130 X 77, 150 X 77) sourced from the
  Truform section properties datasheet, sitting alongside the existing plain E&I entries of
  the same sizes.
- **A new optional Shear modulus G field** in CBPANEL. It's captured and stored with the beam
  but not yet used in the calculation — it's there ahead of a future shear-deformation
  (Timoshenko) upgrade.

## Uninstall

From an admin PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File "C:\path\to\extracted\install.ps1" -Uninstall
```

For example:

```powershell
powershell -ExecutionPolicy Bypass -File "C:\00 Work\04 Lisp\Continous Beam\artifacts\ContinuousBeam-v0.5.2-beta\install.ps1" -Uninstall
```

That removes the registry entry and the copied files from `C:\ProgramData\ContinuousBeam`.
Nothing else on your PC is touched.

## If it does not load

Try these in order:

1. Confirm you unblocked the zip **before** extracting (step 1 above). If unsure, delete the
   extracted folder, re-download, unblock, extract again.
2. Confirm the .NET 8 **Desktop** Runtime x64 is installed: open a command prompt and run
   `dotnet --list-runtimes`. You need a line starting `Microsoft.WindowsDesktop.App 8.`.
3. Confirm you are on BricsCAD **V26** (`Help → About`).
4. Confirm `install.ps1` printed `Registered ContinuousBeam -> ...` with no errors. If it says
   "must be run from an elevated ... PowerShell", you skipped **Run as administrator**.
5. **If you see a popup or command-line error mentioning "Application Control policy has
   blocked this file"** — this is Windows Smart App Control, not a bug in the plug-in. It
   blocks unsigned code on some PCs and not others. Screenshot the exact wording and send it
   back; this is a known open issue, not something to try to work around yourself.

## Reporting problems

Send back: what you typed, what the command bar said, your BricsCAD version, and the drawing
if you can share it. The command-bar text is the most useful part — copy it out with `F2`.
