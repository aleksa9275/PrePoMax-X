# B032 — SPOOLES crashes (SIGSEGV) in the first factorization of a large expanded-shell model (open; likely original)

Found 3 December 2026 on the same deck as B031 (`CALC-V2-most28x2`: 103 610 S8 shells, 305 826 nodes, expanded by
CalculiX to C3D20R, so roughly 0.9 M nodes and well over a million equations; plasticity; `Nlgeom`), with both steps
switched to `Solver=Spooles`. macOS ARM64, CalculiX 2.22 i8 with the B022-patched SPOOLES 2.2.

## Observation

- ccx exits with 139 (SIGSEGV) about 75 s in, during the first solve of step 1 (no `.sta`/`.cvg` entries).
- Crash report (`~/Library/Logs/DiagnosticReports/ccx-2026-12-03-124741.ips`), multithreaded run:
  `nonlingeo -> spooles -> spooles_factor -> factor_MT -> FrontMtx_postProcess -> FrontMtx_splitUpperMatrices ->
  I2Ohash_insert`, `KERN_INVALID_ADDRESS` at a garbage address.
- Same deck with `CCX_NPROC_EQUATION_SOLVER=1` (serial SPOOLES, `ccx-2026-12-03-125139.000.ips`): the same crash in
  the serial path (`factor` instead of `factor_MT`), after 138 s, peak memory 22.4 GB of 48 GB.

## Assessment

Not a threading race (B022 is not involved): serial SPOOLES fails identically. SPOOLES 2.2 uses 32-bit `int` for its
internal sizes and indices regardless of CalculiX's i8 build, and this factor is very large; an overflow in the factor
storage is the likely cause. CalculiX's documentation advises against SPOOLES for large models. Probably the same on
Windows (original limitation) — to confirm with the reference `ccx_dynamic.exe`.

## To do (after parity, D061)

1. Confirm on the Windows reference.
2. If original: consider a clear message in PrePoMax-X when SPOOLES is chosen for a very large model, rather than a
   bare exit code 139. Do not patch SPOOLES's integer width.
