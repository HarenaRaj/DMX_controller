using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Bande « Animations globales » : un bouton par ambiance enregistrée. Un clic (ou Ctrl+1 … Ctrl+0)
    /// rappelle d'un coup l'état de tous les groupes et les deux tempos ; les groupes le montrent en direct.
    /// Les groupes restent la phase de configuration, cette bande sert pendant le show.
    /// </summary>
    public class HGlobalAnimationsPanel : UserControl, IThemeable
    {
        private readonly Func<IEnumerable<HGroupControl>> _groups;
        private readonly Panel _header;
        private readonly Label _titleLabel;
        private readonly NoFocusButton _saveButton;
        private readonly Label _hintLabel;
        private readonly FlowLayoutPanel _list;
        private readonly Label _emptyLabel;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _recallItem;
        private readonly ToolStripMenuItem _renameItem;
        private readonly ToolStripMenuItem _updateItem;
        private readonly ToolStripMenuItem _leftItem;
        private readonly ToolStripMenuItem _rightItem;
        private readonly ToolStripMenuItem _deleteItem;
        private GlobalAnimationButton _menuButton;
        private TextBox _renameBox;
        private string _shownPrint;

        public HGlobalAnimationsPanel(Func<IEnumerable<HGroupControl>> groups)
        {
            _groups = groups;
            Height = 118;

            _header = new Panel { Dock = DockStyle.Top, Height = 34 };
            _titleLabel = new Label
            {
                Text = "ANIMATIONS GLOBALES",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(8, 7)
            };
            _saveButton = new NoFocusButton
            {
                Text = "+ Enregistrer l'état actuel",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Size = new Size(200, 26),
                Cursor = Cursors.Hand
            };
            _saveButton.Click += (s, e) => saveNew();
            _hintLabel = new Label
            {
                Text = "Clic : tout rappeler · Ctrl+1 … Ctrl+0 · double-clic : renommer · clic droit : mettre à jour, déplacer, supprimer",
                Font = new Font("Segoe UI", 8.5F),
                AutoSize = true
            };
            _header.Controls.Add(_titleLabel);
            _header.Controls.Add(_saveButton);
            _header.Controls.Add(_hintLabel);
            _header.Resize += (s, e) => layoutHeader();

            _list = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                WrapContents = true,
                Padding = new Padding(4, 0, 4, 4)
            };
            _emptyLabel = new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI", 9F),
                Margin = new Padding(6, 10, 6, 6),
                Text = "Aucune animation globale. Réglez les groupes (animations des couleurs et des lyres, vitesses, fondus, tempos),\n" +
                       "puis « + Enregistrer l'état actuel » : un bouton rappellera tout d'un clic."
            };

            Controls.Add(_list);
            Controls.Add(_header);

            _menu = new ContextMenuStrip();
            _recallItem = new ToolStripMenuItem("Rappeler", null, (s, e) => recall(_menuButton?.Data));
            _renameItem = new ToolStripMenuItem("Renommer", null, (s, e) => beginRename(_menuButton));
            _updateItem = new ToolStripMenuItem("Remplacer par l'état actuel", null, (s, e) => updateFromCurrent(_menuButton?.Data));
            _leftItem = new ToolStripMenuItem("Déplacer vers la gauche", null, (s, e) => move(_menuButton?.Data, -1));
            _rightItem = new ToolStripMenuItem("Déplacer vers la droite", null, (s, e) => move(_menuButton?.Data, +1));
            _deleteItem = new ToolStripMenuItem("Supprimer", null, (s, e) => delete(_menuButton?.Data));
            _menu.Items.AddRange(new ToolStripItem[]
            {
                _recallItem, _renameItem, _updateItem, new ToolStripSeparator(), _leftItem, _rightItem, new ToolStripSeparator(), _deleteItem
            });

            GlobalAnimations.WatchTempo(_groups);
            ShowStore.Current.DocumentReplaced += ShowStore_DocumentReplaced;
            ShowStore.Current.Changed += ShowStore_Changed;
            GlobalAnimations.ActiveChanged += GlobalAnimations_ActiveChanged;

            Hints.Set(_saveButton, "Nouvelle animation globale avec l'état actuel de tous les groupes :\n" +
                "animation de chaque partie (Couleurs, Lyres) avec sa vitesse, son fondu et le suivi du tempo,\n" +
                "mode des lyres, couleurs fixes des groupes sans animation, tempos Couleurs et Lyres");
            Rebuild();
        }

        /// <summary>Rappelle l'animation globale n° <paramref name="index"/> (0 = première), touche Ctrl+1 … Ctrl+0.</summary>
        public bool Recall(int index)
        {
            var all = GlobalAnimations.All;
            if (index < 0 || index >= all.Count) return false;
            recall(all[index]);
            return true;
        }

        /// <summary>Boutons refaits depuis le show (ouverture, Annuler, ajout, suppression...).</summary>
        public void Rebuild()
        {
            cancelRename();
            _shownPrint = fingerprint();
            _list.SuspendLayout();
            foreach (var old in _list.Controls.OfType<GlobalAnimationButton>().ToList())
            {
                _list.Controls.Remove(old);
                old.Dispose();
            }
            _list.Controls.Clear();
            var all = GlobalAnimations.All;
            for (int i = 0; i < all.Count; i++)
            {
                var button = new GlobalAnimationButton(all[i])
                {
                    ShortcutText = i < KeyboardShortcuts.GlobalAnimationKeys.Length
                        ? "Ctrl+" + KeyboardShortcuts.KeyName(KeyboardShortcuts.GlobalAnimationKeys[i])
                        : null,
                    Margin = new Padding(4)
                };
                // Le bouton rend lui-même le focus à la fenêtre (sauf pendant « Renommer »)
                FocusManager.HandlesOwnFocus(button);
                button.MouseUp += Button_MouseUp;
                button.DoubleClick += (s, e) => beginRename((GlobalAnimationButton)s);
                Hints.Set(button, describe(all[i]));
                _list.Controls.Add(button);
            }
            if (all.Count == 0) _list.Controls.Add(_emptyLabel);
            updateActive();
            _list.ResumeLayout();
        }

        private void Button_MouseUp(object sender, MouseEventArgs e)
        {
            var button = (GlobalAnimationButton)sender;
            // 2e clic d'un double-clic : le champ « Renommer » vient de s'ouvrir, il garde le focus
            if (_renameBox != null) return;
            if (e.Button == MouseButtons.Left && button.ClientRectangle.Contains(e.Location))
            {
                recall(button.Data);
                FocusManager.ClearFocus(this);
            }
            else if (e.Button == MouseButtons.Right)
            {
                _menuButton = button;
                var index = GlobalAnimations.All.ToList().IndexOf(button.Data);
                _leftItem.Enabled = index > 0;
                _rightItem.Enabled = index >= 0 && index < GlobalAnimations.All.Count - 1;
                _menu.Show(button, e.Location);
            }
        }

        private void recall(GlobalAnimationData data)
        {
            if (data == null) return;
            GlobalAnimations.Recall(data, _groups());
        }

        private void saveNew()
        {
            var groups = _groups().ToList();
            if (groups.Count == 0)
            {
                StatusNotifier.Show("Aucun groupe : créez des groupes et réglez leurs animations avant d'enregistrer", isError: true);
                return;
            }
            var data = GlobalAnimations.Add(groups);
            StatusNotifier.Show($"Animation globale « {data.Name} » enregistrée · double-clic pour la renommer");
        }

        private void updateFromCurrent(GlobalAnimationData data)
        {
            if (data == null) return;
            GlobalAnimations.Update(data.Key, _groups());
            StatusNotifier.Show($"Animation globale « {data.Name} » : remplacée par l'état actuel");
        }

        private void move(GlobalAnimationData data, int delta)
        {
            if (data != null) GlobalAnimations.Move(data.Key, delta);
        }

        private void delete(GlobalAnimationData data)
        {
            if (data == null) return;
            if (!UserPrompts.ConfirmDelete(FindForm(), $"Supprimer l'animation globale « {data.Name} » ?")) return;
            GlobalAnimations.Delete(data.Key);
            StatusNotifier.Show($"Animation globale « {data.Name} » supprimée");
        }

        // --- Renommer sur place : Entrée valide, Échap annule ---

        private void beginRename(GlobalAnimationButton button)
        {
            if (button == null || button.IsDisposed) return;
            cancelRename();
            var palette = ThemeManager.Palette;
            _renameBox = new TextBox
            {
                Text = button.Data.Name,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = palette.Input,
                ForeColor = palette.Text,
                Width = button.Width - 12,
                Location = new Point(6, 6),
                Tag = button
            };
            _renameBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    commitRename();
                    e.Handled = e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    cancelRename();
                    e.Handled = e.SuppressKeyPress = true;
                }
            };
            _renameBox.LostFocus += (s, e) => commitRename();
            button.Controls.Add(_renameBox);
            _renameBox.Focus();
            _renameBox.SelectAll();
        }

        private void commitRename()
        {
            var box = _renameBox;
            if (box == null) return;
            _renameBox = null;
            var button = (GlobalAnimationButton)box.Tag;
            var name = box.Text;
            box.Parent?.Controls.Remove(box);
            box.Dispose();
            // Le show modifié refait les boutons : après la fin de l'événement du champ
            BeginInvoke((Action)(() => GlobalAnimations.Rename(button.Data.Key, name)));
        }

        private void cancelRename()
        {
            var box = _renameBox;
            if (box == null) return;
            _renameBox = null;
            box.Parent?.Controls.Remove(box);
            box.Dispose();
        }

        // --- Show et thème ---

        private void ShowStore_DocumentReplaced(object sender, EventArgs e)
        {
            GlobalAnimations.DocumentReplaced();
            Rebuild();
        }

        private void ShowStore_Changed(string description)
        {
            // Ajout, suppression, déplacement, nouveau nom ou contenu : boutons refaits (les autres modifications du show n'y touchent pas)
            if (_renameBox == null && fingerprint() != _shownPrint) Rebuild();
        }

        private static string fingerprint()
        {
            return string.Join("\u001f", GlobalAnimations.All.Select(x =>
                $"{x.Key}|{x.Name}|{GlobalAnimations.TempoText(x.ColorsTempo)}|{GlobalAnimations.TempoText(x.LyresTempo)}|{describe(x)}"));
        }

        private void GlobalAnimations_ActiveChanged(object sender, EventArgs e) => updateActive();

        private void updateActive()
        {
            foreach (var button in _list.Controls.OfType<GlobalAnimationButton>())
            {
                button.IsActive = GlobalAnimations.ActiveKey == button.Data.Key;
            }
        }

        private static string describe(GlobalAnimationData data)
        {
            var animated = data.Groups.SelectMany(x => x.Parts).Count(x => x.AnimationKey != null);
            return $"« {data.Name} »\n" +
                   "Ambiance active (dernière rappelée) : les changements de tempo s'y enregistrent tout seuls\n" +
                   $"Tempo Couleurs : {GlobalAnimations.TempoText(data.ColorsTempo)} · Lyres : {GlobalAnimations.TempoText(data.LyresTempo)}\n" +
                   $"{data.Groups.Count} groupe(s), {animated} animation(s) en cours\n" +
                   "Clic : rappeler · double-clic : renommer · clic droit : autres actions";
        }

        private void layoutHeader()
        {
            _saveButton.Location = new Point(_titleLabel.Right + 12, 4);
            _hintLabel.Location = new Point(_saveButton.Right + 12, 9);
        }

        public void ApplyTheme()
        {
            var palette = ThemeManager.Palette;
            BackColor = palette.Surface;
            _header.BackColor = palette.Surface;
            _list.BackColor = palette.Canvas;
            _titleLabel.ForeColor = palette.Text;
            _hintLabel.ForeColor = palette.MutedText;
            _emptyLabel.ForeColor = palette.MutedText;
            _saveButton.BackColor = ThemeManager.Accent;
            _saveButton.ForeColor = ThemeManager.AccentText;
            _saveButton.FlatAppearance.BorderColor = ThemeManager.Accent;
            layoutHeader();
            foreach (var button in _list.Controls.OfType<GlobalAnimationButton>()) button.Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ShowStore.Current.DocumentReplaced -= ShowStore_DocumentReplaced;
                ShowStore.Current.Changed -= ShowStore_Changed;
                GlobalAnimations.ActiveChanged -= GlobalAnimations_ActiveChanged;
                _menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Bouton d'une animation globale : nom, tempos Couleurs / Lyres, touche ; plein quand c'est l'active.</summary>
    public class GlobalAnimationButton : Control
    {
        private static readonly Font NameFont = new Font("Segoe UI", 10.5F, FontStyle.Bold);
        private static readonly Font InfoFont = new Font("Segoe UI", 8F);
        private bool _isActive;
        private bool _hover;
        private string _shortcutText;

        public GlobalAnimationButton(GlobalAnimationData data)
        {
            Data = data;
            Size = new Size(176, 66);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public GlobalAnimationData Data { get; }

        public bool IsActive
        {
            get => _isActive;
            set
            {
                if (_isActive == value) return;
                _isActive = value;
                Invalidate();
            }
        }

        public string ShortcutText
        {
            get => _shortcutText;
            set
            {
                _shortcutText = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = ThemeManager.Palette;
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? palette.Canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var accent = ThemeManager.Accent;
            var fill = _isActive ? accent : _hover ? palette.Hover : palette.Surface;
            var text = _isActive ? ThemeManager.AccentText : palette.Text;
            var muted = _isActive ? ThemeManager.AccentText : palette.MutedText;
            var rect = new RectangleF(1, 1, Width - 3, Height - 3);
            using (var path = rounded(rect, 6))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(_isActive ? accent : palette.Border, _isActive ? 2f : 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            var nameBounds = new Rectangle(8, 6, Width - 16, 22);
            TextRenderer.DrawText(g, Data.Name, NameFont, nameBounds, text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            // Tempos enregistrés, un par ligne (la touche à droite de la dernière)
            TextRenderer.DrawText(g, $"Couleurs : {GlobalAnimations.TempoText(Data.ColorsTempo)}", InfoFont,
                new Rectangle(8, 30, Width - 16, 14), muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, $"Lyres : {GlobalAnimations.TempoText(Data.LyresTempo)}", InfoFont,
                new Rectangle(8, 45, Width - 60, 14), muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (!string.IsNullOrEmpty(_shortcutText))
            {
                TextRenderer.DrawText(g, _shortcutText, InfoFont, new Rectangle(0, 0, Width - 8, Height - 5), muted,
                    TextFormatFlags.Right | TextFormatFlags.Bottom | TextFormatFlags.NoPadding);
            }
        }

        private static GraphicsPath rounded(RectangleF r, float radius)
        {
            var d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
