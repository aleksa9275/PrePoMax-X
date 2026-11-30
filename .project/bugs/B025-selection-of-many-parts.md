# B025 — Selecting many parts froze the application; STEP imports slow in the package (both fixed)

Found 30 November 2026 on the pontoon model (`uzduznice_bok-5mm.stp` and the other STEP files of the project, 184 to
692 shell parts each). A box selection over many parts in a mesh setup dialog kept the window busy for minutes.
Sampled in the running package (perf map of the runtime's diagnostics port, `sample`):

1. **The viewport adjusted the camera for every highlight.** `vtkNative` `View::AddActor` ends with
   `AdjustCameraAfterAdd`, which measures the bounds of every actor twice (camera distance and clipping range). The
   controller highlights every selected part again after each pick, so a pick cost (selected parts) × (all actors).
   The original C# `vtkControl` did not adjust the camera when it added a highlight. The upstream code has the same
   cost on Windows (vtkNative is upstream's).
2. **A selection resolves every pick again for each part it adds.** `AddSelectionNode` splits a box into one pick per
   part, and each pick under a limit (here *first mesher type*) resolves the whole selection again
   (`GetSelectionIds`), and each pick found its parts by searching all parts (`FeMesh.GetPartNamesFromPartIds`,
   `GetPartFromId`). A box over k parts in a selection of n picks on a model of P parts cost about k·n·P look-ups.

Fix (both builds; behaviour unchanged):
- `Controller.HighlightSelection`, `HighlightGeometryParts`, `HighlightModelParts` and `HighlightResultParts` suspend
  the camera adjustment while they add highlights (the existing `SuspendCameraAdjustment`, nested), so the camera is
  adjusted once, as vtkNative does after symbols. `HighlightModelParts`/`HighlightResultParts` look the names up in a
  set instead of an array.
- `FeMesh.BeginPartIdLookup`/`EndPartIdLookup`: within `AddSelectionNode`, `GetSelectionIds` and `HighlightSelection`
  the parts of a mesh are indexed by id once; `GetPartFromId` and `GetPartNamesFromPartIds` use the index while the
  mesh holds as many parts and the part found still has that name and id, and search as before otherwise. The index
  is per thread scope and is not stored (`[NonSerialized]`); results keep the order of the parts.

Measured (`X/Checks/Performance/run.py`, no window, 1428 parts of three STEP files, part picks limited to the first
mesher type):

| case | before | after |
|---|---|---|
| 30 boxes of 20 parts | 33 s, last box 2.1 s | 7.4 s after the camera fix alone |
| 120 boxes of 10 parts | 34.7 s, last box 0.59 s | 10.3 s, last box 0.15 s |
| resolve 1210 picks (`GetSelectionIds`) | 35 ms | 5 ms |
| one box over 250 parts | 1.94 s (package) | 0.28 s |
| one box over 500 parts | — | 0.50 s |

**STEP imports in the package were about four times slower than on .NET 11** (fixed by D072). The import runs NetGenMesher once
per part (18 at a time). .NET 10 (the package's runtime, 10.0.14) starts a process with `fork()`, which for a process
of this size waits on the process-wide fork lock, so about two run at once; .NET 11 uses `posix_spawn`. `oplata-4mm.stp`
(672 parts): 15–16 s in the package, 4.0 s on .NET 11 with the same code and binaries. A smaller GC reservation
(`DOTNET_GCRegionRange=0x100000000`) gives 9.8 s but caps the heap; not used. Fixed by moving both builds to .NET 11
(D072, source `ec3ca81d`): in the packages (runtime 11.0.0, sandboxed) `oplata-4mm.stp` imports in 4.0 s (PrePoMax-X)
and 4.1 s (PrePoMax-mac), `obicna_rebra-5mm.stp` in 4.8–5.0 s; one box over 250 parts 0.28 s / 0.29 s; 120 boxes of 10
parts 10.9 s, the last box 0.16 s.
