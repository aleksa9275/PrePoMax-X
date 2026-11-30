# B026 — A local size added again after Undo is sometimes not carried into a connected Gmsh group (open)

Found 30 November 2026 by repeating `X/Features/ConnectedMeshing/Checks/run_history.py` on the packages. Steps 1–4
(mesh, remesh one part, 12 elements on Plate_A's edge x = 100, Undo twice) pass every time. Step 5 adds the same local
size again and meshes Plate_A: in some runs the edge gets 10 elements instead of 12, and in some the Web shares 13
nodes with each plate instead of 31 (458 elements instead of about 600). Regenerating the saved file (`-r`) then gives
10 elements on the edge as well.

| package | runs | failed |
|---|---|---|
| 2d175020 (F001 package of 30 November) | 4 | 4 |
| 22fc2807 (with B025) | 6 | 2 |
| ec3ca81d (.NET 11, D072) | 5 | 4 |

So it predates B025; the earlier single passing run was luck. On .NET 11 (whose process start is faster) it failed
4 of 5 runs (3 of 3 alone, 1 of 2 in the parity check), which points to a dependence on timing (the meshers of a group
run in parallel). Not yet investigated: whether the size added after
Undo is mapped to the joint edges (`ConnectedMeshing.MapLocalMeshSizes`), whether its selection is resolved on the
geometry the Undo replayed, and why the Web's connection to the plates is lost in some runs (the imprint of the group
or the grouping of the parts).
