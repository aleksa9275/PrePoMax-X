# PrePoMax-mac for macOS (Apple Silicon) — parity preview

This branch holds a **binary preview** of PrePoMax-mac, the parity build of PrePoMax-X, for macOS on Apple Silicon (ARM64). It contains no source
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

A Linux preview of the parity build (PrePoMax-linux; x86-64 and ARM64, built from source with one command) is on the branch
[`release/linux-preview`](https://github.com/aleksa9275/PrePoMax-X/tree/release/linux-preview).

### Preview 6 of PrePoMax-mac (source `e7a79f72`, 3 December)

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

### Preview 5 of PrePoMax-mac (source `258a0a86`, 1 December)

- **Section view, Exploded view, Follower view and Capture work from the tool bar.** These four buttons did nothing:
  a left click now turns them on and off, a right click opens their settings, as on Windows. (The View menu worked.)
- **Drop-down arrows and "..." buttons in dialogs are no longer under the scrollbar.** The rows of every property
  list now stop at the scrollbar.

### Preview 4 of PrePoMax-mac (source `e534352b`, 30 November)

- **Large CAD parts are no longer cut.** Every CAD part keeps its geometry compressed; reading it back stopped after
  about 240 KB on the .NET this port runs on, so a large part was meshed empty or wrong. It is now read whole.
- **Meshing thousands of parts is much faster.** Finding each part's mesh settings searched all parts again for
  every part; on a 2909-part pontoon the meshing spent minutes before any mesher ran. Results are unchanged.
- **A progress bar for long work.** Meshing part by part and importing large CAD files now show how far they are
  (percentage in the status bar) instead of only a moving bar.
- OpenFOAM results list their fields in the same order as on Windows.

### Preview 3 of PrePoMax-mac (source `71317ab3`, 30 November)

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

### Preview 2 of PrePoMax-mac (source `ec3ca81d`, 30 November)

- **.NET 11** (runtime 11.0.0 inside the app) instead of .NET 10. **STEP files with many parts import about four
  times faster:** 672 parts in 4.1 s instead of about 14 s. .NET 10 started each mesher process slowly on macOS; .NET 11
  does not. Nothing else changes: same code, same solver and meshers (byte-identical), same project format.

### Preview 1 of PrePoMax-mac (source `991b67bc`, 30 November)

- The first parity build: the code of PrePoMax-X preview 8 without the PrePoMax-X features, as its own app. Earlier
  PrePoMax-X previews (1–7) had no features yet; their notes are on
  [`release/macos-arm64-preview`](https://github.com/aleksa9275/PrePoMax-X/tree/release/macos-arm64-preview).
- **Selecting many parts no longer freezes the app** (a box over 250 parts of a 1428-part model: 1.94 s → 0.29 s).
  The 3D view adjusts the camera once for all highlights, and the parts of a selection are found from an index.
- The automation server (`--rpc On`) works on macOS.
- **Known issue:** importing STEP files with many parts is slower than it should be (about 14 s for 672 parts): .NET 10
  starts the mesher once per part slowly on macOS. (Fixed in preview 2.)

## What you get

`PrePoMax-mac.app` (670 MB unpacked), with everything it needs inside. No .NET, Python or Homebrew installation is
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

> **Preview 4** (on .NET 11) was checked with the repository's check areas (domain, controller, app, core, analysis,
> execution, results), the selection and import benchmark, opening and regenerating a project saved by PrePoMax-X (connected mesh
> kept on opening; parts meshed separately on regenerating, as PrePoMax does), and the window, script and older-project checks
> below were repeated on it, all on the bundle unpacked in the sandbox described below. The solver and meshers are
> byte-identical to preview 1, so the solver comparison below was not repeated.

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
   cat PrePoMax-mac-macos-arm64.zip.part-* > PrePoMax-mac-macos-arm64.zip
   ```

3. Check it. The first line must print `OK`:

   ```bash
   shasum -a 256 -c SHA256SUMS
   ```

4. Unpack the zip, and move `PrePoMax-mac.app` to `/Applications` or anywhere you like.
5. Clear the download flag, which macOS sets on files from the internet. Without this step the unsigned app is
   blocked:

   ```bash
   xattr -dr com.apple.quarantine /Applications/PrePoMax-mac.app
   ```

6. Open `PrePoMax-mac.app`. The first start takes a few seconds while it sets itself up.

## Where it keeps your data

PrePoMax keeps its settings next to its program files, as on Windows. So on first start, the app copies its
program folder to `~/Library/Application Support/PrePoMax-mac` and runs from there.

| Folder or file | Contents |
|---|---|
| `app/` | the program copy, with `settings.bin` |
| `work/` | the default solver work directory (change it in Settings → Solver) |
| `profiles/` | the runtime profiles |

Updating the app keeps your settings. To uninstall, delete `PrePoMax-mac.app` and that folder. An installed Windows
PrePoMax, under CrossOver for example, is never touched.

## Licenses and source

PrePoMax is © 2016–2026 Matej Borovinšek, licensed under GPL-3.0 (see [LICENSE](LICENSE)). The bundled components and
their licenses are listed in [NOTICE.md](NOTICE.md); their license texts are inside the app under
`Contents/Resources/Licenses`. The corresponding source is this repository at the commit above, together with
upstream PrePoMax.

Feedback and problems: open an issue in this repository. Include the macOS version, what you did, and the text
from `~/Library/Application Support/PrePoMax-mac/app/trace.info` if there is one.
