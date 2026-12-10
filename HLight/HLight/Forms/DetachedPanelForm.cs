using HLight.Services;
using MetroFramework.Forms;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace HLight.Forms
{
    /// <summary>
    /// Fenêtre qui accueille un panneau détaché de la fenêtre principale (groupes, faders et couleur).
    /// Redimensionnable, déplaçable sur un autre écran ; la fermer remet le panneau à sa place.
    /// Les raccourcis clavier restent actifs : ils sont transmis à la fenêtre principale.
    /// </summary>
    public class DetachedPanelForm : MetroForm
    {
        private readonly ControlForm _main;

        /// <summary>Fermeture par l'utilisateur : le panneau doit revenir dans la fenêtre principale.</summary>
        public event EventHandler ReattachRequested;

        /// <summary>Déplacée ou redimensionnée par l'utilisateur (position à mémoriser).</summary>
        public event EventHandler BoundsCommitted;

        /// <summary>Fermeture en cours (ne pas rappeler Close).</summary>
        public bool IsClosing { get; private set; }

        public DetachedPanelForm(ControlForm main, string title)
        {
            _main = main;
            Text = title;
            StartPosition = FormStartPosition.Manual;
            MinimizeBox = false;
            MaximizeBox = true;
            Resizable = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            MinimumSize = new Size(260, 180);
            // Bandeau de titre plus bas que la valeur par défaut de MetroForm (60 px)
            Padding = new Padding(8, 44, 8, 8);
            TextAlign = MetroFormTextAlign.Left;

            ThemeManager.Apply(this);
            ThemeManager.ThemeChanged += ThemeManager_ThemeChanged;
            FocusManager.ReleaseFocusOnClick(this);

            KeyDown += (s, e) => _main.HandleDetachedKeyDown(e);
            KeyUp += (s, e) => _main.HandleDetachedKeyUp(e);
            // Touche relâchée dans une autre fenêtre : le flash ne doit pas rester allumé
            Deactivate += (s, e) => _main.HandleDetachedDeactivate();
            ResizeEnd += (s, e) => BoundsCommitted?.Invoke(this, EventArgs.Empty);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // F1, Ctrl+Z / Ctrl+Y, Ctrl+S... : comme dans la fenêtre principale
            if (_main.HandleDetachedCmdKey(ref msg, keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;

            BoundsCommitted?.Invoke(this, EventArgs.Empty);
            // Fermeture de la fenêtre principale : le panneau s'en va avec elle, la disposition est gardée
            // (si la fermeture est annulée, la fenêtre reste ouverte telle quelle)
            if (e.CloseReason != CloseReason.FormOwnerClosing && e.CloseReason != CloseReason.ApplicationExitCall)
            {
                IsClosing = true;
                ReattachRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ThemeManager.ThemeChanged -= ThemeManager_ThemeChanged;
            base.OnFormClosed(e);
        }

        private void ThemeManager_ThemeChanged(object sender, EventArgs e)
        {
            ThemeManager.Apply(this);
        }
    }
}
