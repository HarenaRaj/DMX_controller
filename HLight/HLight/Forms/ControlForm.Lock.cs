using HLight.Controls;
using HLight.Services;
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Mode Show verrouillé (<see cref="ShowLock"/>) : bouton à droite de la barre de menus et Ctrl+L.
    /// Déverrouiller demande une confirmation (un Ctrl+L par erreur en plein spectacle ne rouvre pas l'édition).
    /// Filet de sécurité : une modification du show faite pendant le verrou (action oubliée) est aussitôt annulée.
    /// </summary>
    public partial class ControlForm
    {
        private ToolStripMenuItem _lockMenuItem;
        private bool _revertingLockedChange;

        private void setupShowLock()
        {
            _lockMenuItem = new ToolStripMenuItem { Alignment = ToolStripItemAlignment.Right, Margin = new Padding(0, 0, 6, 0) };
            _lockMenuItem.Click += (s, e) => toggleShowLock();
            MenuStrip.Items.Add(_lockMenuItem);

            ShowLock.Changed += ShowLock_Changed;
            ShowStore.Current.Changed += revertChangeWhileLocked;
            FormClosed += (s, e) =>
            {
                ShowLock.Changed -= ShowLock_Changed;
                ShowStore.Current.Changed -= revertChangeWhileLocked;
            };
            updateLockUi();
        }

        private void ShowLock_Changed(object sender, EventArgs e)
        {
            if (ShowLock.IsLocked)
            {
                // Une édition en cours ne doit pas se terminer pendant le verrou
                endLedDrag();
                foreach (var part in _groupControls.SelectMany(x => x.Parts).Where(x => x.IsCapturingAnimation).ToList())
                {
                    part.CancelAnimationCapture();
                }
            }
            updateLockUi();
            updateTitle();
        }

        /// <summary>Ctrl+L ou le bouton : verrouiller tout de suite ; déverrouiller après confirmation.</summary>
        private void toggleShowLock()
        {
            if (!ShowLock.IsLocked)
            {
                ShowLock.Set(true);
                return;
            }
            var answer = MessageBox.Show(this,
                "Déverrouiller le show ?\n\nLes LED, groupes, scènes, animations et adresses pourront de nouveau être modifiés.",
                "HLight — Show verrouillé",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (answer == DialogResult.Yes) ShowLock.Set(false);
            FocusManager.ClearFocus(this);
        }

        /// <summary>Bouton : discret déverrouillé, rouge et bien visible verrouillé.</summary>
        private void updateLockUi()
        {
            if (_lockMenuItem == null) return;
            var locked = ShowLock.IsLocked;
            _lockMenuItem.Text = locked ? "🔒 SHOW VERROUILLÉ" : "🔓 Verrouiller le show";
            _lockMenuItem.Font = new Font(MenuStrip.Font, locked ? FontStyle.Bold : FontStyle.Regular);
            _lockMenuItem.BackColor = locked ? ShowLock.LockedColor : MenuStrip.BackColor;
            _lockMenuItem.ForeColor = locked ? Color.White : MenuStrip.ForeColor;
            _lockMenuItem.ToolTipText = locked
                ? "Seules les commandes live sont actives (scènes, animations, ambiances, conducteur, tempo, effets, faders).\nCliquer ou Ctrl+L pour déverrouiller (avec confirmation)."
                : "Pendant le spectacle : plus aucune modification du show (déplacer une LED, supprimer une scène, changer une adresse…),\nseulement les commandes live. Ctrl+L";
        }

        /// <summary>
        /// Filet de sécurité : une modification enregistrée pendant le verrou (par une action qui n'a pas été
        /// bloquée) est annulée juste après, avec un message.
        /// </summary>
        private void revertChangeWhileLocked(string description)
        {
            if (!ShowLock.IsLocked || _restoringUndoStep || _revertingLockedChange || _undoHistory == null) return;
            BeginInvoke((Action)(() =>
            {
                if (!ShowLock.IsLocked || !_undoHistory.CanUndo) return;
                _revertingLockedChange = true;
                try
                {
                    runUndoStep(_undoHistory.Undo);
                }
                finally
                {
                    _revertingLockedChange = false;
                }
                StatusNotifier.Show($"🔒 Show verrouillé : « {description ?? "modification"} » annulé · Ctrl+L pour déverrouiller", isError: true);
            }));
        }
    }
}
