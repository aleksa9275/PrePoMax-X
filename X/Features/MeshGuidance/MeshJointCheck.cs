// PrePoMax-X (D071, F003): the joint check. Finds the nodes on the free edges of shell mesh parts that lie on another
// shell part without being connected to it - the nodes of a joint that is not welded - and counts the joint nodes
// that are shared. A free-edge node is tested against the elements of the other parts near it: it is unconnected
// where it lies on one of them (within a small share of that element's size) and is not one of its nodes.
using System;
using System.Collections.Generic;
using System.Linq;
using CaeGlobals;
using CaeMesh;

namespace PrePoMaxX.Features
{
    internal static class MeshJointCheck
    {
        // A node lies on an element within this share of the element's size: the nodes of a joint lie on the CAD
        // faces of both parts, and an element departs from a curved face by its chord deviation
        const double OnElementTolerance = 0.02;

        internal sealed class Result
        {
            public int TestedParts;
            public int FreeEdgeNodes;
            public int SharedJointNodes;
            /// <summary>The unconnected nodes: id and coordinates.</summary>
            public List<int> UnconnectedNodeIds = new List<int>();
            public List<double[]> UnconnectedNodeCoors = new List<double[]>();
            /// <summary>Unconnected nodes per pair of parts (the part of the node, the part it lies on).</summary>
            public Dictionary<Tuple<string, string>, int> UnconnectedPairs = new Dictionary<Tuple<string, string>, int>();
            public double Seconds;

            public string[] Describe(int maxPairs = 20)
            {
                List<string> lines = new List<string>();
                lines.Add("Joint check (" + Seconds.ToString("0.0") + " s): " + TestedParts + " shell part(s), " + SharedJointNodes + " joint node(s) shared, " +
                          UnconnectedNodeIds.Count + " node(s) lie on another part without being connected to it.");
                foreach (var pair in UnconnectedPairs.OrderByDescending(p => p.Value).Take(maxPairs))
                    lines.Add("  " + pair.Key.Item1 + " on " + pair.Key.Item2 + ": " + pair.Value + " node(s)");
                if (UnconnectedPairs.Count > maxPairs)
                    lines.Add("  ... and " + (UnconnectedPairs.Count - maxPairs) + " more pair(s)");
                return lines.ToArray();
            }
        }

        sealed class Element
        {
            public int Part;
            public double[][] Corners;
            public double Tolerance;
        }

        /// <summary>
        /// Checks the joints of the shell parts. With partsOfInterest only the joints that involve one of those parts
        /// are reported (the other parts are still tested against them).
        /// </summary>
        public static Result Check(FeMesh mesh, ICollection<string> partsOfInterest = null)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Result result = new Result();
            BasePart[] parts = mesh.Parts.Values.Where(part => part.PartType == PartType.Shell && part.Labels != null &&
                                                               part.Labels.Length > 0).ToArray();
            result.TestedParts = parts.Length;
            if (parts.Length == 0) return result;
            bool[] ofInterest = parts.Select(part => partsOfInterest == null || partsOfInterest.Contains(part.Name))
                                     .ToArray();
            // The corner nodes of each part and the parts of each node
            Dictionary<int, int> nodePart = new Dictionary<int, int>();          // the first part of a node
            Dictionary<int, HashSet<int>> nodeParts = new Dictionary<int, HashSet<int>>(); // nodes of several parts
            List<Element> elements = new List<Element>();
            List<int>[] freeEdgeNodes = new List<int>[parts.Length];
            double edgeLengthSum = 0;
            int edgeCount = 0;
            for (int p = 0; p < parts.Length; p++)
            {
                Dictionary<long, int> edgeUse = new Dictionary<long, int>();
                foreach (int elementId in parts[p].Labels)
                {
                    if (!mesh.Elements.TryGetValue(elementId, out FeElement element) || !(element is FeElement2D)) continue;
                    int corners = element.NodeIds.Length == 3 || element.NodeIds.Length == 6 ? 3 :
                                  element.NodeIds.Length == 4 || element.NodeIds.Length == 8 ? 4 : 0;
                    if (corners == 0) continue;
                    double[][] coors = new double[corners][];
                    double minEdge = double.MaxValue;
                    for (int k = 0; k < corners; k++)
                    {
                        int a = element.NodeIds[k], b = element.NodeIds[(k + 1) % corners];
                        coors[k] = mesh.Nodes[a].Coor;
                        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                        edgeUse.TryGetValue(key, out int count);
                        edgeUse[key] = count + 1;
                        AddNodePart(nodePart, nodeParts, a, p);
                    }
                    for (int k = 0; k < corners; k++)
                    {
                        double length = Distance(coors[k], coors[(k + 1) % corners]);
                        if (length > 0 && length < minEdge) minEdge = length;
                        edgeLengthSum += length;
                        edgeCount++;
                    }
                    elements.Add(new Element { Part = p, Corners = coors,
                                               Tolerance = OnElementTolerance * (minEdge == double.MaxValue ? 0 : minEdge) });
                }
                HashSet<int> free = new HashSet<int>();
                foreach (var edge in edgeUse)
                {
                    if (edge.Value != 1) continue;
                    free.Add((int)(edge.Key >> 32));
                    free.Add((int)(edge.Key & 0xffffffff));
                }
                freeEdgeNodes[p] = free.ToList();
            }
            if (elements.Count == 0) return result;
            // A grid of cells as large as the mean element edge, each with the elements whose box reaches into it
            double cell = edgeLengthSum / Math.Max(1, edgeCount);
            if (!(cell > 0)) cell = 1;
            Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
            for (int e = 0; e < elements.Count; e++)
            {
                double[] min = { double.MaxValue, double.MaxValue, double.MaxValue };
                double[] max = { double.MinValue, double.MinValue, double.MinValue };
                foreach (double[] c in elements[e].Corners)
                    for (int k = 0; k < 3; k++) { min[k] = Math.Min(min[k], c[k]); max[k] = Math.Max(max[k], c[k]); }
                double t = elements[e].Tolerance;
                int x0 = Index(min[0] - t, cell), x1 = Index(max[0] + t, cell);
                int y0 = Index(min[1] - t, cell), y1 = Index(max[1] + t, cell);
                int z0 = Index(min[2] - t, cell), z1 = Index(max[2] + t, cell);
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        for (int z = z0; z <= z1; z++)
                        {
                            long key = Key(x, y, z);
                            if (!grid.TryGetValue(key, out List<int> list)) grid[key] = list = new List<int>();
                            list.Add(e);
                        }
            }
            // The free-edge nodes: shared with another part, or lying on one unconnected
            HashSet<int> counted = new HashSet<int>();
            for (int p = 0; p < parts.Length; p++)
            {
                foreach (int nodeId in freeEdgeNodes[p])
                {
                    if (!counted.Add(nodeId)) continue;
                    result.FreeEdgeNodes++;
                    HashSet<int> owners = nodeParts.TryGetValue(nodeId, out HashSet<int> several) ? several : null;
                    if (owners != null)
                    {
                        if (owners.Any(o => ofInterest[o])) result.SharedJointNodes++;
                        continue;
                    }
                    double[] point = mesh.Nodes[nodeId].Coor;
                    if (!grid.TryGetValue(Key(Index(point[0], cell), Index(point[1], cell), Index(point[2], cell)),
                                          out List<int> near)) continue;
                    foreach (int e in near)
                    {
                        Element element = elements[e];
                        if (element.Part == p || !(ofInterest[p] || ofInterest[element.Part])) continue;
                        if (DistanceToElement(point, element.Corners, element.Tolerance) > element.Tolerance) continue;
                        result.UnconnectedNodeIds.Add(nodeId);
                        result.UnconnectedNodeCoors.Add(point);
                        var key = Tuple.Create(parts[p].Name, parts[element.Part].Name);
                        result.UnconnectedPairs.TryGetValue(key, out int count);
                        result.UnconnectedPairs[key] = count + 1;
                        break;
                    }
                }
            }
            result.Seconds = watch.Elapsed.TotalSeconds;
            return result;
        }

        static void AddNodePart(Dictionary<int, int> nodePart, Dictionary<int, HashSet<int>> nodeParts, int nodeId,
                                int part)
        {
            if (!nodePart.TryGetValue(nodeId, out int first)) { nodePart[nodeId] = part; return; }
            if (first == part) return;
            if (!nodeParts.TryGetValue(nodeId, out HashSet<int> set)) nodeParts[nodeId] = set = new HashSet<int> { first };
            set.Add(part);
        }
        static double DistanceToElement(double[] p, double[][] c, double limit)
        {
            double d = ConnectedMeshing.PointTriangleDistance(p, c[0], c[1], c[2]);
            if (c.Length == 4 && d > limit) d = Math.Min(d, ConnectedMeshing.PointTriangleDistance(p, c[0], c[2], c[3]));
            return d;
        }
        static double Distance(double[] a, double[] b)
        {
            double x = a[0] - b[0], y = a[1] - b[1], z = a[2] - b[2];
            return Math.Sqrt(x * x + y * y + z * z);
        }
        static int Index(double value, double cell) => (int)Math.Floor(value / cell);
        static long Key(int x, int y, int z) =>
            ((long)(x & 0x1fffff) << 42) | ((long)(y & 0x1fffff) << 21) | (long)(z & 0x1fffff);
    }
}
