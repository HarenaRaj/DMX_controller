using HLight.Services;
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>Touches du clavier affichées sur le groupe (numéro, scènes, animations) et info-bulles.</summary>
    public partial class HGroupControl
    {
        private HKeyBadge _keyBadge;

        /// <summary>À appeler juste après InitializeComponent (avant le branchement des clics).</summary>
        private void setupShortcuts()
        {
            _keyBadge = new HKeyBadge { Visible = false };
            Controls.Add(_keyBadge);
            _keyBadge.BringToFront();
            // Entre « Nom : » et le champ du nom, une fois la mise à l'échelle (DPI) faite
            Layout += (s, e) => placeKeyBadge();
            // Bouton OFF élargi pour afficher sa touche : colonne de droite recalée dans l'onglet
            OffButton.Text = $"OFF ({KeyboardShortcuts.KeyName(KeyboardShortcuts.GroupOff)})";
            SceneTabPage.Layout += (s, e) => layoutSceneColumn();

            Hints.Set(NameGroupText, "Nom du groupe");
            Hints.Set(AddLedButton, "Ajouter les LED sélectionnées à ce groupe\n(ou clic droit sur les LED → « Ajouter au groupe »)");
            Hints.Set(AddSceneButton, "Enregistrer l'état actuel des LED du groupe comme nouvelle scène\n(dans la page de scènes affichée)");
            Hints.Set(FlashButton, $"Maintenir : toutes les LED du groupe en blanc\nTouche {KeyboardShortcuts.KeyName(KeyboardShortcuts.GroupFlash)} (groupe sélectionné)");
            Hints.Set(OffButton, $"Éteindre le groupe sans créer de scène noire\n" +
                $"Touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.GroupOff)} : groupe sélectionné · " +
                $"Maj+{KeyboardShortcuts.KeyName(KeyboardShortcuts.GroupOff)} : tous les groupes");
            Hints.Set(DeleteGroupButton, "Supprimer le groupe (ses scènes et animations)");
            Hints.Set(PlayPauseButton, "Lecture auto des scènes de la page affichée\nVitesse : fader Vitesse du panneau Master\n" +
                "Pendant une animation : pause / reprise");
            Hints.Set(AddAnimationButton, "Nouvelle animation : cliquez ensuite les scènes dans l'ordre voulu\n(toutes pages, répétitions possibles) · « + » ou Entrée : valider");
        }

        /// <summary>
        /// Colonne Lecture / + / OFF collée au bord droit visible de l'onglet des scènes (elle dépassait),
        /// OFF sur toute la largeur de la colonne ; les pages de scènes prennent la place restante.
        /// </summary>
        private void layoutSceneColumn()
        {
            var columnWidth = Math.Max(OffButton.Height * 2, TextRenderer.MeasureText(OffButton.Text, OffButton.Font).Width + 12);
            var columnLeft = SceneTabPage.ClientSize.Width - 4 - columnWidth;
            if (columnLeft < SceneLabel.Right + 60) return;

            setBounds(PlayPauseButton, columnLeft + (columnWidth - PlayPauseButton.Width) / 2, PlayPauseButton.Top, PlayPauseButton.Width, PlayPauseButton.Height);
            setBounds(AddAnimationButton, columnLeft + (columnWidth - AddAnimationButton.Width) / 2, AddAnimationButton.Top, AddAnimationButton.Width, AddAnimationButton.Height);
            setBounds(OffButton, columnLeft, OffButton.Top, columnWidth, OffButton.Height);

            var scenesLeft = Math.Min(SceneTabControl.Left, SceneLabel.Right + 6);
            setBounds(SceneTabControl, scenesLeft, SceneTabControl.Top, columnLeft - 4 - scenesLeft, SceneTabControl.Height);
        }

        private static void setBounds(Control control, int x, int y, int width, int height)
        {
            var bounds = new Rectangle(x, y, width, height);
            if (control.Bounds != bounds) control.Bounds = bounds;
        }

        private void placeKeyBadge()
        {
            var x = Math.Max(NameGroupLabel.Right + 4, NameGroupText.Left - _keyBadge.Width - 6);
            var y = NameGroupText.Top + (NameGroupText.Height - _keyBadge.Height) / 2;
            var location = new System.Drawing.Point(x, y);
            if (_keyBadge.Location != location) _keyBadge.Location = location;
        }

        /// <summary>
        /// Met à jour les touches affichées : numéro du groupe (selon sa position), lettres des
        /// 10 premières scènes de chaque page et des 10 premières animations.
        /// </summary>
        public void RefreshShortcuts()
        {
            if (_keyBadge == null) return;

            var index = _groupControls?.IndexOf(this) ?? -1;
            var groupKey = KeyboardShortcuts.KeyName(KeyboardShortcuts.GroupKeys, index);
            _keyBadge.Text = groupKey ?? "";
            _keyBadge.Visible = groupKey != null;
            if (groupKey != null)
            {
                Hints.Set(_keyBadge, $"Touche {groupKey} : sélectionner ce groupe");
            }

            foreach (TabPage tab in SceneTabControl.TabPages)
            {
                foreach (var panel in tab.Controls.OfType<FlowLayoutPanel>())
                {
                    var buttons = panel.Controls.OfType<HSceneButton>().ToList();
                    for (int i = 0; i < buttons.Count; i++)
                    {
                        var key = KeyboardShortcuts.KeyName(KeyboardShortcuts.SceneKeys, i);
                        buttons[i].ShortcutText = key;
                        Hints.Set(buttons[i], $"Scène {buttons[i].Text}" +
                            (key != null ? $" : touche {key} (groupe sélectionné)" : "") +
                            "\nArrête l'animation, la lecture auto et les effets du groupe" +
                            "\nMaj + clic maintenu : flash" +
                            "\nClic droit : supprimer");
                    }
                }
            }

            foreach (var button in AnimationPanel.Controls.OfType<HAnimationButton>())
            {
                var key = KeyboardShortcuts.KeyName(KeyboardShortcuts.AnimationKeys, Animations?.IndexOf(button.Animation) ?? -1);
                button.ShortcutText = key;
                Hints.Set(button, $"Animation {button.Text} : lancer depuis le pas 1, vitesse et fondu par défaut" +
                    (key != null ? $"\nTouche {key} (groupe sélectionné)" : "") +
                    "\nFaders Vitesse et Fondu du Master : réglage en direct (point orange : modifié)" +
                    "\nClic droit : voir ses pas, arrêter, enregistrer comme défaut, supprimer");
            }
        }

        /// <summary>Après ajout ou suppression d'un groupe : les numéros des autres changent.</summary>
        private void refreshAllGroupShortcuts()
        {
            if (_groupControls == null) return;
            foreach (var groupControl in _groupControls)
            {
                groupControl.RefreshShortcuts();
            }
        }
    }
}
