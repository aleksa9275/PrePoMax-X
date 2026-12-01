// PrePoMax-X (D071, F003): mesh guidance - where the meshing will go before it runs, and what it did after.
// - Setting warnings: combinations of mesh settings known to defeat welding (connected meshing, F001).
// - Weld preview: for the parts to mesh, which touching parts will be welded, which will be meshed on their own and
//   why, and an estimate of the number of elements. It asks the same question the meshing asks
//   (GetConnectedMeshGroups), so it says what the meshing will do, without meshing.
// - Summary after meshing: what was welded, what fell back to meshing part by part, and the joint check
//   (MeshJointCheck) of the new mesh.
using System;
using System.Collections.Generic;
using System.Linq;
using CaeGlobals;
using CaeMesh;
using CaeModel;
using PrePoMaxX.Features;

namespace PrePoMax
{
    public partial class Controller
    {
        /// <summary>A group of touching parts meshed one by one, and why.</summary>
        internal sealed class NotWelded
        {
            public readonly string[] Parts;
            public readonly string Reason;
            public NotWelded(string[] parts, string reason)
            {
                Parts = parts;
                Reason = string.Join(" ", (reason ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            }
            public override string ToString() => MeshGuidance.Names(Parts) + ": " + Reason;
        }

        // Filled by connected meshing for the batch that runs
        private readonly List<string[]> _weldedGroups = new List<string[]>();
        private readonly List<NotWelded> _notWelded = new List<NotWelded>();
        /// <summary>The summary of the last mesh batch; null when it meshed no shell parts.</summary>
        internal MeshGuidance.Summary LastMeshingSummary { get; private set; }

        // Setting warnings
        /// <summary>The warnings about the mesh settings of a part; onlyWelding: only those about welding.</summary>
        internal string[] GetMeshSettingWarnings(string partName, bool onlyWelding)
        {
            List<string> warnings = new List<string>();
            foreach (MeshSetupItem item in GetActiveValidMesherSetupItems(partName))
                warnings.AddRange(MeshGuidance.GetWarnings(item));
            return warnings.Distinct().ToArray();
        }

        // Weld preview
        /// <summary>What meshing the parts would do, written to the output; returns the touching parts that would be
        /// meshed on their own, for highlighting.</summary>
        internal MeshGuidance.Preview PreviewConnectedMeshing(string[] partNames)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            MeshGuidance.Preview preview = new MeshGuidance.Preview();
            string[] names = partNames.Where(name => name != null && _model.Geometry.Parts.ContainsKey(name)).Distinct()
                                      .ToArray();
            // The mesh items of every part are found by part id, indexed once, as in the meshing batch (B028)
            FeMesh.BeginPartIdLookup();
            try
            {
                FillPreview(preview, names);
            }
            finally
            {
                FeMesh.EndPartIdLookup();
            }
            preview.Seconds = watch.Elapsed.TotalSeconds;
            foreach (string line in preview.Describe()) _form.WriteDataToOutput(line);
            return preview;
        }
        private void FillPreview(MeshGuidance.Preview preview, string[] names)
        {
            var phase = System.Diagnostics.Stopwatch.StartNew();
            if (ConnectedMeshing.Enabled)
            {
                SuppressExplodedView();
                try
                {
                    preview.Welded = GetConnectedMeshGroups(names, preview.NotWelded, false);
                    // Parts that are meshed alone whatever touches them (a thickened shell, other meshers' items)
                    preview.Alone = GetPartsMeshedAloneThatTouch(names);
                }
                finally
                {
                    ResumeExplodedViews(false);
                }
            }
            preview.GroupSeconds = phase.Elapsed.TotalSeconds;
            // Element estimate: area over the square of the part's element size, per part
            foreach (string name in names)
            {
                if (!(_model.Geometry.Parts[name] is GeometryPart part) || part is CompoundGeometryPart) continue;
                double area = part.Visualization?.FaceAreas?.Sum() ?? 0;
                MeshingParameters parameters = GetPartMeshingParameters(name);
                if (parameters == null || !(parameters.MaxH > 0) || part.PartType != PartType.Shell) continue;
                MeshSetupItem[] items = GetActiveValidMesherSetupItems(name);
                double factor = MeshGuidance.ElementsPerSquare(items);
                preview.EstimatedElements += area / (parameters.MaxH * parameters.MaxH) * factor;
                preview.ShellParts++;
                foreach (string warning in GetMeshSettingWarnings(name, false))
                {
                    if (!preview.Warnings.TryGetValue(warning, out List<string> parts))
                        preview.Warnings[warning] = parts = new List<string>();
                    parts.Add(name);
                }
            }
        }
        /// <summary>The selected CAD shell parts that connected meshing leaves alone but that touch another shell part,
        /// with the reason.</summary>
        private List<NotWelded> GetPartsMeshedAloneThatTouch(string[] partNames)
        {
            List<NotWelded> alone = new List<NotWelded>();
            List<GeometryPart> shells = _model.Geometry.Parts.Values.OfType<GeometryPart>()
                                            .Where(part => !(part is CompoundGeometryPart) && part.IsCADPart &&
                                                           part.PartType == PartType.Shell).ToList();
            HashSet<string> selected = new HashSet<string>(partNames);
            List<int> loners = Enumerable.Range(0, shells.Count)
                                         .Where(i => selected.Contains(shells[i].Name) &&
                                                     GetConnectedMesher(shells[i].Name) == ConnectedMesher.None).ToList();
            if (loners.Count == 0) return alone;
            ConnectedMeshing.TouchTest touch = new ConnectedMeshing.TouchTest(_model.Geometry, shells);
            foreach (int i in loners)
            {
                string[] touching = Enumerable.Range(0, shells.Count).Where(j => j != i && touch.Touch(i, j))
                                              .Select(j => shells[j].Name).ToArray();
                if (touching.Length == 0) continue;
                string reason = GetActiveValidMeshSetupItems<ThickenShellMesh>(shells[i].Name).Length > 0
                                ? "a thickened shell is meshed on its own"
                                : "its mesh items are not one Gmsh shell or Netgen item";
                alone.Add(new NotWelded(new[] { shells[i].Name }, reason + " (touches " +
                                                                   MeshGuidance.Names(touching) + ")"));
            }
            return alone;
        }

        // Joint check
        internal MeshJointCheck.Result CheckMeshJoints(ICollection<string> partsOfInterest = null)
        {
            if (_model?.Mesh == null) return new MeshJointCheck.Result();
            MeshJointCheck.Result result = MeshJointCheck.Check(_model.Mesh, partsOfInterest);
            _form.WriteDataToOutput("");
            foreach (string line in result.Describe()) _form.WriteDataToOutput(line);
            return result;
        }

        // Summary after meshing
        partial void SummarizeMeshing()
        {
            LastMeshingSummary = null;
            try
            {
                string[] meshed = _lastMeshedModelPartNames ?? new string[0];
                bool shells = _model?.Mesh != null &&
                              meshed.Any(name => _model.Mesh.Parts.TryGetValue(name, out BasePart part) &&
                                                 part.PartType == PartType.Shell);
                if (!shells) return;
                MeshGuidance.Summary summary = new MeshGuidance.Summary();
                summary.Welded.AddRange(_weldedGroups);
                summary.NotWelded.AddRange(_notWelded);
                if (MeshGuidance.JointCheckAfterMeshing)
                    summary.Joints = MeshJointCheck.Check(_model.Mesh, new HashSet<string>(meshed));
                _form.WriteDataToOutput("");
                foreach (string line in summary.Describe()) _form.WriteDataToOutput(line);
                LastMeshingSummary = summary;
            }
            catch (Exception ex)
            {
                // The summary only reports; the mesh is made already
                _form.WriteDataToOutput("Mesh summary failed: " + ex.Message);
            }
            finally
            {
                _weldedGroups.Clear();
                _notWelded.Clear();
            }
        }
    }
}

namespace PrePoMaxX.Features
{
    internal static class MeshGuidance
    {
        /// <summary>On in PrePoMax-X; PREPOMAXX_JOINT_CHECK=0 leaves the joint check out of the summary.</summary>
        public static bool JointCheckAfterMeshing => Environment.GetEnvironmentVariable("PREPOMAXX_JOINT_CHECK") != "0";

        /// <summary>The warnings about one mesh setup item.</summary>
        public static string[] GetWarnings(MeshSetupItem item)
        {
            List<string> warnings = new List<string>();
            if (item is GmshSetupItem gmsh && IsFullQuad(gmsh.AlgorithmRecombine) &&
                (gmsh.TransfiniteFourSided || gmsh.IsTransfiniteThreeSided || gmsh.TransfiniteSubmapped))
            {
                // Seen on the maintainer's pontoon (F003): Gmsh stops with "1D mesh cannot be divided by 2"
                warnings.Add("'" + item.Name + "': full-quad recombination together with transfinite or submapped " +
                             "faces can make the welded (connected) mesh fail in Gmsh; the touching parts are then " +
                             "meshed one by one, without shared nodes. Switch transfinite and submapped faces off " +
                             "to weld a full-quad mesh, or use the simple recombination.");
            }
            return warnings.ToArray();
        }
        /// <summary>
        /// Elements per square of the maximum element size, by mesh type. Measured on the maintainer's pontoon (2236
        /// shell parts, F003): default quad-dominant Gmsh 2.36, simple recombination with transfinite faces 1.98,
        /// full-quad 3.23 (the mesher refines below the maximum size near edges, small parts and curvature).
        /// Triangles: twice the quads, not measured.
        /// </summary>
        public static double ElementsPerSquare(IEnumerable<MeshSetupItem> mesherItems)
        {
            bool fullQuad = false, quads = false;
            foreach (MeshSetupItem item in mesherItems)
            {
                if (item is GmshSetupItem gmsh && gmsh.AlgorithmRecombine != GmshAlgorithmRecombineEnum.None)
                {
                    quads = true;
                    fullQuad |= IsFullQuad(gmsh.AlgorithmRecombine);
                }
                else if (item is TransfiniteMesh || (item is NetgenMesh netgen && netgen.QuadDominated)) quads = true;
            }
            return fullQuad ? 3.2 : quads ? 2.2 : 4.4;
        }
        static bool IsFullQuad(GmshAlgorithmRecombineEnum algorithm) =>
            algorithm == GmshAlgorithmRecombineEnum.SimpleFullQuad || algorithm == GmshAlgorithmRecombineEnum.BlossomFullQuad;

        public static string Names(IEnumerable<string> names, int max = 6)
        {
            string[] all = names.ToArray();
            string text = string.Join(", ", all.Take(max));
            return all.Length > max ? all.Length + " parts (" + text + ", ...)" : text;
        }

        internal sealed class Preview
        {
            public List<string[]> Welded = new List<string[]>();
            public List<PrePoMax.Controller.NotWelded> NotWelded = new List<PrePoMax.Controller.NotWelded>();
            public List<PrePoMax.Controller.NotWelded> Alone = new List<PrePoMax.Controller.NotWelded>();
            public Dictionary<string, List<string>> Warnings = new Dictionary<string, List<string>>();
            public double EstimatedElements;
            public int ShellParts;
            public double Seconds, GroupSeconds;

            /// <summary>The touching parts that will not be welded.</summary>
            public string[] PartsNotWelded =>
                NotWelded.Concat(Alone).SelectMany(item => item.Parts).Distinct().ToArray();

            public string[] Describe()
            {
                List<string> lines = new List<string>();
                lines.Add("");
                lines.Add("Weld preview (" + Seconds.ToString("0.0") + " s):");
                int welded = Welded.Sum(group => group.Length);
                lines.Add("  Welded: " + welded + " part(s) in " + Welded.Count + " group(s).");
                foreach (string[] group in Welded.Take(10)) lines.Add("    " + Names(group));
                if (Welded.Count > 10) lines.Add("    ... and " + (Welded.Count - 10) + " more group(s)");
                if (NotWelded.Count + Alone.Count == 0) lines.Add("  Touching but not welded: none.");
                else
                {
                    lines.Add("  Touching but meshed one by one: " + PartsNotWelded.Length + " part(s):");
                    foreach (var item in NotWelded.Concat(Alone)) lines.Add("    " + item);
                }
                foreach (var warning in Warnings)
                    lines.Add("  Warning (" + Names(warning.Value, 3) + "): " + warning.Key);
                if (ShellParts > 0)
                    lines.Add("  Estimated elements: about " + Round(EstimatedElements) + " for " + ShellParts +
                              " shell part(s) (from area and maximum element size; expect up to about 40 % either " +
                              "way, more with local mesh sizes).");
                return lines.ToArray();
            }
            public string Message()
            {
                string text = Welded.Sum(group => group.Length) + " part(s) will be welded in " + Welded.Count + " group(s).";
                int apart = PartsNotWelded.Length;
                text += apart == 0 ? " No touching part will be meshed on its own."
                                   : " " + apart + " touching part(s) will be meshed on their own, without shared " +
                                     "nodes; they are highlighted.";
                if (Warnings.Count > 0) text += " The mesh settings have " + Warnings.Count + " warning(s).";
                if (ShellParts > 0) text += " Estimated elements: about " + Round(EstimatedElements) + ".";
                return text + " Details are in the output window.";
            }
        }

        internal sealed class Summary
        {
            public List<string[]> Welded = new List<string[]>();
            public List<PrePoMax.Controller.NotWelded> NotWelded = new List<PrePoMax.Controller.NotWelded>();
            public MeshJointCheck.Result Joints;

            public bool HasProblems => NotWelded.Count > 0 || (Joints != null && Joints.UnconnectedNodeIds.Count > 0);
            public string[] PartsNotWelded => NotWelded.SelectMany(item => item.Parts).Distinct().ToArray();

            public string[] Describe()
            {
                List<string> lines = new List<string>();
                lines.Add("Mesh summary:");
                if (Welded.Count > 0)
                    lines.Add("  Welded: " + Welded.Sum(group => group.Length) + " part(s) in " + Welded.Count +
                              " group(s).");
                if (NotWelded.Count > 0)
                {
                    lines.Add("  Touching but meshed one by one: " + PartsNotWelded.Length + " part(s):");
                    foreach (var item in NotWelded) lines.Add("    " + item);
                }
                if (Joints != null)
                {
                    foreach (string line in Joints.Describe(10)) lines.Add("  " + line);
                }
                return lines.ToArray();
            }
            public string Message()
            {
                List<string> parts = new List<string>();
                if (NotWelded.Count > 0)
                    parts.Add(PartsNotWelded.Length + " touching part(s) were meshed one by one, without shared nodes (" +
                              NotWelded[0].Reason + (NotWelded.Count > 1 ? "; ..." : "") + ").");
                if (Joints != null && Joints.UnconnectedNodeIds.Count > 0)
                    parts.Add(Joints.UnconnectedNodeIds.Count + " node(s) lie on another part without being connected " +
                              "to it; they are highlighted.");
                return string.Join(" ", parts) + " Details are in the output window (Mesh summary).";
            }
        }

        static string Round(double value)
        {
            if (value < 1000) return ((int)Math.Round(value)).ToString();
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(value)) - 1);
            return (Math.Round(value / magnitude) * magnitude).ToString("#,0");
        }
    }
}
