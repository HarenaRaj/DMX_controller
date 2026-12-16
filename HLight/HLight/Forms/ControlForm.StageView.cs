using HLight.Controls;
using HLight.Forms;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>Menu Outils : visualiseur de la scène (Ctrl+E), les projecteurs et leurs faisceaux en 3D.</summary>
    public partial class ControlForm
    {
        private StageViewForm _stageView;

        /// <summary>Ouvre le visualiseur, le ramène devant s'il est caché, le ferme s'il est déjà au premier plan.</summary>
        private void toggleStageView()
        {
            if (_stageView != null && !_stageView.IsDisposed)
            {
                if (Form.ActiveForm == _stageView)
                {
                    _stageView.Close();
                }
                else
                {
                    if (_stageView.WindowState == FormWindowState.Minimized) _stageView.WindowState = FormWindowState.Normal;
                    _stageView.Activate();
                }
                return;
            }

            // Lyre déplacée dans le visualiseur : les mouvements (« Point commun ») visent depuis sa nouvelle place
            _stageView = new StageViewForm(this, () => _dmxUniverse, () => _ledControls,
                () => HGroupControl.RegenerateAllMovements(_groupControls));
            _stageView.FormClosed += (s, e) => _stageView = null;
            _stageView.Show(this);
        }
    }
}
