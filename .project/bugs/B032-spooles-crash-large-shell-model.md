# B032 — SPOOLES crashes (SIGSEGV) in the first factorization of a large model (original; fixed 3 December 2026)

Found 3 December 2026 on the same deck as B031 (`CALC-V2-most28x2`: 103 610 S8 shells expanded to C3D20R, 2 119 257
equations; plasticity; `Nlgeom`) with both steps switched to `Solver=Spooles`. macOS ARM64, CalculiX 2.22 i8 with the
B022-patched SPOOLES 2.2.

## Observation

- ccx exits with 139 (SIGSEGV) about 75 s in, during the first solve of step 1.
- Crash report (`ccx-2026-12-03-124741.ips`), multithreaded: `spooles_factor -> factor_MT -> FrontMtx_postProcess ->
  FrontMtx_splitUpperMatrices -> I2Ohash_insert`, `KERN_INVALID_ADDRESS` at a garbage address.
- Same deck with `CCX_NPROC_EQUATION_SOLVER=1` (`ccx-2026-12-03-125139.000.ips`): the same crash in the serial path
  (`factor` instead of `factor_MT`) after 138 s, peak memory 22.4 GB. Not a threading race (B022 not involved).

## Cause

SPOOLES's `I2Ohash` (`I2Ohash/src/util.c`, insert/locate/remove) picks a bucket with
`loc = (loc1*loc2) % nlist` in `int`, where `loc1, loc2 < nlist`. `FrontMtx_postProcess` sizes the table with
`nlist = nfront`; with more than 46 340 fronts the product can exceed 2^31, `loc` goes negative and `heads[loc]` reads
outside the table. The Windows build uses the same SPOOLES source with 32-bit `int`, so this is original behaviour.

## Fix

`ThirdParty/Build/patches/spooles-2.2-i2ohash-overflow.patch`, applied by `ThirdParty/Build/calculix-cpu.py` after the
B022 patch: the product is computed in `long long`. For tables of up to 46 340 lists every bucket is the same as
before; the arithmetic of the factorization is unchanged.

## Evidence (macOS ARM64)

- Small two-step S8 plate with SPOOLES, one thread: displacements of the patched and unpatched builds bit-identical.
  (With 4 threads two unpatched runs already differ by 5.8e-6 relative: SPOOLES MT summation order, pre-existing.)
- Full deck (both steps) with SPOOLES on the patched build, 6 threads: no crash; finishes in 600 s with the same
  iterations and residuals as PaStiX; displacements of all three result sets agree with the patched PaStiX run within
  1e-7 mm (3.9e-9 relative to the largest, 25.3 mm). B031's PaStiX fix was in the same build.
