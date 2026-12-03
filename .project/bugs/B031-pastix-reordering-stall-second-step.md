# B031 — PaStiX stalls in symbol reordering at the start of a second nonlinear step (open; fix later)

Found 3 December 2026 on the maintainer's bridge shell model (`CALC-V2-most28x2`; 103 610 S8 shells, 305 826 nodes,
expanded to C3D20R by CalculiX; plasticity; two `*Static, Solver=PaStiX` steps with `Nlgeom, Inc=100`: step 1 gravity,
step 2 gravity + a surface traction written as ~67 000 `*Cload` lines). macOS ARM64, CalculiX 2.22 i8 with
PaStiX4CalculiX `1b15d792` (`X/Build/Pastix`), PrePoMax-X preview 13.

## Observation

- Step 1 converges normally: 3 iterations (residual 5688 -> 0.25), results written about 3 min after the start.
- Step 2 never reaches its first iteration: `.sta`/`.cvg` unchanged for 4+ min, one thread at 100 % CPU, all other
  threads (OpenMP, PaRSEC, PaStiX isched) waiting at barriers.
- `sample` (two samples, 12:44 and 12:45) shows the same stack each time:
  `nonlingeo -> pastix_main_generic -> pastix_task_analyze -> pastix_subtask_reordering -> pastixSymbolReordering ->
  thread_reorder`, with the one busy worker in `thread_preorder -> symbol_reorder_cblk`.
- So step 2 redoes PaStiX's analysis (CalculiX `pastix.c:307-362` sets `redo`/`forceRedo` when `neq`, `inputformat`
  or the merged nonzero count changes) and the single-threaded supernode row reordering
  (`source-pastix/symbol/symbol_reorder.c`) does not finish in reasonable time. Why step 2's analysis is so much slower
  than step 1's is not known yet.

## Not yet known

- Whether the Windows `ccx_dynamic.exe` (3.0.1 reference, CrossOver) behaves the same on this deck (original vs ours).
- Whether it eventually finishes (left running ~4 min, then stopped by the user).
- Which redo condition triggers at the step change.

## To do (after parity unless it blocks users, D061)

1. Keep the deck (maintainer's model, not in the repo) and time step 1 vs step 2 analysis with PaStiX verbose output.
2. Run the same deck with the Windows reference ccx.
3. Check `IPARM_REORDERING_SPLIT`/`IPARM_REORDERING_STOP` (or disabling symbol reordering) as a mitigation; compare
   with PaStiX4CalculiX upstream settings.

Workaround for users: none confirmed. SPOOLES cannot replace PaStiX here: it crashes on this deck, also serially (B032).
