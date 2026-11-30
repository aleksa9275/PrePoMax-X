# B027 — Selecting thousands of parts in the model tree froze the window; imports slow with the window open (fixed)

Found 30 November 2026: the maintainer's app (preview 9) stayed busy for minutes after a range selection of about
2900 parts in the model tree. Sampled in the running process (perf map, `sample`) and with
`X/Checks/Performance/run.py --gui --mode tree` (the main window open; the selection as the tree makes it,
`Controller.Highlight3DObjects` on the user-interface thread).

Causes (each multiplied by the number of parts, so the time grew with its square):
1. **The view painted on every invalidation.** The portable `VtkNativeHost` rendered the whole scene for each
   `Invalidate`; vtkControl invalidates after each highlight. On Windows `Invalidate` queues one WM_PAINT for all.
   Now `Invalidate` queues one paint on the user-interface loop (`Refresh` still paints at once; without a loop the
   view paints at once as before).
2. **The camera was adjusted once per tree item.** `Highlight3DObjects` highlights item by item; each
   `HighlightGeometryParts` adjusted the camera at its end (B025 merged the adjustments inside one call only). The loop
   now suspends the adjustment, as does `DrawGeomParts`, which redrew every part after an import with an adjustment
   per part.
3. **Calls to the user-interface thread waited for a 5 ms timer.** Mesher output reaches the output window line by
   line through a synchronous call to the user-interface thread, so the parallel meshers of an import queued behind
   the timer of the front end's message queue. Queued calls now wake the loop at once (`ToolkitSynchronizationContext.Wake`).

Measured on the local app with the window open (1428 parts of three STEP files; 2672 when imported twice):

| case | before | after |
|---|---|---|
| select 400 parts in the tree | 16.4 s | 0.08 s |
| select 2672 parts in the tree | minutes (maintainer's app) | 0.6 s |
| import `oplata-4mm.stp` / `obicna_rebra-5mm.stp` | 13.7 s / 18.4 s | 3.7 s / 3.7 s |
| the same imported again (2672 parts in the model) | 8.7 s / 13.5 s (after 3.) | 4.1 s / 4.6 s |
