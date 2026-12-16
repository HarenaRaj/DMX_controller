using HLight.Forms;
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
        private readonly ToolStripMenuItem _fadeItem;
        private readonly ToolStripMenuItem _appendCueItem;
        private GlobalAnimationButton _menuButton;

        // Conducteur : GO / Retour, ligne en cours et suivante, avancement du fondu
        private readonly Panel _cuePanel;
        private readonly NoFocusButton _goButton;
        private readonly NoFocusButton _backButton;
        private readonly NoFocusButton _editCuesButton;
        private readonly FadeProgressBar _fadeBar;
        private readonly Label _currentTitle, _currentLabel, _nextTitle, _nextLabel;
        private readonly ContextMenuStrip _cueMenu;
        private readonly ToolStripMenuItem _gotoItem;
        private readonly Timer _fadeTimer;
        private TextBox _renameBox;
        private string _shownPrint;

        public HGlobalAnimationsPanel(Func<IEnumerable<HGroupControl>> groups)
        {
            _groups = groups;
            Height = 124;
            CueList.Attach(_groups);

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
                Text = "Clic : tout rappeler avec son fondu (Ctrl+clic : sans fondu) · Ctrl+1 … Ctrl+0 · double-clic : renommer · clic droit : fondu, conducteur, autres actions",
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

            _cuePanel = new Panel { Dock = DockStyle.Left, Width = 380 };
            _cuePanel.Paint += CuePanel_Paint;
            _goButton = new NoFocusButton
            {
                Text = "GO ▶",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 15F, FontStyle.Bold),
                Location = new Point(8, 4),
                Size = new Size(104, 50),
                Cursor = Cursors.Hand
            };
            _goButton.MouseUp += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || !_goButton.ClientRectangle.Contains(e.Location)) return;
                CueList.Go(instant: (ModifierKeys & (Keys.Shift | Keys.Control)) != 0);
            };
            _backButton = new NoFocusButton
            {
                Text = "◀",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                Location = new Point(116, 4),
                Size = new Size(36, 50),
                Cursor = Cursors.Hand
            };
            _backButton.Click += (s, e) => CueList.Back(instant: (ModifierKeys & (Keys.Shift | Keys.Control)) != 0);
            _fadeBar = new FadeProgressBar { Location = new Point(8, 57), Size = new Size(144, 4) };
            _editCuesButton = new NoFocusButton
            {
                Text = "Modifier le conducteur…",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F),
                Location = new Point(8, 64),
                Size = new Size(144, 22),
                Cursor = Cursors.Hand
            };
            _editCuesButton.Click += (s, e) => editCues();
            var titleFont = new Font("Segoe UI", 7.5F, FontStyle.Bold);
            _currentTitle = new Label { Text = "EN COURS", Font = titleFont, AutoSize = true, Location = new Point(162, 3) };
            _currentLabel = new Label { Font = new Font("Segoe UI", 10F, FontStyle.Bold), AutoSize = false, AutoEllipsis = true, Location = new Point(160, 17), Size = new Size(212, 22) };
            _nextTitle = new Label { Text = "SUIVANT", Font = titleFont, AutoSize = true, Location = new Point(162, 44) };
            _nextLabel = new Label { Font = new Font("Segoe UI", 9F), AutoSize = false, AutoEllipsis = true, Location = new Point(160, 58), Size = new Size(212, 20) };
            _cuePanel.Controls.AddRange(new Control[] { _goButton, _backButton, _fadeBar, _editCuesButton, _currentTitle, _currentLabel, _nextTitle, _nextLabel });

            _cueMenu = new ContextMenuStrip();
            _gotoItem = new ToolStripMenuItem("Aller à la ligne");
            _cueMenu.Items.AddRange(new ToolStripItem[]
            {
                new ToolStripMenuItem("Recommencer au début", null, (s, e) => CueList.Reset()),
                _gotoItem,
                new ToolStripSeparator(),
                new ToolStripMenuItem("Modifier le conducteur…", null, (s, e) => editCues())
            });
            _cueMenu.Opening += (s, e) => fillGotoMenu();
            foreach (var control in new Control[] { _cuePanel, _currentTitle, _currentLabel, _nextTitle, _nextLabel }) control.ContextMenuStrip = _cueMenu;

            Hints.Set(_goButton, $"GO (touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.CueGo)}) : ligne suivante du conducteur, avec son fondu\n" +
                "Maj+clic ou Maj+" + KeyboardShortcuts.KeyName(KeyboardShortcuts.CueGo) + " : sans fondu");
            Hints.Set(_backButton, $"Ligne précédente (touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.CueBack)})");
            Hints.Set(_editCuesButton, "Les ambiances dans l'ordre du show, avec une note et un fondu pour chaque ligne");

            _fadeTimer = new Timer { Interval = 40 };
            _fadeTimer.Tick += (s, e) =>
            {
                _fadeBar.Progress = LiveTransition.Progress;
                if (!LiveTransition.IsRunning) _fadeTimer.Stop();
            };

            Controls.Add(_list);
            Controls.Add(_cuePanel);
            Controls.Add(_header);

            _menu = new ContextMenuStrip();
            _recallItem = new ToolStripMenuItem("Rappeler", null, (s, e) => recall(_menuButton?.Data));
            _renameItem = new ToolStripMenuItem("Renommer", null, (s, e) => beginRename(_menuButton));
            _updateItem = new ToolStripMenuItem("Remplacer par l'état actuel", null, (s, e) => updateFromCurrent(_menuButton?.Data));
            _leftItem = new ToolStripMenuItem("Déplacer vers la gauche", null, (s, e) => move(_menuButton?.Data, -1));
            _rightItem = new ToolStripMenuItem("Déplacer vers la droite", null, (s, e) => move(_menuButton?.Data, +1));
            _deleteItem = new ToolStripMenuItem("Supprimer", null, (s, e) => delete(_menuButton?.Data));
            _fadeItem = new ToolStripMenuItem("Fondu");
            _fadeItem.DropDownItems.Add(new ToolStripMenuItem($"Par défaut ({LiveTransition.FadeText(LiveTransition.DefaultFadeMs)})", null,
                (s, e) => setFade(_menuButton?.Data, null)) { Tag = "default" });
            foreach (var ms in LiveTransition.PresetFadesMs)
            {
                var value = ms;
                var text = value == 0 ? "Instantané" : LiveTransition.FadeText(value);
                _fadeItem.DropDownItems.Add(new ToolStripMenuItem(text, null, (s, e) => setFade(_menuButton?.Data, value)) { Tag = value });
            }
            _appendCueItem = new ToolStripMenuItem("Ajouter à la fin du conducteur", null, (s, e) => appendCue(_menuButton?.Data));
            _menu.Items.AddRange(new ToolStripItem[]
            {
                _recallItem, _renameItem, _updateItem, _fadeItem, _appendCueItem, new ToolStripSeparator(), _leftItem, _rightItem, new ToolStripSeparator(), _deleteItem
            });

            GlobalAnimations.WatchTempo(_groups);
            ShowStore.Current.DocumentReplaced += ShowStore_DocumentReplaced;
            ShowStore.Current.Changed += ShowStore_Changed;
            GlobalAnimations.ActiveChanged += GlobalAnimations_ActiveChanged;
            CueList.Changed += CueList_Changed;
            LiveTransition.Started += LiveTransition_Started;

            // Show verrouillé : rappeler une ambiance et le conducteur restent, le reste des menus est grisé
            ShowLock.GuardMenu(_menu, "modifier les ambiances", item => item == _recallItem);
            ShowLock.GuardMenu(_cueMenu, "modifier le conducteur", item => !item.Text.StartsWith("Modifier"));

            Hints.Set(_saveButton, "Nouvelle animation globale avec l'état actuel de tous les groupes :\n" +
                "animation de chaque partie (Couleurs, Lyres) avec sa vitesse, son fondu et le suivi du tempo,\n" +
                "mode des lyres, couleurs fixes des groupes sans animation, tempos Couleurs et Lyres");
            Rebuild();
        }

        /// <summary>Rappelle l'animation globale n° <paramref name="index"/> (0 = première), touche Ctrl+1 … Ctrl+0.</summary>
        public bool Recall(int index, bool instant = false)
        {
            var all = GlobalAnimations.All;
            if (index < 0 || index >= all.Count) return false;
            recall(all[index], instant);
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
            updateCues();
        }

        private void Button_MouseUp(object sender, MouseEventArgs e)
        {
            var button = (GlobalAnimationButton)sender;
            // 2e clic d'un double-clic : le champ « Renommer » vient de s'ouvrir, il garde le focus
            if (_renameBox != null) return;
            if (e.Button == MouseButtons.Left && button.ClientRectangle.Contains(e.Location))
            {
                // Ctrl+clic : sans fondu
                recall(button.Data, instant: (ModifierKeys & Keys.Control) != 0);
                FocusManager.ClearFocus(this);
            }
            else if (e.Button == MouseButtons.Right)
            {
                _menuButton = button;
                var index = GlobalAnimations.All.ToList().IndexOf(button.Data);
                _leftItem.Enabled = index > 0;
                _rightItem.Enabled = index >= 0 && index < GlobalAnimations.All.Count - 1;
                foreach (ToolStripMenuItem item in _fadeItem.DropDownItems)
                {
                    item.Checked = button.Data.FadeMs == null ? Equals(item.Tag, "default") : Equals(item.Tag, button.Data.FadeMs.Value);
                }
                _fadeItem.Text = $"Fondu : {LiveTransition.FadeText(LiveTransition.FadeOf(button.Data.FadeMs))}";
                _menu.Show(button, e.Location);
            }
        }

        private void recall(GlobalAnimationData data, bool instant = false)
        {
            if (data == null) return;
            GlobalAnimations.Recall(data, _groups(), instant ? 0 : (int?)null);
        }

        private void setFade(GlobalAnimationData data, int? fadeMs)
        {
            if (ShowLock.Refuse("changer le fondu de l'ambiance")) return;
            if (data == null) return;
            GlobalAnimations.SetFade(data.Key, fadeMs);
            StatusNotifier.Show($"Ambiance « {data.Name} » : fondu {LiveTransition.FadeText(LiveTransition.FadeOf(fadeMs))} quand on la rappelle");
        }

        // --- Conducteur ---

        private void appendCue(GlobalAnimationData data)
        {
            if (ShowLock.Refuse("modifier le conducteur")) return;
            var cue = CueList.Append(data);
            if (cue != null) StatusNotifier.Show($"Conducteur : ligne {CueList.All.Count} « {data.Name} » ajoutée");
        }

        private void editCues()
        {
            if (ShowLock.Refuse("modifier le conducteur")) return;
            var owner = FindForm();
            using (var form = new CueListForm(CueList.All, CueList.CurrentKey))
            {
                if (form.ShowDialog(owner) != DialogResult.OK) return;
                CueList.Replace(form.Result);
                StatusNotifier.Show($"Conducteur enregistré : {form.Result.Count} ligne(s) · GO : touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.CueGo)}");
            }
            FocusManager.ClearFocus(this);
        }

        private void fillGotoMenu()
        {
            _gotoItem.DropDownItems.Clear();
            var cues = CueList.All;
            var current = CueList.CurrentIndex;
            for (int i = 0; i < cues.Count; i++)
            {
                var index = i;
                var item = new ToolStripMenuItem(CueList.Describe(cues[i]), null, (s, e) => CueList.GoTo(index))
                {
                    Checked = i == current,
                    Enabled = CueList.AmbianceOf(cues[i]) != null
                };
                _gotoItem.DropDownItems.Add(item);
            }
            _gotoItem.Enabled = cues.Count > 0;
        }

        private void CueList_Changed(object sender, EventArgs e) => updateCues();

        private void updateCues()
        {
            var cues = CueList.All;
            var current = CueList.Current;
            var next = CueList.Next;
            if (cues.Count == 0)
            {
                _currentLabel.Text = "Conducteur vide";
                _nextLabel.Text = "Modifier le conducteur… pour l'écrire";
            }
            else
            {
                _currentLabel.Text = current != null ? CueList.Describe(current) : "— (pas commencé)";
                _nextLabel.Text = next != null
                    ? $"{CueList.Describe(next)} · {LiveTransition.FadeText(CueList.FadeOf(next))}"
                    : "fin du conducteur";
            }
            _goButton.Enabled = next != null;
            _backButton.Enabled = CueList.CurrentIndex > 0;
            styleCueButtons();
        }

        private void LiveTransition_Started(object sender, EventArgs e)
        {
            _fadeBar.Progress = LiveTransition.Progress;
            if (LiveTransition.IsRunning) _fadeTimer.Start();
        }

        private void CuePanel_Paint(object sender, PaintEventArgs e)
        {
            using (var pen = new Pen(ThemeManager.Palette.Border))
            {
                e.Graphics.DrawLine(pen, _cuePanel.Width - 1, 2, _cuePanel.Width - 1, _cuePanel.Height - 4);
            }
        }

        private void styleCueButtons()
        {
            var palette = ThemeManager.Palette;
            _goButton.BackColor = _goButton.Enabled ? ThemeManager.Accent : palette.Surface;
            _goButton.ForeColor = _goButton.Enabled ? ThemeManager.AccentText : palette.MutedText;
            _goButton.FlatAppearance.BorderColor = _goButton.Enabled ? ThemeManager.Accent : palette.Border;
            foreach (var button in new[] { _backButton, _editCuesButton })
            {
                button.BackColor = palette.Surface;
                button.ForeColor = button.Enabled ? palette.Text : palette.MutedText;
                button.FlatAppearance.BorderColor = palette.Border;
            }
        }

        private void saveNew()
        {
            if (ShowLock.Refuse("enregistrer une ambiance")) return;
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
            if (ShowLock.Refuse("remplacer l'ambiance")) return;
            if (data == null) return;
            GlobalAnimations.Update(data.Key, _groups());
            StatusNotifier.Show($"Animation globale « {data.Name} » : remplacée par l'état actuel");
        }

        private void move(GlobalAnimationData data, int delta)
        {
            if (ShowLock.Refuse("déplacer l'ambiance")) return;
            if (data != null) GlobalAnimations.Move(data.Key, delta);
        }

        private void delete(GlobalAnimationData data)
        {
            if (ShowLock.Refuse("supprimer l'ambiance")) return;
            if (data == null) return;
            if (!UserPrompts.ConfirmDelete(FindForm(), $"Supprimer l'animation globale « {data.Name} » ?")) return;
            GlobalAnimations.Delete(data.Key);
            StatusNotifier.Show($"Animation globale « {data.Name} » supprimée");
        }

        // --- Renommer sur place : Entrée valide, Échap annule ---

        private void beginRename(GlobalAnimationButton button)
        {
            if (ShowLock.Refuse("renommer l'ambiance")) return;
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
            CueList.DocumentReplaced();
            Rebuild();
        }

        private void ShowStore_Changed(string description)
        {
            // Ajout, suppression, déplacement, nouveau nom ou contenu : boutons refaits (les autres modifications du show n'y touchent pas)
            if (_renameBox == null && fingerprint() != _shownPrint) Rebuild();
            // Note, ordre, ambiance renommée : textes du conducteur
            updateCues();
        }

        private static string fingerprint()
        {
            return string.Join("\u001f", GlobalAnimations.All.Select(x =>
                $"{x.Key}|{x.Name}|{GlobalAnimations.TempoText(x.ColorsTempo)}|{GlobalAnimations.TempoText(x.LyresTempo)}|{x.FadeMs}|{describe(x)}"));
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
                   $"Fondu depuis l'ambiance d'avant : {LiveTransition.FadeText(LiveTransition.FadeOf(data.FadeMs))} (Ctrl+clic : sans fondu)\n" +
                   $"{data.Groups.Count} groupe(s), {animated} animation(s) en cours\n" +
                   "Clic : rappeler · double-clic : renommer · clic droit : fondu, conducteur, autres actions";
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
            _cuePanel.BackColor = palette.Canvas;
            _currentTitle.ForeColor = _nextTitle.ForeColor = palette.MutedText;
            _currentLabel.ForeColor = palette.Text;
            _nextLabel.ForeColor = palette.Text;
            _fadeBar.BackColor = palette.Canvas;
            _fadeBar.Invalidate();
            styleCueButtons();
            _cuePanel.Invalidate();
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
                CueList.Changed -= CueList_Changed;
                LiveTransition.Started -= LiveTransition_Started;
                _fadeTimer.Dispose();
                _menu.Dispose();
                _cueMenu.Dispose();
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
            Size = new Size(176, 72);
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
            var nameBounds = new Rectangle(8, 4, Width - 16, 22);
            TextRenderer.DrawText(g, Data.Name, NameFont, nameBounds, text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            // Tempos enregistrés, un par ligne (la touche à droite de la dernière)
            TextRenderer.DrawText(g, $"Couleurs : {GlobalAnimations.TempoText(Data.ColorsTempo)}", InfoFont,
                new Rectangle(8, 27, Width - 16, 14), muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, $"Lyres : {GlobalAnimations.TempoText(Data.LyresTempo)}", InfoFont,
                new Rectangle(8, 41, Width - 16, 14), muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            var fade = LiveTransition.FadeOf(Data.FadeMs);
            TextRenderer.DrawText(g, fade > 0 ? $"Fondu : {LiveTransition.FadeText(fade)}" : "Sans fondu", InfoFont,
                new Rectangle(8, 55, Width - 60, 14), muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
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

    /// <summary>Fine barre sous GO : avancement du fondu entre ambiances (vide une fois fini).</summary>
    public class FadeProgressBar : Control
    {
        private double _progress = 1;

        public FadeProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public double Progress
        {
            get => _progress;
            set
            {
                value = Math.Max(0, Math.Min(1, value));
                if (Math.Abs(value - _progress) < 0.001) return;
                _progress = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = ThemeManager.Palette;
            e.Graphics.Clear(BackColor);
            if (_progress >= 1) return;
            using (var track = new SolidBrush(palette.Border))
            using (var bar = new SolidBrush(ThemeManager.Accent))
            {
                e.Graphics.FillRectangle(track, 0, 0, Width, Height);
                e.Graphics.FillRectangle(bar, 0, 0, (int)Math.Round(Width * _progress), Height);
            }
        }
    }
}
