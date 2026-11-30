// PrePoMax-X port (both builds, B028): how far a long batch has come, shown by the progress bar of the status strip.
// The original shows only a moving bar while it works; meshing or importing thousands of parts then gives no sign of
// how long is left. The controller reports the parts done of a batch (Controller.ReportProgress, a partial method the
// original leaves empty), and the bar shows the share done instead of moving, until the batch ends. The state text
// (Meshing..., Importing...) stays the original's, which the original compares with.
using System.Threading;
using System.Windows.Forms;

namespace PrePoMax
{
    public partial class Controller
    {
        partial void ReportProgress(int done, int total)
        {
            if (_form is FrmMain form) form.SetProgress(done, total);
        }
    }

    public partial class FrmMain
    {
        private int _progressPercent = -1;

        /// <summary>Shows done of total on the progress bar; a total of 0 or less returns it to the moving bar.</summary>
        public void SetProgress(int done, int total)
        {
            int percent = total > 0 ? (int)(100L * System.Math.Max(0, System.Math.Min(done, total)) / total) : -1;
            // The bar changes only when the share shown changes: thousands of parts call it once each
            if (Interlocked.Exchange(ref _progressPercent, percent) == percent) return;
            InvokeIfRequired(() =>
            {
                if (percent < 0)
                {
                    tspbProgress.Value = 0;
                    if (tspbProgress.Visible) tspbProgress.Style = ProgressBarStyle.Marquee;
                    return;
                }
                tspbProgress.Minimum = 0;
                tspbProgress.Maximum = 100;
                tspbProgress.Value = percent;
                tspbProgress.Style = ProgressBarStyle.Blocks;
            });
        }
    }
}
