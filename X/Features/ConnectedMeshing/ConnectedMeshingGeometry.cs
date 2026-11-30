// PrePoMax-X (D071, F001): the geometry of connected meshing - which parts touch and which part each face of a
// joint mesh lies on - measured on the parts' CAD tessellation in the geometry view.
using System;
using System.Collections.Generic;
using System.Linq;
using CaeGlobals;
using CaeMesh;

namespace PrePoMaxX.Features
{
    internal static class ConnectedMeshing
    {
        /// <summary>On in PrePoMax-X; PREPOMAXX_CONNECTED_MESHING=0 meshes every part on its own, as PrePoMax does.</summary>
        public static bool Enabled => Environment.GetEnvironmentVariable("PREPOMAXX_CONNECTED_MESHING") != "0";
        // A part touches another where its model edges lie on the other's faces, within this share of the smaller
        // part's size: the tessellation of a curved face departs from the face by up to its deflection
        const double TouchTolerance = 0.005;

        /// <summary>The triangles of a part's tessellation, for distances from points.</summary>
        internal sealed class Triangles
        {
            readonly double[][][] _triangles;
            readonly BoundingBox[] _boxes;
            public readonly BoundingBox Box;
            public readonly double[][] EdgePoints;

            public Triangles(FeMesh geometry, BasePart part)
            {
                VisualizationData vis = part.Visualization;
                _triangles = vis.Cells.Where(cell => cell.Length >= 3)
                                      .Select(cell => new[] { Coor(geometry, cell[0]), Coor(geometry, cell[1]),
                                                              Coor(geometry, cell[2]) }).ToArray();
                _boxes = _triangles.Select(t => { var b = new BoundingBox(); b.IncludeCoors(t); return b; }).ToArray();
                Box = new BoundingBox();
                foreach (var t in _triangles) Box.IncludeCoors(t);
                EdgePoints = (vis.EdgeCells ?? new int[0][]).SelectMany(cell => cell).Distinct()
                                                            .Select(id => Coor(geometry, id)).ToArray();
            }
            static double[] Coor(FeMesh geometry, int nodeId) => geometry.Nodes[nodeId].Coor;

            /// <summary>The distance from the point to the nearest triangle, or infinity beyond the limit.</summary>
            public double Distance(double[] p, double limit = double.PositiveInfinity)
            {
                double best = limit;
                for (int i = 0; i < _triangles.Length; i++)
                {
                    BoundingBox b = _boxes[i];
                    if (p[0] < b.MinX - best || p[0] > b.MaxX + best || p[1] < b.MinY - best || p[1] > b.MaxY + best ||
                        p[2] < b.MinZ - best || p[2] > b.MaxZ + best) continue;
                    double d = PointTriangleDistance(p, _triangles[i][0], _triangles[i][1], _triangles[i][2]);
                    if (d < best) best = d;
                }
                return best < limit ? best : double.PositiveInfinity;
            }
        }

        /// <summary>Whether two candidate parts touch: an edge of one lies on the faces of the other.</summary>
        internal sealed class TouchTest
        {
            readonly Triangles[] _parts;
            public TouchTest(FeMesh geometry, IList<GeometryPart> parts)
            {
                _parts = parts.Select(part => new Triangles(geometry, part)).ToArray();
            }
            public bool Touch(int i, int j)
            {
                Triangles a = _parts[i], b = _parts[j];
                double tolerance = TouchTolerance * Math.Min(a.Box.GetDiagonal(), b.Box.GetDiagonal());
                if (!a.Box.Intersects(b.Box) && !Near(a.Box, b.Box, tolerance)) return false;
                return a.EdgePoints.Any(p => b.Distance(p, tolerance) < tolerance) ||
                       b.EdgePoints.Any(p => a.Distance(p, tolerance) < tolerance);
            }
            static bool Near(BoundingBox a, BoundingBox b, double d) =>
                a.MaxX + d >= b.MinX && b.MaxX + d >= a.MinX && a.MaxY + d >= b.MinY && b.MaxY + d >= a.MinY &&
                a.MaxZ + d >= b.MinZ && b.MaxZ + d >= a.MinZ;
        }

        /// <summary>
        /// Splits the joint mesh - one part named after parts[0] - into one mesh part per geometry part, face by face:
        /// a face of the imprinted shape lies on the face of exactly one part, found from a few of its elements. The
        /// parts keep the shared nodes. A part that gets no face - it lies wholly on other parts, as a part imported
        /// twice does: the imprinting merges coinciding faces - is left out and returned, to be meshed on its own.
        /// </summary>
        public static string[] SplitByParts(FeMesh mesh, FeMesh geometry, GeometryPart[] parts)
        {
            BasePart joint = mesh.Parts[parts[0].Name];
            Triangles[] triangles = parts.Select(part => new Triangles(geometry, part)).ToArray();
            VisualizationData vis = joint.Visualization;
            List<int>[] elementIds = parts.Select(_ => new List<int>()).ToArray();
            foreach (int[] faceCells in vis.CellIdsByFace)
            {
                int[] votes = new int[parts.Length];
                int step = Math.Max(1, faceCells.Length / 9);
                for (int k = 0; k < faceCells.Length; k += step)
                {
                    double[] c = Centroid(mesh, mesh.Elements[vis.CellIds[faceCells[k]]]);
                    int nearest = 0;
                    double best = double.PositiveInfinity;
                    for (int p = 0; p < parts.Length; p++)
                    {
                        // A part whose box is farther than the nearest part found so far cannot be nearer
                        BoundingBox b = triangles[p].Box;
                        if (c[0] < b.MinX - best || c[0] > b.MaxX + best || c[1] < b.MinY - best || c[1] > b.MaxY + best ||
                            c[2] < b.MinZ - best || c[2] > b.MaxZ + best) continue;
                        double d = triangles[p].Distance(c, best);
                        if (d < best) { best = d; nearest = p; }
                    }
                    votes[nearest]++;
                }
                int owner = Array.IndexOf(votes, votes.Max());
                foreach (int cell in faceCells) elementIds[owner].Add(vis.CellIds[cell]);
            }
            string[] empty = Enumerable.Range(0, parts.Length).Where(p => elementIds[p].Count == 0)
                                       .Select(p => parts[p].Name).ToArray();
            int keeper = Enumerable.Range(0, parts.Length).FirstOrDefault(p => elementIds[p].Count > 0);
            if (elementIds[keeper].Count == 0) throw new CaeException("the joint mesh lies on none of the parts");
            // The keeper - the first part with faces - keeps what the others do not take
            if (keeper != 0)
            {
                mesh.Parts.Remove(joint.Name);
                joint.Name = parts[keeper].Name;
                mesh.Parts.Add(joint.Name, joint);
            }
            int[] others = Enumerable.Range(0, parts.Length).Where(p => p != keeper && elementIds[p].Count > 0).ToArray();
            if (others.Length > 0)
            {
                string[] setNames = others.Select(p => "X_Connected_" + p + "_" + Guid.NewGuid().ToString("N")).ToArray();
                for (int i = 0; i < others.Length; i++)
                    mesh.ElementSets.Add(setNames[i], new FeElementSet(setNames[i], elementIds[others[i]].ToArray()));
                mesh.CreatePartsFromElementSets(setNames, out _, out BasePart[] newParts);
                for (int i = 0; i < others.Length; i++)
                {
                    BasePart part = newParts[i];
                    mesh.Parts.Remove(part.Name);
                    part.Name = parts[others[i]].Name;
                    mesh.Parts.Add(part.Name, part);
                }
            }
            mesh.DetectFaceTypes(false);
            mesh.DetectEdgeTypes(false);
            return empty;
        }
        /// <summary>
        /// Gives the local mesh sizes of the group's parts to the imprinted part, as Gmsh reads them: element counts of
        /// edges and sizes at vertices. A selected face or part stands for its edges, as in Controller.GetMeshItemSizes.
        /// An edge the imprinting cut into pieces passes an element size on to every piece and a number of elements
        /// shared by length, at least one each; an edge the imprinting made (along a joint) gets nothing, as it had
        /// nothing. Returns the items for the imprinted part, each of one size.
        /// </summary>
        public static List<LocalMeshSize> MapLocalMeshSizes(FeMesh geometry, IEnumerable<LocalMeshSize> sizes,
                                                            IList<GeometryPart> parts, BasePart joint)
        {
            Dictionary<int, BasePart> partsById = parts.ToDictionary(part => part.PartId, part => (BasePart)part);
            VisualizationData jointVis = joint.Visualization;
            double tolerance = TouchTolerance * parts.Min(part => new Triangles(geometry, part).Box.GetDiagonal());
            double[][][] jointEdges = Enumerable.Range(0, jointVis.EdgeCount)
                                                .Select(e => EdgePolyline(geometry, jointVis, e)).ToArray();
            List<LocalMeshSize> mapped = new List<LocalMeshSize>();
            foreach (LocalMeshSize size in sizes)
            {
                // The vertices and the edges of the group's parts the item selects
                List<Tuple<BasePart, int>> vertices = new List<Tuple<BasePart, int>>();
                List<Tuple<BasePart, int>> edges = new List<Tuple<BasePart, int>>();
                foreach (int geometryId in size.CreationIds ?? new int[0])
                {
                    int[] itemTypePart = FeMesh.GetItemTypePartIdsFromGeometryId(geometryId);
                    if (!partsById.TryGetValue(itemTypePart[2], out BasePart part)) continue;
                    VisualizationData vis = part.Visualization;
                    GeometryType type = (GeometryType)itemTypePart[1];
                    if (type == GeometryType.Vertex) vertices.Add(Tuple.Create(part, itemTypePart[0]));
                    else if (type.IsEdge()) edges.Add(Tuple.Create(part, itemTypePart[0]));
                    else if (type.IsSurface())
                        edges.AddRange(vis.FaceEdgeIds[itemTypePart[0]].Select(e => Tuple.Create(part, e)));
                    else if (type == GeometryType.Part)
                        edges.AddRange(vis.FaceEdgeIds.SelectMany(ids => ids).Distinct().Select(e => Tuple.Create(part, e)));
                }
                // An element size is kept at the vertices; a number of elements, like the original, sets none there
                List<int> ids = new List<int>();
                if (size.Type == LocalMeshSizeTypeEnum.ElementSize)
                {
                    foreach (var vertex in vertices)
                    {
                        double[] p = geometry.Nodes[vertex.Item1.Visualization.VertexNodeIds[vertex.Item2]].Coor;
                        for (int v = 0; v < jointVis.VertexNodeIds.Length; v++)
                        {
                            double[] q = geometry.Nodes[jointVis.VertexNodeIds[v]].Coor;
                            if (Length(Sub(p, q)) < tolerance)
                                ids.Add(FeMesh.GetGeometryId(v, (int)GeometryType.Vertex, joint.PartId));
                        }
                    }
                }
                // Pieces of every edge: by element size all in one item, by number of elements one item per count
                Dictionary<int, List<int>> idsByCount = new Dictionary<int, List<int>>();
                foreach (var edge in edges.Distinct())
                {
                    VisualizationData vis = edge.Item1.Visualization;
                    double[][][] segments = EdgeSegments(geometry, vis, edge.Item2);
                    int[] pieces = Enumerable.Range(0, jointEdges.Length)
                                             .Where(e => jointEdges[e].All(p => SegmentsDistance(p, segments) < tolerance))
                                             .ToArray();
                    foreach (int piece in pieces)
                    {
                        int id = FeMesh.GetGeometryId(piece, (int)GeometryType.Edge, joint.PartId);
                        if (size.Type == LocalMeshSizeTypeEnum.ElementSize) ids.Add(id);
                        else
                        {
                            int count = pieces.Length == 1 ? size.NumOfElements :
                                        Math.Max(1, (int)Math.Round(size.NumOfElements * jointVis.EdgeLengths[piece] /
                                                                    vis.EdgeLengths[edge.Item2],
                                                                    MidpointRounding.AwayFromZero));
                            if (!idsByCount.TryGetValue(count, out List<int> list)) idsByCount[count] = list = new List<int>();
                            list.Add(id);
                        }
                    }
                }
                if (ids.Count > 0) mapped.Add(Copy(size, size.Name, ids, size.NumOfElements));
                foreach (var entry in idsByCount)
                    mapped.Add(Copy(size, size.Name + "_" + entry.Key, entry.Value, entry.Key));
            }
            return mapped;
        }
        /// <summary>
        /// The default element size of each part (sizes[i] of parts[i]) at the vertices of the imprinted part that lie on
        /// the part's edges; a vertex on the edges of several parts takes the finest of their sizes. One item per size.
        /// The edges of the parts are found through a grid, so thousands of parts are matched in one pass.
        /// </summary>
        public static List<LocalMeshSize> MapDefaultSizes(FeMesh geometry, IList<GeometryPart> parts, double[] sizes,
                                                          BasePart joint)
        {
            VisualizationData jointVis = joint.Visualization;
            double tolerance = TouchTolerance * parts.Min(part => new Triangles(geometry, part).Box.GetDiagonal());
            // The edges of the parts, each as its segments and its box, in a grid of cells
            BoundingBox all = new BoundingBox();
            List<(int Part, double[][][] Segments, BoundingBox Box)> partEdges = new List<(int, double[][][], BoundingBox)>();
            for (int i = 0; i < parts.Count; i++)
            {
                VisualizationData vis = parts[i].Visualization;
                for (int e = 0; e < vis.EdgeCount; e++)
                {
                    double[][][] segments = EdgeSegments(geometry, vis, e);
                    BoundingBox box = new BoundingBox();
                    foreach (double[][] segment in segments) box.IncludeCoors(segment);
                    all.IncludeBox(box);
                    partEdges.Add((i, segments, box));
                }
            }
            double cell = Math.Max(all.GetDiagonal() / 200, 10 * tolerance);
            Func<double, long> index = value => (long)Math.Floor(value / cell);
            Dictionary<(long, long, long), List<int>> grid = new Dictionary<(long, long, long), List<int>>();
            for (int k = 0; k < partEdges.Count; k++)
            {
                BoundingBox b = partEdges[k].Box;
                for (long x = index(b.MinX - tolerance); x <= index(b.MaxX + tolerance); x++)
                    for (long y = index(b.MinY - tolerance); y <= index(b.MaxY + tolerance); y++)
                        for (long z = index(b.MinZ - tolerance); z <= index(b.MaxZ + tolerance); z++)
                        {
                            if (!grid.TryGetValue((x, y, z), out List<int> list)) grid[(x, y, z)] = list = new List<int>();
                            list.Add(k);
                        }
            }
            // Each vertex of the imprinted part takes the finest size of the part edges it lies on. Sizes at vertices,
            // not numbers of elements on edges: a structured (transfinite) face needs equal numbers on its opposite
            // sides, which fixed numbers from the sizes of different parts would not give; Gmsh fits them to sizes
            Dictionary<int, double> sizeById = new Dictionary<int, double>();
            for (int v = 0; v < jointVis.VertexNodeIds.Length; v++)
            {
                double[] q = geometry.Nodes[jointVis.VertexNodeIds[v]].Coor;
                if (!grid.TryGetValue((index(q[0]), index(q[1]), index(q[2])), out List<int> candidates)) continue;
                double best = double.PositiveInfinity;
                foreach (int k in candidates)
                {
                    double size = sizes[partEdges[k].Part];
                    if (size < best && SegmentsDistance(q, partEdges[k].Segments) < tolerance) best = size;
                }
                if (!double.IsPositiveInfinity(best))
                    sizeById[FeMesh.GetGeometryId(v, (int)GeometryType.Vertex, joint.PartId)] = best;
            }
            List<LocalMeshSize> items = new List<LocalMeshSize>();
            foreach (var bySize in sizeById.GroupBy(entry => entry.Value).OrderByDescending(g => g.Key))
            {
                LocalMeshSize item = new LocalMeshSize("X_Default_Size_" + items.Count);
                item.Type = LocalMeshSizeTypeEnum.ElementSize;
                item.MeshSize = bySize.Key;
                item.CreationIds = bySize.Select(entry => entry.Key).ToArray();
                items.Add(item);
            }
            return items;
        }
        static LocalMeshSize Copy(LocalMeshSize size, string name, List<int> ids, int numOfElements)
        {
            LocalMeshSize copy = size.DeepCopy();
            copy.Name = name;
            copy.CreationIds = ids.Distinct().ToArray();
            copy.NumOfElements = numOfElements;
            return copy;
        }
        static double[][] EdgePolyline(FeMesh geometry, VisualizationData vis, int edgeId)
        {
            return vis.EdgeCellIdsByEdge[edgeId].SelectMany(cell => vis.EdgeCells[cell]).Distinct()
                      .Select(nodeId => geometry.Nodes[nodeId].Coor).ToArray();
        }
        /// <summary>The segments of an edge's cells (a parabolic cell 0--2--1 gives two).</summary>
        static double[][][] EdgeSegments(FeMesh geometry, VisualizationData vis, int edgeId)
        {
            List<double[][]> segments = new List<double[][]>();
            foreach (int cell in vis.EdgeCellIdsByEdge[edgeId])
            {
                int[] n = vis.EdgeCells[cell];
                if (n.Length == 3)
                {
                    segments.Add(new[] { geometry.Nodes[n[0]].Coor, geometry.Nodes[n[2]].Coor });
                    segments.Add(new[] { geometry.Nodes[n[2]].Coor, geometry.Nodes[n[1]].Coor });
                }
                else segments.Add(new[] { geometry.Nodes[n[0]].Coor, geometry.Nodes[n[n.Length - 1]].Coor });
            }
            return segments.ToArray();
        }
        /// <summary>The distance from p to the nearest of the segments.</summary>
        static double SegmentsDistance(double[] p, double[][][] segments)
        {
            double best = double.PositiveInfinity;
            foreach (double[][] segment in segments)
            {
                double[] a = segment[0], d = Sub(segment[1], a);
                double dd = Dot(d, d);
                double t = dd == 0 ? 0 : Math.Max(0, Math.Min(1, Dot(Sub(p, a), d) / dd));
                best = Math.Min(best, Length(Sub(p, new[] { a[0] + d[0] * t, a[1] + d[1] * t, a[2] + d[2] * t })));
            }
            return best;
        }
        static double[] Centroid(FeMesh mesh, FeElement element)
        {
            int corners = element.NodeIds.Length == 6 ? 3 : element.NodeIds.Length == 8 ? 4 : element.NodeIds.Length;
            double[] c = new double[3];
            for (int i = 0; i < corners; i++)
            {
                FeNode node = mesh.Nodes[element.NodeIds[i]];
                c[0] += node.X / corners; c[1] += node.Y / corners; c[2] += node.Z / corners;
            }
            return c;
        }
        /// <summary>The distance from p to the triangle abc (Ericson, Real-Time Collision Detection, 5.1.5).</summary>
        public static double PointTriangleDistance(double[] p, double[] a, double[] b, double[] c)
        {
            double[] ab = Sub(b, a), ac = Sub(c, a), ap = Sub(p, a);
            double d1 = Dot(ab, ap), d2 = Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return Length(ap);
            double[] bp = Sub(p, b);
            double d3 = Dot(ab, bp), d4 = Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return Length(bp);
            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return Distance(p, a, ab, d1 / (d1 - d3));
            double[] cp = Sub(p, c);
            double d5 = Dot(ab, cp), d6 = Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return Length(cp);
            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return Distance(p, a, ac, d2 / (d2 - d6));
            double va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
                return Distance(p, b, Sub(c, b), (d4 - d3) / ((d4 - d3) + (d5 - d6)));
            double denom = 1 / (va + vb + vc);
            double v = vb * denom, w = vc * denom;
            double[] q = { a[0] + ab[0] * v + ac[0] * w, a[1] + ab[1] * v + ac[1] * w, a[2] + ab[2] * v + ac[2] * w };
            return Length(Sub(p, q));
        }
        static double Distance(double[] p, double[] origin, double[] direction, double t) =>
            Length(Sub(p, new[] { origin[0] + direction[0] * t, origin[1] + direction[1] * t, origin[2] + direction[2] * t }));
        static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        static double Length(double[] a) => Math.Sqrt(Dot(a, a));
    }
}
