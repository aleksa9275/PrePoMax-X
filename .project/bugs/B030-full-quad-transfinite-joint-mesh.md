# B030 — Full-quad recombination with transfinite/submapped faces fails on an imprinted shape (original; worked around in PrePoMax-X)

Found 1 December 2026 on the maintainer's pontoon (`pontoon.pmx`, 2236 CAD shell parts, one `Shell_Gmsh-1`: simple
full-quad, transfinite four-sided and submapped faces; MaxH 50, MinH 5).

Connected meshing (F001) imprints the touching parts on one another and meshes the imprinted shape by the original
Gmsh route, the one a compound part takes in PrePoMax. Gmsh warns three times "Full-quad recombination only compatible
with transfinite meshes if those are performed first" and stops in 2D with "1D mesh cannot be divided by 2": a curve
with an odd number of elements borders a surface that full-quad recombination halves. `MakeFullQuadEdgeCountsEven`
evens the pinned counts of the recombined surfaces, and `SetTransfiniteShellFaces` balances the structured faces with
full-quad bounds, but on this shape a curve still ends up odd. The same parts meshed one by one do not fail; nor do
either setting alone (full-quad without transfinite/submapped: 230 085 elements, welded; simple recombination with
them: 141 000, welded).

Reproduction: parts 1-559 of the pontoon fail together (and 1119-1677); 1-279 and 280-559 each mesh, so the failing
curve lies where the two halves meet - no small case yet.

**Original code, fixed after parity (D061).** Since the imprinted shape is meshed by upstream's own route, the cause is
in `CaeMesh/Meshing/Gmsh/GmshAPI.cs` (curve counts of full-quad surfaces next to structured ones). To find: dump the
1D counts before 2D and name the odd curve and its surfaces.

**PrePoMax-X workaround (F003).** When a welded group with this combination fails, connected meshing meshes it again
with full-quad recombination and the transfinite and submapped faces meshed free, and the summary notes it; the
setting warning says so beforehand.
