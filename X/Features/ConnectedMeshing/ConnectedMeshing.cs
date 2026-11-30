// PrePoMax-X (D071, F001): connected meshing. CAD shell parts that touch - along a shared edge, or with an edge
// lying on the face of another part (a T-junction) - are meshed together, so the mesh has the same nodes where
// they meet, without a compound part. The parts stay what they are: each gets its own mesh part, named after it,
// with its own section, material and selections; only the nodes along the joints are shared.
//
// It is the original compound route, made at mesh time and not kept: BREP_COMPOUND imprints the parts on one
// another (an OCC general fuse), the imprinted shape is meshed once with Netgen, and the joint mesh is split back
// into the parts face by face. A part goes with the group only where the result cannot change what the user set:
// - Netgen is its mesher (no transfinite, structured quad, QuadWild, Gmsh or Mmg mesher; no thickened shell);
// - the parts use one set of meshing parameters: either none of them has its own (the group then takes the
//   defaults of the parts together, as a compound would) or all have equal ones. Local mesh sizes of every part
//   are kept. Anything else is meshed part by part, as in PrePoMax, and the output says why.
// Touching parts that already have a mesh are meshed again with the selected parts, so a joint is never left half
// connected. PMX files keep the original types: PrePoMax opens the file with the connected mesh in it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CaeGlobals;
using CaeJob;
using CaeMesh;
using CaeModel;
using PrePoMaxX.Features;

namespace PrePoMax
{
    public partial class Controller
    {
        partial void MeshPartsTogether(ref string[] partNames, string batchDirectory,
                                       List<GeneratedMeshData> generatedMeshes, HashSet<string> generatedMeshPartNames,
                                       List<string> errors)
        {
            if (!ConnectedMeshing.Enabled || _model?.Geometry?.Parts == null) return;
            List<string[]> groups;
            SuppressExplodedView();
            try
            {
                groups = GetConnectedMeshGroups(partNames);
            }
            finally
            {
                ResumeExplodedViews(false);
            }
            if (groups.Count == 0) return;
            //
            HashSet<string> meshedTogether = new HashSet<string>();
            for (int i = 0; i < groups.Count; i++)
            {
                string[] group = groups[i];
                string directory = Path.Combine(batchDirectory, "connected_" + i.ToString("D2"));
                Directory.CreateDirectory(directory);
                _form.WriteDataToOutput("");
                _form.WriteDataToOutput("Connected meshing: " + string.Join(", ", group));
                try
                {
                    _jobRunner.ClearLastJob();
                    GeneratedMeshData generatedMesh = MeshConnectedGroup(group, directory);
                    string duplicate = generatedMesh.Mesh.Parts.Keys.FirstOrDefault(generatedMeshPartNames.Contains);
                    if (duplicate != null)
                        throw new CaeException("The mesh part '" + duplicate + "' is generated twice.");
                    generatedMeshPartNames.UnionWith(generatedMesh.Mesh.Parts.Keys);
                    generatedMeshes.Add(generatedMesh);
                    meshedTogether.UnionWith(group);
                }
                catch (Exception ex)
                {
                    if (_jobRunner.WasKilled)
                    {
                        errors.Add("Mesh generation canceled.");
                        partNames = new string[0];
                        return;
                    }
                    // The parts are still meshed, one by one, so the failure is reported but is not an error
                    _form.WriteDataToOutput("Connected meshing failed (" + ex.Message + "); the parts " +
                                            string.Join(", ", group) + " are meshed one by one.");
                }
            }
            partNames = partNames.Where(name => !meshedTogether.Contains(name)).ToArray();
        }
        /// <summary>The groups of touching parts to mesh together, each with at least two parts.</summary>
        private List<string[]> GetConnectedMeshGroups(string[] partNames)
        {
            HashSet<string> compoundPartNames = new HashSet<string>();
            foreach (var compound in _model.Geometry.Parts.Values.OfType<CompoundGeometryPart>())
            {
                compoundPartNames.Add(compound.Name);
                compoundPartNames.UnionWith(compound.SubPartNames ?? new string[0]);
                compoundPartNames.UnionWith(compound.CreatedFromPartNames ?? new string[0]);
            }
            HashSet<string> selected = new HashSet<string>(partNames);
            // The selected parts and the parts that have a mesh already
            List<GeometryPart> candidates = new List<GeometryPart>();
            foreach (var entry in _model.Geometry.Parts)
            {
                if (!(entry.Value is GeometryPart part) || part is CompoundGeometryPart) continue;
                if (!part.IsCADPart || part.PartType != PartType.Shell || compoundPartNames.Contains(part.Name)) continue;
                bool meshed = _model.Mesh != null && _model.Mesh.Parts.ContainsKey(part.Name);
                if (!selected.Contains(part.Name) && !meshed) continue;
                if (!CanMeshConnected(part)) continue;
                candidates.Add(part);
            }
            if (candidates.Count < 2) return new List<string[]>();
            // Components of the touching graph
            int[] component = Enumerable.Range(0, candidates.Count).ToArray();
            Func<int, int> find = null;
            find = i => component[i] == i ? i : (component[i] = find(component[i]));
            ConnectedMeshing.TouchTest touch = new ConnectedMeshing.TouchTest(_model.Geometry, candidates);
            for (int i = 0; i < candidates.Count; i++)
            {
                for (int j = i + 1; j < candidates.Count; j++)
                {
                    if (find(i) != find(j) && touch.Touch(i, j)) component[find(i)] = find(j);
                }
            }
            List<string[]> groups = new List<string[]>();
            foreach (var members in Enumerable.Range(0, candidates.Count).GroupBy(find))
            {
                string[] group = members.Select(i => candidates[i].Name).ToArray();
                if (group.Length < 2 || !group.Any(selected.Contains)) continue;
                string reason = GetConnectedMeshingParametersProblem(group, out _);
                if (reason != null)
                {
                    _form.WriteDataToOutput("Connected meshing: " + string.Join(", ", group) + " touch but are meshed " +
                                            "one by one: " + reason);
                    continue;
                }
                groups.Add(group);
            }
            return groups;
        }
        private bool CanMeshConnected(GeometryPart part)
        {
            MeshSetupItem[] mesherItems = GetActiveValidMesherSetupItems(part.Name);
            if (mesherItems.Length == 0 || !mesherItems.All(item => item is NetgenMesh)) return false;
            if (GetActiveValidMeshSetupItems<ThickenShellMesh>(part.Name).Length > 0) return false;
            return true;
        }
        /// <summary>Null when the group can be meshed with one set of parameters, which is returned.</summary>
        private string GetConnectedMeshingParametersProblem(string[] group, out MeshingParameters parameters)
        {
            parameters = null;
            var noItems = new CaeGlobals.OrderedDictionary<string, MeshSetupItem>("Connected meshing");
            MeshingParameters[] own = group.Select(name => GetPartMeshingParameters(name)).ToArray();
            bool[] isDefault = group.Select((name, i) => MeshingParameters.Equals(own[i],
                                                         GetPartMeshingParameters(name, noItems))).ToArray();
            if (isDefault.All(value => value))
            {
                parameters = GetPartDefaultMeshingParameters(group);
                if (parameters == null) return "their default meshing parameters could not be found.";
                if (!_defaultMeshTypesDisabled) new NetgenMesh("Default").CopyNetgenValuesTo(parameters);
            }
            else if (own.All(item => MeshingParameters.Equals(item, own[0]))) parameters = own[0];
            else return "their meshing parameters differ (give them equal parameters, or none).";
            //
            if (parameters.IsTransfiniteThreeSided || parameters.TransfiniteFourSided)
            {
                parameters = null;
                return "transfinite faces are not meshed together.";
            }
            return null;
        }
        private GeneratedMeshData MeshConnectedGroup(string[] group, string directory)
        {
            string executable = RuntimePaths.Tool(Globals.NetGenMesher);
            GeometryPart[] parts = group.Select(name => (GeometryPart)_model.Geometry.Parts[name]).ToArray();
            MeshingParameters parameters;
            string problem = GetConnectedMeshingParametersProblem(group, out parameters);
            if (problem != null) throw new CaeException(problem);
            //
            string brepFileName = Path.Combine(directory, Globals.BrepFileName);
            string volFileName = Path.Combine(directory, Globals.VolFileName);
            string parametersFileName = Path.Combine(directory, Globals.MeshParametersFileName);
            string localSizesFileName = Path.Combine(directory, Globals.LocalMeshSizesFileName);
            BoundingBox box = new BoundingBox();
            string arguments;
            SuppressExplodedView(group);
            try
            {
                // Imprint the parts on one another
                arguments = "BREP_COMPOUND";
                for (int i = 0; i < parts.Length; i++)
                {
                    string inFileName = Path.Combine(directory, "part_" + (i + 1).ToString("D4") + ".brep");
                    File.WriteAllText(inFileName, parts[i].CADFileData);
                    arguments += " \"" + inFileName.ToUTF8() + "\"";
                    if (i == 0) box = new BoundingBox(parts[i].BoundingBox);
                    else box.IncludeBox(parts[i].BoundingBox);
                }
                arguments += " \"" + brepFileName.ToUTF8() + "\"";
                if (_jobRunner.Run("ConnectedParts", executable, arguments, directory,
                                   _form.WriteDataToOutput) != JobStatus.OK)
                    throw new CaeException("the parts could not be imprinted on one another");
                // The sizes: the parameters of the group and the local sizes of all of its parts
                parameters.WriteToFile(parametersFileName, box.GetDiagonal(),
                                       _settings.Meshing.ParallelMeshingThreads, null);
                CreateLocalMeshSizeFile(new CompoundGeometryPart("Connected", group, group), localSizesFileName, null);
            }
            finally
            {
                ResumeExplodedViews(false);
            }
            arguments = "BREP_MESH \"" + brepFileName.ToUTF8() + "\" \"" + volFileName + "\" \"" +
                        parametersFileName + "\" \"" + localSizesFileName + "\"";
            if (_jobRunner.Run(group[0], executable, arguments, directory, _form.WriteDataToOutput) != JobStatus.OK)
                throw new CaeException("Netgen could not mesh the imprinted parts");
            // Read it as one part named after the first one, as the original reads the mesh of a part
            GeometryPart joint = (GeometryPart)parts[0].DeepCopy();
            joint.CADFileData = File.ReadAllText(brepFileName);
            bool convertToSecondOrder = parameters.SecondOrder && !parameters.MidsideNodesOnGeometry;
            if (convertToSecondOrder) _form.WriteDataToOutput("Converting mesh to second order...");
            FeMesh mesh = _model.PrepareGeneratedMeshFromMeshFile(volFileName, joint, convertToSecondOrder, false, false,
                                                                  true, out _);
            // Give every face of the joint mesh to the part it lies on
            SuppressExplodedView(group);
            try
            {
                ConnectedMeshing.SplitByParts(mesh, _model.Geometry, parts);
            }
            finally
            {
                ResumeExplodedViews(false);
            }
            foreach (GeometryPart part in parts)
                _form.WriteDataToOutput(part.Name + ": " + mesh.Parts[part.Name].Labels.Length + " elements");
            //
            List<string> relatedPartNames = new List<string>(group);
            return new GeneratedMeshData()
            {
                GeometryPart = parts[0],
                GeometryPartNames = group,
                MeshFileName = volFileName,
                SmoothShaded = true,
                Mesh = mesh,
                RelatedPartNames = relatedPartNames.ToArray(),
            };
        }
    }
}
