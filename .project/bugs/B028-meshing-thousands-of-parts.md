# B028 — Meshing 2900 CAD shell parts took over 30 minutes; the connected group failed (fixed)

Found 30 November 2026 on the maintainer's pontoon (the eight STEP files of `test4-prepomax-ponton/part`, 2909 shell
parts) in preview 10, sampled in the running app. The run took over 30 minutes: 3 min 15 s before any mesher ran, a
connected group of 2727 parts that failed after 6.6 minutes, then 2.5 parts per second one by one.

Causes and fixes:
1. **CAD data over about 240 KB came back cut (port, both builds).** `CaeGlobals.StringCompressor.DecompressString`
   read the gzip stream with one `Read`, which on .NET 6 and later may return only part of the data; the rest stayed
   zero. Every geometry part keeps its BREP text compressed, so a large part (here the imprinted shape of the group,
   1.6 MB) reached Gmsh truncated and was meshed empty. It now reads until the buffer is full. This could hit any large
   CAD part, not only connected meshing.
2. **Each part's mesh items were found by searching all parts (both builds).** `GetPartMeshingParameters` and the
   item checks call `FeMesh.GetPartFromId` for every id an item selects, a linear search: `CreateMeshes` now indexes
   the parts by id for the batch (B025's `BeginPartIdLookup`; a miss in the index now falls back to the search, so a
   part that replaced another during the batch is still found).
3. **Checking a default mesh item walked all parts with a search per part (both builds).**
   `FeModel.IsMeshSetupItemCoveringAPart` called `GetCompoundPartOfSubPart` (a search over all parts) for each part
   until it reached the covered one, for every part: cubic in the part count. A part that is not a compound and not
   selected by the item is passed before that search (sweeps excepted, whose rule differs); the result is unchanged.
4. **A connected Gmsh group was meshed at the size of its smallest part (F001).** With default parameters the group
   took the finest default of its parts for the whole joint (380 000 nodes after the 1D step, still meshing after
   11 minutes). The group's maximum is now the coarsest default and each part's default is given at the vertices of
   its edges (the finest where parts meet); sizes at vertices, not numbers of elements on edges, which made
   structured faces fail (opposite sides 14 against 20). The joint is meshed in about 110 s.
5. **Parts imported twice broke the whole group (F001).** `oplata_sa_stubovima-4mm.stp` holds the 692 plates of
   `oplata-4mm.stp` again; the imprinting merges coinciding faces, so those parts got no face of the joint mesh and
   the group failed. They are now reported in the output and meshed on their own; the rest stays connected.

Also: a progress bar for long batches (meshing part by part, the tessellation of an import): the status strip's bar
shows the share done instead of only moving (`Controller.ReportProgress`, a partial method the original leaves
empty; `X/App/PrePoMax/Progress.cs`).

Measured (local app, no window, all eight files, `X/Checks/Performance/run.py --mode mesh`): grouping 3 min 15 s →
2 s; the whole batch 293 s (the 692 duplicate parts one by one 153 s, the connected joint of the rest about 2 min),
501 000 elements. Still single-threaded: our Gmsh 4.13 build has no OpenMP, so one Gmsh meshes the joint on one core.
