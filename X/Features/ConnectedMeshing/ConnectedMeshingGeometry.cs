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
        /// parts keep the shared nodes.
        /// </summary>
        public static void SplitByParts(FeMesh mesh, FeMesh geometry, GeometryPart[] parts)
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
                        double d = triangles[p].Distance(c, best);
                        if (d < best) { best = d; nearest = p; }
                    }
                    votes[nearest]++;
                }
                int owner = Array.IndexOf(votes, votes.Max());
                foreach (int cell in faceCells) elementIds[owner].Add(vis.CellIds[cell]);
            }
            for (int p = 0; p < parts.Length; p++)
            {
                if (elementIds[p].Count == 0)
                    throw new CaeException("no face of the joint mesh lies on the part '" + parts[p].Name + "'");
            }
            // The first part keeps what the others do not take
            string[] setNames = new string[parts.Length - 1];
            for (int p = 1; p < parts.Length; p++)
            {
                setNames[p - 1] = "X_Connected_" + p + "_" + Guid.NewGuid().ToString("N");
                mesh.ElementSets.Add(setNames[p - 1], new FeElementSet(setNames[p - 1], elementIds[p].ToArray()));
            }
            mesh.CreatePartsFromElementSets(setNames, out _, out BasePart[] newParts);
            for (int p = 1; p < parts.Length; p++)
            {
                BasePart part = newParts[p - 1];
                mesh.Parts.Remove(part.Name);
                part.Name = parts[p].Name;
                mesh.Parts.Add(part.Name, part);
            }
            mesh.DetectFaceTypes(false);
            mesh.DetectEdgeTypes(false);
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
