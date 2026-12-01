// PrePoMax-X (D071, F003): the mesh setup item form warns about settings known to defeat welding before it applies
// them; the user keeps them (OK) or goes back to the form (Cancel). Unattended, the warning is only reported.
using System.Windows.Forms;
using CaeGlobals;
using CaeMesh;
using PrePoMaxX.Features;

namespace PrePoMax.Forms
{
    partial class FrmMeshSetupItem
    {
        partial void ConfirmMeshSetupItem(MeshSetupItem meshSetupItem, ref bool proceed)
        {
            if (Modal) return;
            string[] warnings = MeshGuidance.GetWarnings(meshSetupItem);
            if (warnings.Length == 0) return;
            string text = string.Join("\n\n", warnings) + "\n\nKeep these settings?";
            if (MessageBoxes.IsNonInteractiveThread || MessageBoxes.Mode != MessageBoxModeEnum.Interactive)
            {
                MessageBoxes.ShowWarning(string.Join("\n\n", warnings));
                return;
            }
            proceed = MessageBoxes.Show(text, "Warning", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) ==
                      DialogResult.OK;
        }
    }
}
