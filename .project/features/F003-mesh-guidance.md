# F003 — Mesh guidance: where the meshing will go, and what it did

Status: **Implemented** in the PrePoMax-X build (1 December 2026, D071; phase 1). Source: maintainer, 1 December
2026. A working set of mesh settings for the pontoon was found by trial and error: one run took 14 minutes and
welded nothing, because full-quad recombination with transfinite/submapped faces made the joint mesh fail in Gmsh
and connected meshing (F001) fell back to meshing part by part. The maintainer asked for help to know beforehand
in which direction the meshing will go, and chose the assisting tools (they report, they do not mesh) for phase 1.

## Phase 1 (implemented)

PrePoMax-X only (`X/Features/MeshGuidance`); hooks in original files, compiled away by the parity build:
`Controller.SummarizeMeshing` (after a mesh batch), `FrmMain.AddFeatureCommands` (menu entries),
`FrmMain.ShowMeshingSummary` (after Create Mesh), `FrmMeshSetupItem.ConfirmMeshSetupItem` (before a mesh setup item
is applied).

1. **Setting warnings.** Combinations known to defeat welding. Today one rule: a Gmsh item with full-quad
   recombination together with transfinite (three/four-sided) or submapped faces (seen on the pontoon: "1D mesh
   cannot be divided by 2"). Shown when the item is applied in Mesh Setup Item (OK keeps it, Cancel goes back; an
   unattended run only reports it), in the weld preview, and in the output before a welded group is meshed. Each
   newly found failure becomes a rule.
2. **Weld preview** (Mesh > Weld Preview, for the selected parts): the groups that will be welded, the touching parts
   that will be meshed one by one and why (different mesh items or parameters, a thickened shell, other meshers'
   items), the setting warnings, and an element estimate. It asks the question the meshing asks
   (`GetConnectedMeshGroups`), so it says what meshing will do. The parts that will not be welded are highlighted.
3. **Element estimate** (in the preview): per shell part, area / max element size squared (× 2.3 for triangles);
   local mesh sizes are not counted. A size class (100k or 2M), not a prediction.
6. **Summary after meshing** (output "Mesh summary", every batch with shell parts): welded groups, groups meshed one
   by one and why (including a failed joint mesh), and the joint check of the new mesh. After Create Mesh in the
   window, a warning box when something was not welded or a joint is not connected; the unconnected nodes are
   highlighted. `PREPOMAXX_JOINT_CHECK=0` leaves the joint check out.
7. **Check Mesh Joints** (Mesh > Check Mesh Joints): the free-edge nodes of shell mesh parts that lie on another shell
   part (within 2 % of that element's shortest edge) without being one of its nodes; counted per pair of parts and
   highlighted. Works on any mesh, also one meshed by PrePoMax or imported.

## Phase 1b (implemented, 1 December 2026)

- **Welding full-quad with transfinite/submapped faces (B030).** When Gmsh refuses the joint mesh of such a group,
  connected meshing meshes it again with full-quad recombination and those faces meshed free, and the summary notes
  it ("Note: ... welded again with those faces meshed free"). Pontoon with the maintainer's settings: welded, 230 071
  elements, 0 unconnected nodes, 285 s (before: not welded, 819 s). The cause is original code (B030), fixed after
  parity; then the faces can stay structured.
- **Before meshing (8, in part).** Create Mesh writes the element estimate to the output (pontoon: 0.3 s; the items'
  parts are resolved once instead of by GetPartMeshingParameters, 8 s) and above 1 000 000 elements
  (`PREPOMAXX_LARGE_MESH`) asks whether to mesh anyway (OK/Cancel). Hook `FrmMain.ConfirmCreateMesh`.

## Later (not scheduled)

- 8, the rest: a stop after Gmsh's 1D step (counts known exactly) needs a hook in the original Gmsh code; after
  parity, with B030.
- 4, trial mesh of a selection with the figures scaled to the model: phase 1 mostly covers it (mesh a few parts, read
  the summary). Only if still missed.
- 5, side-by-side comparison of settings: costly; probably not.
- A mark in the model tree for parts that were not welded (today: highlight and output).

## Verification (1 December 2026, local macOS app)

- Pontoon (`pontoon.pmx`, 2236 parts), weld preview: 19 s (179 s before the preview used the batch's part-id
  lookup); one welded group, the full-quad + transfinite warning, estimate about 230 000 elements.
- Meshed with the maintainer's settings (819 s): summary "Touching but meshed one by one: 2236 part(s) ... connected
  meshing failed (... 1D mesh cannot be divided by 2)", joint check 51 424 unconnected nodes (the Python analysis of
  the same mesh: 23 426 without a partner + 28 000 coincident but separate). Full-quad with transfinite and
  submapped faces off: 230 085 elements (estimate 230 000), welded, 28 196 joint nodes shared, 0 unconnected.
- Estimate factors from three pontoon runs (default sizes 578k, simple + transfinite 141k, full-quad 230k): within
  about 11 % of each; one geometry only.
- F001 three plates: connected - welded, 35 joint nodes shared, 0 unconnected; separate
  (`PREPOMAXX_CONNECTED_MESHING=0`) - 41 unconnected nodes in four part pairs. `ConnectedMeshing/Checks/run.py` passes.
- With the window (maintainer watching): the Mesh menu has Weld Preview and Check Mesh Joints; the summary warning
  after Create Mesh, the weld preview box and the Mesh Setup Item warning (OK/Cancel) appear.
- `check.py --area controller --area app` passes; `generate-original-forms.py --check` current; the parity app
  builds (the hooks compile away).
- Not run: the release packages; Check Mesh Joints from the menu on the pontoon (the same code as the summary).
