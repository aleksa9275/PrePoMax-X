# B031 — PaStiX stalls at the start of a second nonlinear step after a *CLOAD on shells (original; fixed 3 December 2026)

Found 3 December 2026 on the maintainer's bridge shell model (`CALC-V2-most28x2`; 103 610 S8 shells, 305 826 nodes,
expanded by CalculiX to C3D20R, 2 119 257 equations; plasticity; two `*Static, Solver=PaStiX` steps with `Nlgeom`:
step 1 gravity, step 2 gravity + a surface traction written as ~67 000 `*Cload` lines). macOS ARM64, CalculiX 2.22 i8
with PaStiX4CalculiX `1b15d792`, PrePoMax-X preview 13.

## Observation

Step 1 converges normally (PaStiX analysis: reordering 1.9 s, nnz 251 231 073, factorization 167 s). Step 2 never
reaches its first iteration: one thread at 100 % in `pastix_task_analyze -> pastixSymbolReordering ->
symbol_reorder_cblk`, all others waiting, for as long as it was left running (4+ min; normally 1.9 s).

## Cause

CalculiX's PaStiX driver (`pastix.c`, `pastix_csc_conversion`) re-analyses only when the number of equations or the
input format changes; otherwise it merges the previous and the current sparsity pattern column by column, assuming
equation *i* is the same unknown in both. That does not hold here: a `*CLOAD` on a node of an expanded shell or beam
adds an MPC (`gen3dforc.f`) that makes one expanded node's DOF dependent and gives the original shell node an
equation, so the count stays the same while all following equations shift. The merged pattern then joins unrelated
rows: step 2 of this deck had nnz **420 539 051** instead of 251 231 073 (same N), and PaStiX's single-threaded
supernode row reordering does not finish on the resulting symbol. The extra entries are zeros, so results were not
wrong, only the analysis cost exploded. A small two-step S8 plate shows the same merge (nnz 1 018 521 -> 1 405 675,
while a fresh analysis of step 2's matrix has 1 018 521) but is fast enough not to notice.

The Windows `ccx_dynamic.exe` ships the same CalculiX 2.22 driver, so this is original behaviour (not yet run there).

## Fix

`ThirdParty/Build/patches/calculix-2.22-pastix-renumbered-pattern.patch`, applied by
`ThirdParty/Build/calculix-cpu.py` to the PaStiX build (recorded with its SHA-256 in the build report): when merging
would grow the current pattern by more than 10 %, the patterns are treated as unrelated and the current one is
analysed afresh, as in a first iteration ("Not reusing csc, the equations were renumbered!"). Small pattern changes
(contact) keep the original merge. PaStiX itself and all other paths are unchanged.

## Evidence (macOS ARM64)

- Small two-step S8 plate (9021 equations), patched build: the renumbering is detected once, no merge, nnz stays
  1 018 521. Elastic variant in double precision, one thread: `.sta` identical to the unpatched build (which is itself
  bit-reproducible); displacements agree within 5.8e-8 relative (last printed digit; different ordering of the same
  matrix).
- Full deck (both steps as the maintainer defined them), patched build, 6 threads: the renumbering is detected once at
  step 2, no merge, nnz stays 251 231 073, step 2 reordering 1.98 s; step 2 converges (two increments, 3 iterations
  each, residual 0.07) and the job finishes in 344 s. The unpatched build on the same deck merged to nnz 420 539 051
  and was stopped in the reordering.
- Maintainer's run in the published PrePoMax-X preview 14 app (3 December 2026, 17:29; packaged ccx, 4 threads; step 2
  with default time settings, one increment of 1.0): step 1 identical to the runs above (3 iterations, residual
  0.099 %); at step 2 the renumbering is detected once, nnz stays 251 231 073, reordering 1.94 s; step 2 converges in
  one increment, 4 iterations (residual 9333 % -> 0.055 %); `Job finished` after 577 s; result sets at times 1.0 and
  2.0. The maintainer checked the results in the app and found them good.
- `X/Build/Pastix/verify_solvers.py` on the patched build: solid static, NLGEOM and frequency agree with SPOOLES
  (2.5e-11, 2.5e-14, 0); the thin plate agrees in double precision (4.6e-7) and fails in mixed precision as before
  (the known `SAME_ON_WINDOWS` case).

Workaround with an unpatched solver: put all loads in one step (verified by the maintainer: converged in 4 iterations,
281 s), or use an amplitude to apply the traction later in that step.
