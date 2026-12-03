# PrePoMax-X for macOS (Apple Silicon) — preview

This branch holds a **binary preview** of PrePoMax-X for macOS on Apple Silicon (ARM64). It contains no source
code. The source is the [`research/native-feasibility`](https://github.com/aleksa9275/PrePoMax-X/tree/research/native-feasibility)
branch of this repository at commit `e7a79f72` (full: see `bundle.json` inside the app).

PrePoMax-X ports [PrePoMax](https://github.com/PrePoMax/PrePoMax), the open-source pre- and post-processor for the
CalculiX finite element solver, to macOS, Linux and Windows. This is **not** a rewrite: the original PrePoMax code
(3.0.2, upstream `master` at `58b6a6a1`, not released by upstream yet) runs unchanged on .NET 11. That covers its models, meshing, analysis set-up, result handling, forms and 3D view.
Only the Windows-specific layer is replaced: Windows Forms becomes a cross-platform control model drawn with Avalonia,
and the 3D view runs on upstream's VTK 9.7 native port.

> **Status: preview for testing.** It is not a release of PrePoMax and not endorsed by the PrePoMax authors. It is
> signed ad hoc and not notarized by Apple. It has been used on one Mac for real projects; expect rough edges.

## Two builds: PrePoMax-mac and PrePoMax-X

The same port is published as two apps. Both can be installed side by side; each keeps its own settings.

| | **PrePoMax-mac** (parity build) | **PrePoMax-X** |
|---|---|---|
| What it is | the original PrePoMax 3.0.2 code, ported to macOS; meant to behave exactly as PrePoMax on Windows | the same app plus the features of PrePoMax-X |
| Release branch | [`release/prepomax-mac-preview`](https://github.com/aleksa9275/PrePoMax-X/tree/release/prepomax-mac-preview) | [`release/macos-arm64-preview`](https://github.com/aleksa9275/PrePoMax-X/tree/release/macos-arm64-preview) |
| App and data folder | `PrePoMax-mac.app`, `~/Library/Application Support/PrePoMax-mac` | `PrePoMax-X.app`, `~/Library/Application Support/PrePoMax-X` |
| Features beyond PrePoMax | none | **Connected meshing:** touching CAD shell parts (shared edges, T-junctions) are meshed with shared nodes, without a compound part |
| Projects | PrePoMax 3.0.2 format | the same format, no extra data: PrePoMax-mac and PrePoMax open them; they mesh the parts separately when they regenerate the history |
| Fixes of the port | yes | the same |

Fixes of the port (for example the faster selection of many parts below) are in both builds and do not change results.
Use PrePoMax-mac to compare with PrePoMax on Windows, PrePoMax-X for the features.

A Linux preview of the same app (x86-64 and ARM64, built from source with one command) is on the branch
[`release/linux-preview`](https://github.com/aleksa9275/PrePoMax-X/tree/release/linux-preview).

### Changes in preview 14 (source `e7a79f72`, 3 December)

Two fixes in the CalculiX solver that comes with the app. They are in both builds; results are the same up to rounding.

- **A second nonlinear step no longer hangs with PaStiX.** When a later step put concentrated or surface loads on
  shell (or beam) nodes, the solver stopped at the start of that step and never continued: CalculiX renumbers the
  equations in that case, and its PaStiX interface merged the old and new matrix as if they matched, on a large model PaStiX's
  preparation then did not finish. It now prepares the new matrix afresh. On a bridge model with 2.1
  million equations, step 2 now starts in seconds and the two-step job finishes in about 6 minutes.
- **SPOOLES no longer crashes on large models.** On models of about two million equations SPOOLES stopped at the first
  solve with "exit code 139" (an integer overflow in one of its internal tables). The same bridge model now solves
  with SPOOLES (about 10 minutes) and agrees with PaStiX.

Both problems come from the original solver sources, which the Windows build of PrePoMax uses too (not yet run on
Windows to confirm).

Confirmed by the maintainer in this build: the bridge model with two steps (gravity, then gravity plus a surface
traction), solved with PaStiX on 4 threads, finished in about 10 minutes with good results. Step 2 continued from
step 1's result as usual (largest displacement 10.7 mm after step 1, 25.3 mm after step 2); only PaStiX's internal
preparation of the matrix is redone once at the start of such a step.

### Changes in preview 13 (source `c661e018`, 1 December)

Mesh guidance (PrePoMax-X): what the meshing will do before it runs, and what it did after.

- **Mesh > Weld Preview** (for the selected parts): which touching parts will be welded, which will be meshed on
  their own and why (different mesh items or parameters, a thickened shell, another mesher), warnings about the mesh
  settings, and an element estimate. The parts that will not be welded are highlighted. The 2236-part pontoon: 10-20 s.
- **Mesh > Check Mesh Joints:** the nodes at the edge of a shell part that lie on another part without being
  connected to it, counted per pair of parts and highlighted. Works on any mesh.
- **Mesh summary after every meshing:** what was welded, what was meshed part by part and why, and the joint check,
  in the output window; after Create Mesh a warning box when something was not welded.
- **Create Mesh** writes the element estimate to the output and asks before meshing more than about 1 000 000
  elements. The estimate is calibrated on one model: expect up to about 40 % either way.
- **Mesh Setup Item** warns about full-quad recombination with transfinite or submapped faces.
- **Full-quad with transfinite or submapped faces now welds.** Where Gmsh refuses the welded mesh with this
  combination (the known issue of preview 12), the parts are welded again with those faces meshed free, and the
  summary says so. The pontoon with these settings: welded, about 230 000 elements, under 5 minutes (before: nothing
  welded after 14 minutes).

### Changes in preview 12 (source `258a0a86`, 1 December)

- **Section view, Exploded view, Follower view and Capture work from the tool bar.** These four buttons did nothing:
  a left click now turns them on and off, a right click opens their settings, as on Windows. (The View menu worked.)
- **Drop-down arrows and "..." buttons in dialogs are no longer under the scrollbar.** The rows of every property
  list now stop at the scrollbar.
- **Connected meshing and full-quad meshes (known issue):** with *Full-quad* recombination together with
  *Transfinite 4-sided faces* or *Submapped faces* in a Gmsh shell setup, the connected joint fails in Gmsh ("1D mesh
  cannot be divided by 2") and the parts are meshed one by one, without shared nodes. Until this is fixed, switch
  both options off: full-quad then meshes connected (100% quads).

### Changes in preview 11 (source `e534352b`, 30 November)

- **Connected meshing of large models (PrePoMax-X):**
  - each part keeps its own default element size; before, a connected group was meshed at the size of its smallest
    part, so a ship's hull was meshed as finely as its smallest bracket (millions of nodes, never finishing);
  - parts that lie wholly on other parts (a file imported twice) are reported and meshed on their own instead of
    making the whole group fall back to meshing one by one.

  The maintainer's 2909-part pontoon now meshes, connected, in about 5 minutes; preview 10 needed over 30 minutes and
  then meshed the parts unconnected.
- **Large CAD parts are no longer cut.** Every CAD part keeps its geometry compressed; reading it back stopped after
  about 240 KB on the .NET this port runs on, so a large part was meshed empty or wrong. It is now read whole.
- **Meshing thousands of parts is much faster.** Finding each part's mesh settings searched all parts again for
  every part; on a 2909-part pontoon the meshing spent minutes before any mesher ran. Results are unchanged.
- **A progress bar for long work.** Meshing part by part and importing large CAD files now show how far they are
  (percentage in the status bar) instead of only a moving bar.
- OpenFOAM results list their fields in the same order as on Windows.

### Changes in preview 10 (source `71317ab3`, 30 November)

- **Selecting thousands of parts in the model tree no longer freezes the app.** A range selection of about 2900
  parts kept the window busy for many minutes: the 3D view drew the whole scene again for every highlighted part and
  adjusted the camera for every part. It now draws once and adjusts the camera once: 2672 parts are selected in 0.6 s
  (400 parts: 16 s → 0.08 s).
- **STEP imports with the window open are about four times faster** (3.6–4.6 s per file of 400–700 parts, instead of
  14–18 s), also into a model that already has thousands of parts: the meshers' output no longer waits for the window
  line by line, and the parts are drawn with one camera adjustment.
- **Undo and regenerating a project now act on the right parts.** On macOS, the parts of a CAD file split into shells
  (`Shell_part-1`, `-2`, …) could get their names in a different order on every import, so Edit → Undo, Regenerate
  and `-r` could mesh or size another part than the one recorded. The parts are now named in the order Windows gives
  them. (This was B026, seen with connected meshing; it affected every build of the port.)

### Changes in preview 9 (source `ec3ca81d`, 30 November)

- **.NET 11** (runtime 11.0.0 inside the app) instead of .NET 10. **STEP files with many parts import about four
  times faster:** 672 parts in 4.0 s instead of 15–16 s. .NET 10 started each mesher process slowly on macOS; .NET 11
  does not. Nothing else changes: same code, same solver and meshers (byte-identical), same project format.
- **Known issue:** after Edit → Undo of a local mesh size, adding the same size again sometimes did not reach a
  connected Gmsh mesh (B026). (Fixed in preview 10: the cause was the order of the part names.)

### Changes in preview 8 (source `22fc2807`, 30 November)

- **Selecting many parts no longer freezes the app.** A box selection over hundreds of parts (for example in a mesh
  setup dialog) kept the window busy for minutes. Two causes, both fixed without changing what is selected:
  - the 3D view re-measured every part for each highlighted part to adjust the camera; highlights now adjust it once;
  - each pick of a selection searched all parts again for every part already selected; parts are now found from an
    index while a pick is added.

  Measured on a 1428-part pontoon model (three STEP files): one box over 250 parts 1.94 s → 0.29 s; 1200 parts picked
  in 120 boxes 34.7 s → 10.2 s in total, the last box 0.59 s → 0.15 s.
- **Connected meshing (new, PrePoMax-X only):** separate CAD shell parts that touch along an edge, or where an edge of
  one lies on a face of another (T-junction), are meshed together with shared nodes, with no compound part. Works with
  Netgen and Gmsh (the default for shells); local mesh sizes on edges are carried over. Parts meshed together need the
  same mesher and equal (or default) meshing parameters. Projects stay readable by PrePoMax; PrePoMax itself meshes
  the parts separately when it regenerates the history. Set the environment variable `PREPOMAXX_CONNECTED_MESHING=0`
  to switch it off.
- **Known issue:** after Edit → Undo of a local mesh size, adding the same size again sometimes does not reach a
  connected Gmsh mesh (B026 in the source repository). Check the element count on such edges.
- **Known issue:** importing STEP files with many parts is slower than it should be (about 15 s for 672 parts): .NET 10
  starts the mesher once per part slowly on macOS. (Fixed in preview 9.)
- The automation server (`--rpc On`) now works on macOS (B024).

### Changes in preview 7 (source `f759bf90`, 26 November)

- **Upstream's work after 3.0.2** (upstream `master` `58b6a6a1`, 16 commits):
  - **Element quality:** the standard quality metrics, the mesh coloured by element quality, and an editable colour bar
    title.
  - **Pressure loads:** pressure, hydrostatic pressure and imported pressure are now one Pressure load type.
  - **Structured meshing:** sweeps, mirrored parts and round holes are meshed better.
  - **Change Element Order:** midside nodes are projected or straightened for parts that are already parabolic.
  - **View text** is drawn with a chosen system font: Segoe UI where it is installed, otherwise Arial, which comes with
    macOS.
- **The in-place text editor** (annotations, legend limits, colour bar title) opens at the text's position but is not
  yet laid exactly over the view text as on Windows (B023 in the source repository). Editing works.

### Changes in preview 6 (source `5e612cb5`, 23 November)

- **SPOOLES is multithreaded on Apple Silicon**, as in the Windows build, using the number of processors set in
  Settings → CalculiX. Its multithreaded mode had a thread-safety bug that Intel CPUs hide: some threads handed
  their work to others without locking, so on Apple Silicon a thread could read a result before it was complete.
  Preview 5 therefore ran SPOOLES on one core. A small patch to SPOOLES fixes that bug; SPOOLES's arithmetic is
  unchanged. The patch is
  [`ThirdParty/Build/patches/spooles-2.2-mt-memory-order.patch`](https://github.com/aleksa9275/PrePoMax-X/blob/research/native-feasibility/ThirdParty/Build/patches/spooles-2.2-mt-memory-order.patch),
  and the build recipe that applies it is `ThirdParty/Build/calculix-cpu.py`; the bug and its evidence are
  `.project/bugs/B022-spooles-mt-arm64.md`.

### Changes in preview 5 (source `8aa5e082`, 23 November)

- **PaStiX works.** CalculiX is now built as CalculiX's own 8-byte-integer recipe with PaStiX (step → Solver type),
  multithreaded with the number of processors set in Settings → CalculiX. As in CalculiX on Windows, PaStiX's
  default mixed precision can give wrong results on thin shells (checked: the original Windows solver gives the same
  wrong result). Set the environment variable `PASTIX_MIXED_PRECISION` to `0` in Settings → CalculiX for those; its
  Active check box can now be switched on and off.
- **User materials from shared libraries** (CalculiX external behaviours, for example MFront), as in the Windows build.
- **Dark appearance**: the half-circle button at the right end of the top tool bar switches between light and dark
  while the app runs. The 3D view gets a warm light grey background in dark mode; your Graphics settings are kept.
- **SPOOLES runs on one core on Apple Silicon.** Its multithreaded mode, which the Windows build uses, gave wrong
  eigenvalues in some runs on Apple Silicon (a thread-safety problem in SPOOLES that Intel CPUs hide). For
  multithreaded solving use PaStiX. (Preview 4's notes called SPOOLES multithreaded; it was not.)

### Changes in preview 4 (source `c3a0cb88`, 23 November)

- **PrePoMax 3.0.2** (upstream `master` `6703b1cb`): the new project storage, HiGHS for element counts, structured
  quad meshing of submapped, lens, tube, ring and cap faces, Change Element Order, body force and edge loads, Show
  Nodes in the view, and upstream's fixes.
- **Projects from older versions** are read by upstream's new reader. Every type a file names is checked against a
  reviewed list. Checked with PrePoMax 3.0.1's example models and a 2.5.1 project. Projects saved by this preview
  are in the 3.0.2 format, which older PrePoMax versions cannot open.
- Netgen from the published NetgenMesher source `01e30ce0`. Upstream's own 3.0.2 Netgen carries one more change
  (pyramids at right-angle inside corners) that is not published yet.

### Changes in preview 3 (source `6c776763`, 22 November)

- **Right click on a part** opens the part's menu again. On Retina displays the click was picked at half its
  coordinates, so the view's menu opened instead, or a different part was picked.
- **.NET runtime 10.0.14**, the project's pinned version. Preview 2 had shipped 10.0.15 by mistake.
- The app is checked with four of upstream's Python tests, and with upstream's full suite (see below).

### Changes in preview 2 (source `e076f692`)

The first upload had no icons, no material library, no Python help and no example models. The app read those from
the source tree, which a download does not have. They are now in the bundle, and the checks run with the source
tree blocked. The app also has its own icon now. To update, replace the app; your settings are kept.

## What you get

`PrePoMax-X.app` (670 MB unpacked), with everything it needs inside. No .NET, Python or Homebrew installation is
required.

| Component | In the bundle |
|---|---|
| PrePoMax 3.0.2 (original code), Avalonia front end | yes |
| 3D view (VTK 9.7 through upstream's vtkNative) | yes |
| CalculiX 2.22 (8-byte integers) with **PaStiX** (multithreaded), **SPOOLES** (multithreaded), ARPACK, OpenBLAS; user material libraries | yes |
| Meshers: Netgen (NetGenMesher, OCCT 8.0.1), Gmsh 4.13 (patched), Mmg, QuadWild; HiGHS 1.16 for element counts | yes |
| CAD import (STEP, IGES, BREP) | yes |
| CPython 3.12 for PrePoMax's own Python features | yes (without PyQt) |
| Python API help and agent skill (Help → Python) | yes, generated from this source |
| Original icons, material library (`materials.lib`) and example models (`Models/`) of the PrePoMax 3.0.1 release | yes |
| Tools → Bidirectional Mesh Converter (a Windows-only third-party tool of the 3.0.1 release, no public source) | no |
| Intel MKL **PARDISO** solver | **no** (no macOS ARM64 build) |

### What has been checked

> **Preview 11** (on .NET 11) was checked with the repository's check areas (domain, controller, app, core, analysis,
> execution, results), the connected-meshing checks and the selection and import benchmark, and the window, script and older-project checks
> below were repeated on it, all on the bundle unpacked in the sandbox described below. The solver and meshers are
> byte-identical to preview 8, so the solver comparison below was not repeated.

All checks below were run on macOS ARM64 with this exact bundle, unpacked from the zip, on a fresh data folder. The
app ran in a macOS sandbox that blocked the source repository, Homebrew and any installed .NET. Any file the bundle
lacked would have made a check fail.

- **Main window, 16/16 checks:** the original menus, tool strips and model tree with their icons; a model is
  imported and drawn in the 3D view, which can be turned with the mouse; a form opens from the menu with its property
  grid; Esc works; a right click opens the view's menu on empty space and the part's menu on a part, where clicked; a
  modal dialog opens and closes.
- **Forms, 126/126 checks:**
  - all 144 menu icons and the application icon load;
  - the material library opens with the 21 materials of `materials.lib`;
  - every menu matches the original in each view;
  - every create form opens through the original menu entry at the original size, with every control in place, and
    Cancel changes nothing;
  - a step, an amplitude (through the data grid) and the command history editor were created or used;
  - the CalculiX environment variables' Active check box switches on and off.
- **Geometry, 4/4 checks:** CAD import and Netgen meshing.
- **Results, 9/9 checks:**
  - an analysis is created and solved by CalculiX, with the original Monitor window;
  - the results open with their contours, legend and toolbar.
- **Elements, 5/5 checks:** a CalculiX deck with quadratic tetrahedra is imported and drawn.
- **Solvers** (the bundled CalculiX, run with Homebrew blocked): a solid cantilever (static, nonlinear geometry,
  eigenfrequencies) and a thin clamped plate, each solved with SPOOLES, PaStiX and PaStiX with
  `PASTIX_MIXED_PRECISION=0`, on 4 and on 8 threads. SPOOLES and PaStiX each used all the threads allowed and agreed
  (displacements within 3e-10, frequencies equal), except the thin plate with PaStiX's mixed precision, which is
  wrong exactly as with the original Windows solver; with `PASTIX_MIXED_PRECISION=0` it agrees. Multithreaded
  SPOOLES gave the serial SPOOLES's frequencies in 20 of 20 repeated runs on 4 and 8 threads (before the fix: wrong in
  10 of 10 runs on 8 threads).
- **Python API, 4 of upstream's test scripts** (`--script`, no GUI): `Test_Analysis` (builds, solves and reads a
  model through the API), `Test_Model_Materials_Sections`, `Test_Model_Meshing` and
  `Test_Model_Meshing_QuadWild_Transfinite` all passed.
- **Projects from older versions:** PrePoMax 3.0.1's example models (`Profile`, `Bearing_bracket`) open with their
  parts, materials, steps and units (a 2.5.1 project was checked the same way on preview 7, not on this preview).
- **Upstream's full 3.0.2 test suite** (`Run_Tests.py`, 108 runs; on preview 4's bundle just before the reader fixes,
  which no suite script touches; not rerun since): **77 pass** (preview 3: 61 of 81). The others need Windows (environment variables,
  PowerShell, named pipes) or the automation server, which does not run on macOS or Linux yet, or read PrePoMax's
  source code. About 20, mostly new 3.0.2 meshing tests, give meshes or loads that differ from upstream's Windows
  baselines; they are being investigated (B016 in the source repository).
- **Real projects:** a model saved by PrePoMax 2.5.1 opened, and a STEP assembly imported. Linear and nonlinear
  analyses ran with SPOOLES, and the results were reviewed (preview 4). Live window resizing was checked by hand.
- **Layout against the original PrePoMax 3.0.1:** the size and position of every control in every form was compared
  with the original. That original ran under CrossOver/Wine, so this is evidence only, not the Windows reference. All
  108 remaining differences come from Wine's own Windows Forms and fonts.

### Known limitations

- **PARDISO is not available.** New analyses default to SPOOLES. Steps saved by Windows PrePoMax with PARDISO stop
  with `the PARDISO library is not linked`: open the step and choose a different solver, such as PaStiX or Spooles.
- **PaStiX on thin shells:** set `PASTIX_MIXED_PRECISION` to `0` (see above), as on Windows.
- **Windows file paths:** models from Windows keep their Windows result-file paths until they are solved again.
- **Not notarized:** macOS blocks the app until you clear the download flag (see Install).
- **3.0.2 meshing and loads:** some of upstream's new 3.0.2 tests give different meshes or loads than on Windows (see
  above). Check new structured meshes, body forces and edge loads before relying on them.
- **Build paths:** some binaries (VTK, OCCT, QuadWild, CalculiX) contain the source paths of the build machine. They
  have no effect on how the app works.
- **Other platforms:** this is macOS ARM64. Linux has its own preview branch; Windows follows with CI.

## Install

1. Download all three parts and `SHA256SUMS` from this branch. The zip is split because GitHub limits files to
   100 MB.
2. In Terminal, in the download folder, rebuild the zip:

   ```bash
   cat PrePoMax-X-macos-arm64.zip.part-* > PrePoMax-X-macos-arm64.zip
   ```

3. Check it. The first line must print `OK`:

   ```bash
   shasum -a 256 -c SHA256SUMS
   ```

4. Unpack the zip, and move `PrePoMax-X.app` to `/Applications` or anywhere you like.
5. Clear the download flag, which macOS sets on files from the internet. Without this step the unsigned app is
   blocked:

   ```bash
   xattr -dr com.apple.quarantine /Applications/PrePoMax-X.app
   ```

6. Open `PrePoMax-X.app`. The first start takes a few seconds while it sets itself up.

## Where it keeps your data

PrePoMax keeps its settings next to its program files, as on Windows. So on first start, the app copies its
program folder to `~/Library/Application Support/PrePoMax-X` and runs from there.

| Folder or file | Contents |
|---|---|
| `app/` | the program copy, with `settings.bin` |
| `work/` | the default solver work directory (change it in Settings → Solver) |
| `profiles/` | the runtime profiles |

Updating the app keeps your settings. To uninstall, delete `PrePoMax-X.app` and that folder. An installed Windows
PrePoMax, under CrossOver for example, is never touched.

## Licenses and source

PrePoMax is © 2016–2026 Matej Borovinšek, licensed under GPL-3.0 (see [LICENSE](LICENSE)). The bundled components and
their licenses are listed in [NOTICE.md](NOTICE.md); their license texts are inside the app under
`Contents/Resources/Licenses`. The corresponding source is this repository at the commit above, together with
upstream PrePoMax.

Feedback and problems: open an issue in this repository. Include the macOS version, what you did, and the text
from `~/Library/Application Support/PrePoMax-X/app/trace.info` if there is one.
