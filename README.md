# Continuous Beam Calculator for BricsCAD

This is a BricsCAD V26, C# / .NET 8 plug-in project. Its future output is `ContinuousBeam.BricsCAD.dll`; it is loaded in BricsCAD with `NETLOAD`.

`BM4.lsp` remains a useful reference for reading the existing beam, support, and load blocks. The new C# plug-in will read those same drafting blocks but will calculate and draw the results itself.

## Project files

| Path | Responsibility |
| --- | --- |
| `ContinuousBeam.Core` | CAD-independent beam model, solver, validation, and result data. |
| `ContinuousBeam.BricsCAD` | Commands and BricsCAD drawing/block-reading code. |
| `ContinuousBeam.Verification` | No-CAD engineering checks for the solver. |
| `BM4.lsp` | Existing Beam 4 export; retained for comparison during validation. |
| `Directory.Build.props` | Local BricsCAD V26 installation path used for the API references. |

Keeping the solver separate means we can test the engineering mathematics without needing BricsCAD open, and later add an AutoCAD wrapper without changing calculations.

## One-time development setup

1. Install **Visual Studio 2022 Community** with the **.NET desktop development** workload, or use the installed .NET 8 SDK from the command line.
2. Ensure the **.NET 8 Desktop Runtime (x64)** is installed for BricsCAD to load the completed plug-in.
3. Open both `.csproj` files in Visual Studio or add them to a new blank solution.
4. Build the `ContinuousBeam.BricsCAD` project with the `Debug | Any CPU` configuration.
5. In BricsCAD run `NETLOAD`, select `ContinuousBeam.BricsCAD.dll`, then run `CBEAMABOUT`.

The BricsCAD API references point to the locally installed `BrxMgd.dll` and `TD_Mgd.dll`. They must not be copied beside the plug-in DLL.

BricsCAD V26 moved from .NET Framework to a .NET 8 plugin host. This project deliberately targets `net8.0-windows`; it is not compatible with BricsCAD V25 or older.

## Analysis-unit convention

Internally: length = **mm**, force = **kN**, distributed load = **kN/mm**, `EI` = **kN.mm²**, moment = **kN.mm**. Results will be converted to **kN.m** when labelled in the drawing. This avoids silent 1,000× conversion errors.

## Delivery order

1. Core solver + verified hand-calculation cases.
2. Read your existing blocks and validate the model.
3. Draw reactions, SFD and BMD.
4. Draw deflection and labels.
5. Package it as a BricsCAD `.bundle` for one-click installation.

Run `dotnet run --project ContinuousBeam.Verification` to verify the core reactions against simple hand-calculation cases.
