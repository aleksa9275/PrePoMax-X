# B026 — Part names of a split CAD import changed from one import to the next on macOS (fixed)

Found 30 November 2026 by repeating `X/Features/ConnectedMeshing/Checks/run_history.py`: after Edit → Undo, or when a
saved file was regenerated (`-r`), a local mesh size on Plate_A's edge x = 100 sometimes gave 10 elements instead of
12, or the Web shared 13 nodes with each plate instead of 31 (458 elements instead of about 600).

| package | runs | failed |
|---|---|---|
| 2d175020 (F001 package of 30 November) | 4 | 4 |
| 22fc2807 (with B025) | 6 | 2 |
| ec3ca81d (.NET 11, D072) | 5 | 4 |
| local app with the fix | 6 | 0 |

**Cause (in the port, both builds):** `Controller.SplitAssembly` takes the shells NetGenMesher split a CAD file into
from `Directory.GetFiles`, and `ImportCADAssemblyFile` adds them in that order, which gives them their names
(`Shell_part-1`, …) and part ids. Windows (NTFS) lists a folder in the order of the names; macOS (APFS) in an order
of its own, which changes with the random prefix of the split files (`aBb9QWgL_shell_0001.brep`). Every import of
the same file - the first, an Undo's replay, a regeneration - could name the shells differently, so the history
(mesh `Shell_part-1`, a local size on an edge of the part with id n) then acted on another part. Connected meshing
only made it visible. The probe showed it directly: Plate_A was `Shell_part-1` in the session and `Shell_part-3` in
the regeneration.

**Fix:** `SplitAssembly` sorts the files by name (ordinal, ignoring case), as Windows lists them. With it the shells
get the same names on every import and `run_history.py` passed 6 of 6 runs (two with `--parity-app`). Other folder
listings of the original code that do not name parts (OpenFOAM results, `CaeGlobals.Tools`) are noted in
`.project/reports/deferred-correctness-improvements.md` for review.
