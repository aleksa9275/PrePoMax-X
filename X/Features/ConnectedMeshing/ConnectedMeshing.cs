// PrePoMax-X (D071, F001): connected meshing. CAD shell parts that touch - along a shared edge, or with an edge
// lying on the face of another part (a T-junction) - are meshed together, so the mesh has the same nodes where
// they meet, without a compound part. The parts stay what they are: each gets its own mesh part, named after it,
// with its own section, material and selections; only the nodes along the joints are shared.
//
// It is the original compound route, made at mesh time and not kept: BREP_COMPOUND imprints the parts on one
// another (an OCC general fuse), the imprinted shape is meshed once, and the joint mesh is split back into the parts
// face by face. Two meshers:
// - Netgen, the parts' Netgen mesh item: the imprinted shape is meshed by Netgen with the parameters of the group
//   and the local mesh sizes of all of its parts.
// - Gmsh, the parts' Gmsh shell item or no mesher item at all (PrePoMax's default for CAD shells: a Gmsh shell mesh,
//   structured where a face allows it): the imprinted shape is imported for the meshing as a geometry part of its
//   own, meshed by the original Gmsh route - the default mesher is chosen for it as for any part - and removed again.
//   The parts' mesh items and the group's meshing parameters are given to it for the meshing, and their local mesh
//   sizes are moved onto its edges and vertices (ConnectedMeshing.MapLocalMeshSizes).
// A group goes together only where the result cannot change what the user set: one mesher for all of its parts, and
// one set of meshing parameters (none of the parts has its own, or all have equal ones). Parts without parameters of
// their own keep their own default size by Gmsh: the group's maximum is the coarsest default, and each part's default
// is given at the vertices of its edges (the finest where parts meet), so the hull of a ship is not meshed at the size
// of its smallest bracket (B028). Netgen takes the finest default for the whole group. Anything else is meshed part by part, as in PrePoMax, and the output
// says why. Touching parts that already have a mesh are meshed again with the selected parts, so a joint is never
// left half connected. PMX files keep the original types: PrePoMax opens the file with the connected mesh in it.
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
        private enum ConnectedMesher { None, Netgen, Gmsh }

        partial void MeshPartsTogether(ref string[] partNames, string batchDirectory,
                                       List<GeneratedMeshData> generatedMeshes, HashSet<string> generatedMeshPartNames,
                                       List<string> errors)
        {
            // F003: what was welded and what not, for the summary after the batch
            _weldedGroups.Clear();
            _notWelded.Clear();
            _weldNotes.Clear();
            if (!ConnectedMeshing.Enabled || _model?.Geometry?.Parts == null) return;
            List<string[]> groups;
            SuppressExplodedView();
            try
            {
                groups = GetConnectedMeshGroups(partNames, _notWelded, true);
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
                ConnectedMesher mesher = GetConnectedMesher(group[0]);
                _form.WriteDataToOutput("");
                _form.WriteDataToOutput("Connected meshing (" + mesher + "): " + string.Join(", ", group));
                foreach (string warning in GetMeshSettingWarnings(group[0], true))
                    _form.WriteDataToOutput("Warning: " + warning);
                try
                {
                    _jobRunner.ClearLastJob();
                    GeneratedMeshData generatedMesh;
                    try
                    {
                        generatedMesh = mesher == ConnectedMesher.Netgen
                                        ? MeshConnectedGroupWithNetgen(group, directory)
                                        : MeshConnectedGroupWithGmsh(group, directory, false);
                    }
                    catch (Exception ex) when (!_jobRunner.WasKilled && mesher == ConnectedMesher.Gmsh &&
                                               GetMeshSettingWarnings(group[0], true).Length > 0)
                    {
                        // B030: Gmsh refuses full-quad recombination with transfinite or submapped faces on some
                        // imprinted shapes ("1D mesh cannot be divided by 2"). The group is welded again with full-quad
                        // recombination and the faces meshed free, rather than not welded at all
                        string note = "full-quad recombination with transfinite or submapped faces failed in Gmsh (" +
                                      MeshGuidance.OneLine(ex.Message) + "); welded again with those faces meshed free";
                        _form.WriteDataToOutput("Connected meshing: " + note + ".");
                        string retryDirectory = directory + "_free";
                        Directory.CreateDirectory(retryDirectory);
                        _jobRunner.ClearLastJob();
                        generatedMesh = MeshConnectedGroupWithGmsh(group, retryDirectory, true);
                        _weldNotes.Add(MeshGuidance.Names(group) + ": " + note);
                    }
                    string duplicate = generatedMesh.Mesh.Parts.Keys.FirstOrDefault(generatedMeshPartNames.Contains);
                    if (duplicate != null)
                        throw new CaeException("The mesh part '" + duplicate + "' is generated twice.");
                    generatedMeshPartNames.UnionWith(generatedMesh.Mesh.Parts.Keys);
                    generatedMeshes.Add(generatedMesh);
                    // The parts the joint mesh covers; a part it left out is meshed on its own below
                    meshedTogether.UnionWith(generatedMesh.GeometryPartNames);
                    _weldedGroups.Add(generatedMesh.GeometryPartNames);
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
                    _notWelded.Add(new NotWelded(group, "connected meshing failed (" + ex.Message + ")"));
                }
            }
            partNames = partNames.Where(name => !meshedTogether.Contains(name)).ToArray();
        }
        /// <summary>The groups of touching parts to mesh together, each with at least two parts. The groups that touch
        /// but are meshed one by one are added to apart (and written to the output with report).</summary>
        private List<string[]> GetConnectedMeshGroups(string[] partNames, List<NotWelded> apart, bool report)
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
                if (GetConnectedMesher(part.Name) == ConnectedMesher.None) continue;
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
                string reason = GetConnectedMeshingProblem(group, out _);
                if (reason != null)
                {
                    if (report)
                        _form.WriteDataToOutput("Connected meshing: " + string.Join(", ", group) + " touch but are " +
                                                "meshed one by one: " + reason);
                    apart?.Add(new NotWelded(group, reason));
                    continue;
                }
                groups.Add(group);
            }
            return groups;
        }
        /// <summary>The mesher a part is meshed with together with others, or None when it is meshed alone.</summary>
        private ConnectedMesher GetConnectedMesher(string partName)
        {
            if (GetActiveValidMeshSetupItems<ThickenShellMesh>(partName).Length > 0) return ConnectedMesher.None;
            MeshSetupItem[] userItems = GetUserMesherSetupItems(partName);
            if (userItems.Length > 0)
            {
                if (userItems.All(item => item is NetgenMesh)) return ConnectedMesher.Netgen;
                if (userItems.All(item => item is ShellGmsh)) return ConnectedMesher.Gmsh;
                return ConnectedMesher.None;
            }
            // No mesher item: an older model meshes it by Netgen, a current one by its default, which for a CAD shell
            // is a Gmsh shell or a transfinite mesh (also Gmsh); the imprinted shape gets its own default
            if (_defaultMeshTypesDisabled) return ConnectedMesher.Netgen;
            MeshSetupItem[] items = GetActiveValidMesherSetupItems(partName);
            if (items.Length > 0 && items.All(item => item is ShellGmsh || item is TransfiniteMesh))
                return ConnectedMesher.Gmsh;
            return ConnectedMesher.None;
        }
        /// <summary>Null when the group can be meshed together with one set of parameters, which is returned.</summary>
        private string GetConnectedMeshingProblem(string[] group, out MeshingParameters parameters)
        {
            parameters = null;
            ConnectedMesher mesher = GetConnectedMesher(group[0]);
            if (group.Any(name => GetConnectedMesher(name) != mesher))
                return "they are meshed by different meshers (give them the same mesh item, or none).";
            if (mesher == ConnectedMesher.Gmsh)
            {
                string[] itemNames = GetUserMesherSetupItems(group[0]).Select(item => item.Name).OrderBy(n => n).ToArray();
                if (group.Any(name => !GetUserMesherSetupItems(name).Select(item => item.Name).OrderBy(n => n)
                                                                    .SequenceEqual(itemNames)))
                    return "they have different Gmsh mesh items (give them one item, or none).";
            }
            var noItems = new CaeGlobals.OrderedDictionary<string, MeshSetupItem>("Connected meshing");
            MeshingParameters[] own = group.Select(name => GetPartMeshingParameters(name)).ToArray();
            bool[] isDefault = group.Select((name, i) => MeshingParameters.Equals(own[i],
                                                         GetPartMeshingParameters(name, noItems))).ToArray();
            // Without parameters of their own the parts take the finest of their defaults, so no part is meshed coarser
            // than it would be alone (the defaults of a compound, from the size of the whole group, are coarser)
            if (isDefault.All(value => value)) parameters = own.OrderBy(item => item.MaxH).First().DeepCopy();
            else if (own.All(item => MeshingParameters.Equals(item, own[0]))) parameters = own[0];
            else return "their meshing parameters differ (give them equal parameters, or none).";
            //
            if (mesher == ConnectedMesher.Netgen && (parameters.IsTransfiniteThreeSided || parameters.TransfiniteFourSided))
            {
                parameters = null;
                return "transfinite faces are not meshed together by Netgen.";
            }
            return null;
        }
        /// <summary>The default meshing parameters of the group's parts, in their order, when none of them has
        /// parameters of its own; null otherwise.</summary>
        private MeshingParameters[] GetDefaultMeshingParametersOfGroup(string[] group)
        {
            var noItems = new CaeGlobals.OrderedDictionary<string, MeshSetupItem>("Connected meshing");
            MeshingParameters[] own = group.Select(name => GetPartMeshingParameters(name)).ToArray();
            for (int i = 0; i < group.Length; i++)
            {
                if (!MeshingParameters.Equals(own[i], GetPartMeshingParameters(group[i], noItems))) return null;
            }
            return own;
        }
        /// <summary>The active local mesh sizes that select something of the group's parts.</summary>
        private LocalMeshSize[] GetLocalMeshSizesOfGroup(string[] group)
        {
            HashSet<int> partIds = new HashSet<int>(group.Select(name => _model.Geometry.Parts[name].PartId));
            return _model.Geometry.MeshSetupItems.Values.OfType<LocalMeshSize>()
                         .Where(item => item.Active && item.Valid && item.CreationIds != null &&
                                        FeMesh.GetPartIdsFromGeometryIds(item.CreationIds).Any(partIds.Contains))
                         .ToArray();
        }
        /// <summary>Imprints the parts on one another into one brep file, which is returned.</summary>
        private string ImprintConnectedGroup(GeometryPart[] parts, string directory, out BoundingBox box)
        {
            string executable = RuntimePaths.Tool(Globals.NetGenMesher);
            string brepFileName = Path.Combine(directory, "connected.brep");
            box = new BoundingBox();
            string arguments = "BREP_COMPOUND";
            SuppressExplodedView(parts.Select(part => part.Name).ToArray());
            try
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    string inFileName = Path.Combine(directory, "part_" + (i + 1).ToString("D4") + ".brep");
                    File.WriteAllText(inFileName, parts[i].CADFileData);
                    arguments += " \"" + inFileName.ToUTF8() + "\"";
                    if (i == 0) box = new BoundingBox(parts[i].BoundingBox);
                    else box.IncludeBox(parts[i].BoundingBox);
                }
            }
            finally
            {
                ResumeExplodedViews(false);
            }
            arguments += " \"" + brepFileName.ToUTF8() + "\"";
            if (_jobRunner.Run("ConnectedParts", executable, arguments, directory, _form.WriteDataToOutput) != JobStatus.OK)
                throw new CaeException("the parts could not be imprinted on one another");
            return brepFileName;
        }
        private GeneratedMeshData MeshConnectedGroupWithNetgen(string[] group, string directory)
        {
            string executable = RuntimePaths.Tool(Globals.NetGenMesher);
            GeometryPart[] parts = group.Select(name => (GeometryPart)_model.Geometry.Parts[name]).ToArray();
            MeshingParameters parameters;
            string problem = GetConnectedMeshingProblem(group, out parameters);
            if (problem != null) throw new CaeException(problem);
            //
            BoundingBox box;
            string brepFileName = ImprintConnectedGroup(parts, directory, out box);
            string volFileName = Path.Combine(directory, Globals.VolFileName);
            string parametersFileName = Path.Combine(directory, Globals.MeshParametersFileName);
            string localSizesFileName = Path.Combine(directory, Globals.LocalMeshSizesFileName);
            // The sizes: the parameters of the group and the local sizes of all of its parts
            parameters.WriteToFile(parametersFileName, box.GetDiagonal(), _settings.Meshing.ParallelMeshingThreads, null);
            SuppressExplodedView(group);
            try
            {
                CreateLocalMeshSizeFile(new CompoundGeometryPart("Connected", group, group), localSizesFileName, null);
            }
            finally
            {
                ResumeExplodedViews(false);
            }
            string arguments = "BREP_MESH \"" + brepFileName.ToUTF8() + "\" \"" + volFileName + "\" \"" +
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
            return SplitConnectedMesh(mesh, parts, volFileName);
        }
        /// <summary>
        /// Meshes the imprinted shape by the original Gmsh route: it becomes a geometry part for the meshing, with the
        /// mesh items of the group's parts, and is removed again whatever happens.
        /// </summary>
        private GeneratedMeshData MeshConnectedGroupWithGmsh(string[] group, string directory, bool freeFaces)
        {
            GeometryPart[] parts = group.Select(name => (GeometryPart)_model.Geometry.Parts[name]).ToArray();
            string problem = GetConnectedMeshingProblem(group, out _);
            if (problem != null) throw new CaeException(problem);
            BoundingBox box;
            string brepFileName = ImprintConnectedGroup(parts, directory, out box);
            //
            Exception[] exceptions;
            FeMesh[] visualization = CreateVisualizationMeshes(new string[] { brepFileName }, out exceptions);
            if (exceptions[0] != null) throw new CaeException("the imprinted parts could not be read: " +
                                                              exceptions[0].Message);
            HashSet<string> partNamesBefore = new HashSet<string>(_model.Geometry.Parts.Keys);
            string[] added = _model.ImportGeometryFromBrepFile(visualization[0], brepFileName, false);
            List<string> addedItemNames = new List<string>();
            try
            {
                _model.Geometry.UpdateNodeIdElementIds();
                if (added == null || added.Length != 1 || !(_model.Geometry.Parts[added[0]] is GeometryPart joint) ||
                    joint.PartType != PartType.Shell)
                    throw new CaeException("the imprinted parts are not one shell");
                // The mesh items of the parts and the parameters of the group, for the imprinted shape
                MeshingParameters parameters;
                GetConnectedMeshingProblem(group, out parameters);
                MeshingParameters[] defaults = GetDefaultMeshingParametersOfGroup(group);
                if (defaults != null)
                {
                    parameters = parameters.DeepCopy();
                    parameters.MaxH = defaults.Max(item => item.MaxH);
                    parameters.MinH = defaults.Min(item => item.MinH);
                }
                foreach (MeshSetupItem item in GetUserMesherSetupItems(group[0]).Concat(new[] { parameters }))
                {
                    MeshSetupItem copy = item.DeepClone();
                    if (freeFaces && copy is GmshSetupItem gmsh)
                    {
                        gmsh.TransfiniteFourSided = false;
                        gmsh.TransfiniteThreeSided = TransfiniteThreeSidedEnum.No;
                        gmsh.TransfiniteSubmapped = false;
                    }
                    copy.Name = _model.Geometry.MeshSetupItems.Keys.ToArray().GetNextNumberedKey("X_Connected");
                    copy.CreationIds = new int[] { joint.PartId };
                    _model.Geometry.MeshSetupItems.Add(copy.Name, copy);
                    addedItemNames.Add(copy.Name);
                }
                // The local mesh sizes of the parts, moved onto the edges and vertices of the imprinted shape
                List<LocalMeshSize> sizes;
                SuppressExplodedView(group);
                try
                {
                    sizes = ConnectedMeshing.MapLocalMeshSizes(_model.Geometry, GetLocalMeshSizesOfGroup(group), parts,
                                                               joint);
                    // Each part's own default size at its vertices, before the user's sizes, which are given after it
                    // and so take precedence where both size a vertex
                    if (defaults != null)
                        sizes.InsertRange(0, ConnectedMeshing.MapDefaultSizes(_model.Geometry, parts,
                                                                              defaults.Select(item => item.MaxH).ToArray(),
                                                                              joint));
                }
                finally
                {
                    ResumeExplodedViews(false);
                }
                foreach (LocalMeshSize size in sizes)
                {
                    _form.WriteDataToOutput("Local mesh size " + size.Name + ": " + size.CreationIds.Length +
                                            " edges and vertices of the imprinted parts.");
                    size.Name = _model.Geometry.MeshSetupItems.Keys.ToArray().GetNextNumberedKey("X_Connected");
                    _model.Geometry.MeshSetupItems.Add(size.Name, size);
                    addedItemNames.Add(size.Name);
                }
                GeneratedMeshData generatedMesh = GenerateMesh(joint, directory);
                if (generatedMesh == null) throw new CaeException("Gmsh could not mesh the imprinted parts");
                PrepareGeneratedMesh(generatedMesh);
                // The mesh part takes the name of the first part, which keeps the rest after the split
                BasePart jointMeshPart = generatedMesh.Mesh.Parts[joint.Name];
                generatedMesh.Mesh.Parts.Remove(joint.Name);
                jointMeshPart.Name = parts[0].Name;
                generatedMesh.Mesh.Parts.Add(jointMeshPart.Name, jointMeshPart);
                return SplitConnectedMesh(generatedMesh.Mesh, parts, generatedMesh.MeshFileName);
            }
            finally
            {
                foreach (string name in addedItemNames) _model.Geometry.MeshSetupItems.Remove(name);
                string[] temporary = _model.Geometry.Parts.Keys.Where(name => !partNamesBefore.Contains(name)).ToArray();
                if (temporary.Length > 0)
                {
                    _model.Geometry.RemoveParts(temporary, out _, false);
                    _model.Geometry.UpdateNodeIdElementIds();
                }
            }
        }
        private GeneratedMeshData SplitConnectedMesh(FeMesh mesh, GeometryPart[] parts, string meshFileName)
        {
            // Give every face of the joint mesh to the part it lies on
            string[] group = parts.Select(part => part.Name).ToArray();
            string[] empty;
            SuppressExplodedView(group);
            try
            {
                empty = ConnectedMeshing.SplitByParts(mesh, _model.Geometry, parts);
            }
            finally
            {
                ResumeExplodedViews(false);
            }
            if (empty.Length > 0)
            {
                // A part lying wholly on others (imported twice, for example) is meshed on its own, as in PrePoMax
                _form.WriteDataToOutput("Connected meshing: " + empty.Length + " part(s) lie wholly on other parts and " +
                                        "are meshed on their own: " + string.Join(", ", empty.Take(20)) +
                                        (empty.Length > 20 ? ", ..." : "") + ". Check whether they were imported twice.");
                parts = parts.Where(part => !empty.Contains(part.Name)).ToArray();
                group = parts.Select(part => part.Name).ToArray();
            }
            foreach (GeometryPart part in parts)
                _form.WriteDataToOutput(part.Name + ": " + mesh.Parts[part.Name].Labels.Length + " elements");
            return new GeneratedMeshData()
            {
                GeometryPart = parts[0],
                GeometryPartNames = group,
                MeshFileName = meshFileName,
                SmoothShaded = true,
                Mesh = mesh,
                RelatedPartNames = group,
            };
        }
    }
}
