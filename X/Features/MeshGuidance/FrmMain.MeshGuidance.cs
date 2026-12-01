// PrePoMax-X (D071, F003): the mesh guidance commands of the window - Mesh > Weld Preview and Mesh > Check Mesh
// Joints - and the summary after meshing, shown when something was not welded.
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using CaeGlobals;
using PrePoMaxX.Features;

namespace PrePoMax
{
    public partial class FrmMain
    {
        partial void AddFeatureCommands()
        {
            ToolStripMenuItem preview = new ToolStripMenuItem { Name = "tsmiXWeldPreview", Text = "Weld Preview" };
            preview.Click += (s, e) =>
            {
                try
                {
                    SelectMultipleEntities("Parts", _controller.GetGeometryPartsWithoutSubParts(), PreviewWelding);
                }
                catch (Exception ex)
                {
                    ExceptionTools.Show(this, ex);
                }
            };
            ToolStripMenuItem check = new ToolStripMenuItem { Name = "tsmiXCheckMeshJoints", Text = "Check Mesh Joints" };
            check.Click += (s, e) => CheckMeshJoints();
            int index = tsmiMesh.DropDownItems.IndexOf(tsmiCreateMesh);
            tsmiMesh.DropDownItems.Insert(index, preview);
            tsmiMesh.DropDownItems.Insert(index + 2, new ToolStripSeparator());
            tsmiMesh.DropDownItems.Insert(index + 3, check);
        }
        private async void PreviewWelding(string[] partNames)
        {
            bool stateSet = false;
            try
            {
                if (!SetStateWorking(Globals.PreviewText))
                {
                    MessageBoxes.ShowWarning("Another task is already running.");
                    return;
                }
                stateSet = true;
                MeshGuidance.Preview preview = await Task.Run(() => _controller.PreviewConnectedMeshing(partNames));
                _controller.CurrentView = ViewGeometryModelResults.Geometry;
                _controller.ClearAllSelection();
                string[] apart = preview.PartsNotWelded;
                if (apart.Length > 0) _controller.HighlightGeometryParts(apart);
                MessageBoxes.ShowInfo(preview.Message(), "Weld Preview");
            }
            catch (Exception ex)
            {
                ExceptionTools.Show(this, ex);
            }
            finally
            {
                if (stateSet) SetStateReady(Globals.PreviewText);
            }
        }
        private async void CheckMeshJoints()
        {
            bool stateSet = false;
            try
            {
                if (_controller.Model?.Mesh == null || _controller.Model.Mesh.Parts.Count == 0)
                {
                    MessageBoxes.ShowWarning("There is no mesh to check.");
                    return;
                }
                if (!SetStateWorking("Checking..."))
                {
                    MessageBoxes.ShowWarning("Another task is already running.");
                    return;
                }
                stateSet = true;
                MeshJointCheck.Result result = await Task.Run(() => _controller.CheckMeshJoints());
                _controller.CurrentView = ViewGeometryModelResults.Model;
                _controller.ClearAllSelection();
                if (result.UnconnectedNodeCoors.Count > 0)
                    _controller.HighlightNodes(result.UnconnectedNodeCoors.ToArray());
                MessageBoxes.ShowInfo(result.UnconnectedNodeIds.Count == 0
                                      ? "All joints of the " + result.TestedParts + " shell part(s) are connected (" +
                                        result.SharedJointNodes + " shared joint node(s))."
                                      : result.UnconnectedNodeIds.Count + " node(s) lie on another part without being " +
                                        "connected to it; they are highlighted. The part pairs are listed in the output " +
                                        "window.", "Check Mesh Joints");
            }
            catch (Exception ex)
            {
                ExceptionTools.Show(this, ex);
            }
            finally
            {
                if (stateSet) SetStateReady("Checking...");
            }
        }
        partial void ConfirmCreateMesh(string[] partNames, ref bool proceed)
        {
            double seconds;
            double estimate = _controller.EstimateShellElements(partNames, out seconds);
            if (!(estimate > 0)) return;
            WriteDataToOutput("Estimated elements: about " + MeshGuidance.Round(estimate) + " (" + seconds.ToString("0.0") +
                              " s).");
            if (estimate < MeshGuidance.LargeMeshElements) return;
            string text = "The mesh is estimated at about " + MeshGuidance.Round(estimate) + " elements, more than " +
                          MeshGuidance.Round(MeshGuidance.LargeMeshElements) + ". Meshing it can take long and need much " +
                          "memory. Check the element sizes with Mesh > Weld Preview, or mesh anyway?";
            if (MessageBoxes.IsNonInteractiveThread || MessageBoxes.Mode != MessageBoxModeEnum.Interactive) return;
            proceed = MessageBoxes.Show(text, "Large mesh", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) ==
                      DialogResult.OK;
        }
        partial void ShowMeshingSummary(bool messageShown)
        {
            MeshGuidance.Summary summary = _controller.LastMeshingSummary;
            if (summary == null || !summary.HasProblems) return;
            if (summary.Joints != null && summary.Joints.UnconnectedNodeCoors.Count > 0)
                _controller.HighlightNodes(summary.Joints.UnconnectedNodeCoors.ToArray());
            if (!messageShown) MessageBoxes.ShowWarning(summary.Message());
        }
    }
}
