using HLight.Models;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Renommer une animation (clic droit → Renommer…) : un champ s'ouvre sur son bouton, Entrée valide,
    /// Échap annule. Un mouvement des lyres est renommé dans la liste de chaque lyre (même lien).
    /// Les ambiances la retrouvent par sa clé : elles ne changent pas.
    /// </summary>
    public partial class HGroupControl
    {
        private TextBox _animationRenameBox;

        private ToolStripMenuItem createRenameAnimationMenuItem()
        {
            var item = new ToolStripMenuItem("Renommer…");
            item.Click += (s, e) => beginAnimationRename(_currentAnimationButton);
            return item;
        }

        private void beginAnimationRename(HAnimationButton button)
        {
            if (ShowLock.Refuse("renommer l'animation")) return;
            if (button == null || button.IsDisposed || button.Animation == null) return;
            cancelAnimationRename();
            var palette = ThemeManager.Palette;
            // Sur le groupe, à la place du bouton (un bouton étroit laisse quand même la place de taper)
            var location = PointToClient(button.PointToScreen(Point.Empty));
            var box = new TextBox
            {
                Text = button.Animation.Name,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = palette.Input,
                ForeColor = palette.Text,
                Width = Math.Max(button.Width, 150),
                Tag = button
            };
            box.Location = new Point(Math.Max(0, Math.Min(location.X, ClientSize.Width - box.Width)),
                location.Y + Math.Max(0, (button.Height - box.Height) / 2));
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    commitAnimationRename();
                    e.Handled = e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    cancelAnimationRename();
                    e.Handled = e.SuppressKeyPress = true;
                }
            };
            box.LostFocus += (s, e) => commitAnimationRename();
            _animationRenameBox = box;
            Controls.Add(box);
            box.BringToFront();
            box.Focus();
            box.SelectAll();
        }

        private void commitAnimationRename()
        {
            var box = _animationRenameBox;
            if (box == null) return;
            _animationRenameBox = null;
            var button = (HAnimationButton)box.Tag;
            var name = box.Text?.Trim();
            removeRenameBox(box);
            // Après la fin de l'événement du champ (le show modifié peut refaire les boutons)
            BeginInvoke((Action)(() => ErrorHandler.Run("Renommer l'animation", () => renameAnimation(button.Animation, name))));
        }

        private void cancelAnimationRename()
        {
            var box = _animationRenameBox;
            if (box == null) return;
            _animationRenameBox = null;
            removeRenameBox(box);
        }

        private void removeRenameBox(TextBox box)
        {
            box.Parent?.Controls.Remove(box);
            box.Dispose();
        }

        private void renameAnimation(Animation animation, string name)
        {
            if (animation == null || string.IsNullOrEmpty(name) || animation.Name == name) return;
            if (ShowLock.Refuse("renommer l'animation")) return;
            var old = animation.Name;
            var targets = renameTargets(animation);
            using (ShowStore.Current.BeginChange($"Renommer l'animation « {old} » en « {name} » (« {(_owner ?? this).Group.Name} »)"))
            {
                foreach (var target in targets)
                {
                    var part = target.Key;
                    var renamed = target.Value;
                    renamed.Name = name;
                    part._animationRepository.UpdateAnimation(renamed, null);
                    foreach (var b in part.AnimationPanel.Controls.OfType<HAnimationButton>().Where(x => x.Animation == renamed))
                    {
                        b.Name = name;
                        b.Text = name;
                    }
                    part._chipsSignature = null;
                    part.RefreshShortcuts();
                    part.refreshAnimationEditor();
                }
            }
            StatusNotifier.Show(targets.Count > 1
                ? $"Mouvement « {old} » renommé « {name} » (dans la liste de chaque lyre)"
                : $"Animation « {old} » renommée « {name} »");
        }

        /// <summary>L'animation, et pour un mouvement des lyres le même mouvement dans la liste des autres lyres.</summary>
        private List<KeyValuePair<HGroupControl, Animation>> renameTargets(Animation animation)
        {
            var targets = new List<KeyValuePair<HGroupControl, Animation>> { new KeyValuePair<HGroupControl, Animation>(this, animation) };
            var link = animation.Movement?.Link ?? Guid.Empty;
            if (link == Guid.Empty || _owner == null) return targets;
            foreach (var part in _owner._movementParts.Where(x => x != this && !x.IsDisposed && x.Animations != null))
            {
                foreach (var other in part.Animations.Where(x => x.Movement != null && x.Movement.Link == link))
                {
                    targets.Add(new KeyValuePair<HGroupControl, Animation>(part, other));
                }
            }
            return targets;
        }
    }
}
