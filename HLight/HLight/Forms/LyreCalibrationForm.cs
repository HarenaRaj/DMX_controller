using HLight.Controls;
using HLight.Models.Show;
using HLight.Services;
using MetroFramework.Forms;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Forms
{
    /// <summary>
    /// Calibration des lyres : où est « devant », courses de Pan et de Tilt, sens des canaux, lyre posée ou
    /// suspendue. Les positions de test sont envoyées tout de suite à la lyre choisie (<see cref="PoseRequested"/>) :
    /// on règle en regardant le faisceau. Rien n'est enregistré avant « Enregistrer ».
    /// </summary>
    public sealed class LyreCalibrationForm : MetroForm, IThemeable
    {
        private static readonly Font TextFont = new Font("Segoe UI", 9.5F);
        private static readonly Font NoteFont = new Font("Segoe UI", 8.5F);

        public sealed class Lyre
        {
            public string Name;
            public List<Guid> LedKeys;
            public LyreCalibrationData Calibration;
        }

        private static readonly (string Text, double Azimuth, double Elevation, string Hint)[] Poses =
        {
            ("Devant", 0, 0, "Le faisceau doit viser le public, à l'horizontale"),
            ("À droite", 90, 0, "Le faisceau doit partir à votre droite quand vous regardez la scène depuis la console"),
            ("À gauche", -90, 0, "Le faisceau doit partir à votre gauche quand vous regardez la scène depuis la console"),
            ("Vertical", 0, 90, "Le faisceau doit être dans l'axe de la base (vers le plafond pour une lyre posée)")
        };

        private readonly List<Lyre> _lyres;
        private readonly ComboBox _lyreCombo;
        private readonly NumericUpDown _panRange, _tiltRange, _panFront, _tiltVertical, _stageHeight;
        private readonly HStagePlan _plan;
        private readonly CheckBox _panReverse, _tiltReverse, _hanging;
        private readonly List<NoFocusButton> _poseButtons = new List<NoFocusButton>();
        private readonly NoFocusButton _copyButton, _saveButton, _cancelButton;
        private readonly List<Label> _texts = new List<Label>();
        private readonly List<Label> _notes = new List<Label>();
        private readonly Label _placedNote;
        private int _pose;
        private bool _loading = true;

        public LyreCalibrationForm(IEnumerable<Lyre> lyres)
        {
            Text = "Calibrer les lyres";
            Size = new Size(1170, 740);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Resizable = false;
            ShowInTaskbar = false;
            Padding = new Padding(24, 64, 24, 16);

            _lyres = lyres.Select(x => new Lyre { Name = x.Name, LedKeys = x.LedKeys, Calibration = LyreKinematics.Normalize(x.Calibration) }).ToList();

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _lyreCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, Font = TextFont };
            foreach (var lyre in _lyres) _lyreCombo.Items.Add(lyre.Name);
            _lyreCombo.SelectedIndexChanged += (s, e) => loadLyre();
            _copyButton = button("Copier vers les autres lyres", 210);
            _copyButton.Click += (s, e) => copyToOthers();
            addRow(layout, "Lyre", inline(_lyreCombo, _copyButton));

            var poses = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            for (int i = 0; i < Poses.Length; i++)
            {
                var index = i;
                var pose = button(Poses[i].Text, 100);
                pose.Margin = new Padding(0, 0, 6, 0);
                pose.Click += (s, e) =>
                {
                    _pose = index;
                    sendPose();
                    refresh();
                };
                Hints.Set(pose, Poses[i].Hint);
                _poseButtons.Add(pose);
                poses.Controls.Add(pose);
            }
            addRow(layout, "Position de test", poses);

            _panRange = number(90, 720, 0, 10);
            addRow(layout, "Course Pan", inline(_panRange, text("degrés (1,5 tour = 540°)")));
            _tiltRange = number(45, 360, 0, 5);
            addRow(layout, "Course Tilt", inline(_tiltRange, text("degrés (180° : de l'horizon devant à l'horizon derrière)")));
            _panFront = number(0, 255, 1, 0.5M);
            addRow(layout, "Pan « devant »", inline(_panFront, text("valeur DMX où la tête regarde le public")));
            _tiltVertical = number(0, 255, 1, 0.5M);
            addRow(layout, "Tilt « vertical »", inline(_tiltVertical, text("valeur DMX où le faisceau est dans l'axe de la base")));

            _panReverse = check("Pan inversé : la valeur monte vers la droite");
            addRow(layout, "", _panReverse);
            _tiltReverse = check("Tilt inversé : à « Devant », le faisceau partait vers l'arrière");
            addRow(layout, "", _tiltReverse);
            _hanging = check("Lyre suspendue (tête en bas)");
            addRow(layout, "", _hanging);

            // --- À droite : place réelle des lyres sur scène, pour « Point commun » (toutes visent le même endroit) ---
            // Empilés les uns sous les autres : rien ne se recouvre quand l'affichage est agrandi (textes sur plus de lignes)
            var right = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 420, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            var planTitle = new Label { Text = "Place sur scène (pour « Point commun »)", Font = TextFont, AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
            _texts.Add(planTitle);
            _plan = new HStagePlan { Size = new Size(400, 330), AllowLyreDrag = true, Margin = new Padding(0, 0, 0, 8) };
            _plan.LyreSelected += index => { if (index < _lyreCombo.Items.Count) _lyreCombo.SelectedIndex = index; };
            _plan.LyreMoved += (index, x, depth) => lyreMoved(index, x, depth);
            var heightLabel = new Label { Text = "Hauteur de la tête", Font = TextFont, AutoSize = true, Margin = new Padding(0, 7, 8, 0) };
            _texts.Add(heightLabel);
            _stageHeight = meters(0, 30);
            Hints.Set(_stageHeight, "Hauteur de la tête de la lyre au-dessus du sol (posée par terre : environ 0,3 m ; sur un pont à 3 m : 3)");
            _stageHeight.ValueChanged += (s, e) => valueChanged();
            var heightRow = inline(heightLabel, _stageHeight, text("m du sol"));
            heightRow.Margin = new Padding(0, 0, 0, 6);
            _placedNote = new Label { Font = NoteFont, AutoSize = true, MaximumSize = new Size(400, 0), Margin = new Padding(0, 0, 0, 10) };
            _notes.Add(_placedNote);
            var planHelp = new Label
            {
                Font = NoteFont,
                AutoSize = true,
                MaximumSize = new Size(400, 0),
                Margin = Padding.Empty,
                Text = "Le plan est vu depuis la console : le public en bas, le fond de scène en haut, un carreau = 1 m. " +
                       "Faites glisser chaque lyre à sa vraie place (en creux avec « ? » : place pas encore indiquée, " +
                       "supposée au bord de scène). Puis réglez la hauteur de sa tête.\n" +
                       "Les autres mouvements n'en ont pas besoin : seulement « Point commun », où chaque lyre calcule son angle vers le point visé."
            };
            _notes.Add(planHelp);
            right.Controls.Add(planTitle);
            right.Controls.Add(_plan);
            right.Controls.Add(heightRow);
            right.Controls.Add(_placedNote);
            right.Controls.Add(planHelp);

            foreach (var control in new Control[] { _panRange, _tiltRange, _panFront, _tiltVertical })
            {
                ((NumericUpDown)control).ValueChanged += (s, e) => valueChanged();
            }
            foreach (var control in new[] { _panReverse, _tiltReverse, _hanging }) control.CheckedChanged += (s, e) => valueChanged();

            var steps = new Label
            {
                Font = NoteFont,
                AutoSize = true,
                MaximumSize = new Size(640, 0),
                Margin = new Padding(0, 14, 0, 0),
                Text = "1. « Vertical » : réglez « Tilt vertical » jusqu'à ce que le faisceau soit dans l'axe de la base.\n" +
                       "2. « Devant » : le faisceau doit viser le public à l'horizontale. S'il part vers l'arrière, cochez « Tilt inversé » ; " +
                       "s'il vise à côté, réglez « Pan devant ». S'il monte ou descend trop, vérifiez « Course Tilt ».\n" +
                       "3. « À droite » : depuis la console, le faisceau doit partir à votre droite. Sinon, cochez « Pan inversé ». " +
                       "S'il ne va pas assez loin (ou trop), vérifiez « Course Pan ».\n" +
                       "Chaque lyre se règle à part : une lyre tournée sur son pied n'a pas le même « devant »."
            };
            _notes.Add(steps);
            layout.Controls.Add(steps, 0, layout.RowCount);
            layout.SetColumnSpan(steps, 2);
            layout.RowCount++;

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 8, 0, 0)
            };
            _saveButton = button("Enregistrer", 110);
            _saveButton.Click += (s, e) =>
            {
                DialogResult = DialogResult.OK;
                Close();
            };
            _cancelButton = button("Annuler", 100);
            _cancelButton.Click += (s, e) => Close();
            buttons.Controls.Add(_saveButton);
            buttons.Controls.Add(_cancelButton);

            Controls.Add(layout);
            Controls.Add(right);
            Controls.Add(buttons);

            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    Close();
                }
            };

            ThemeManager.Apply(this);
            if (_lyres.Count > 0) _lyreCombo.SelectedIndex = 0;
            _loading = false;
            Shown += (s, e) => sendPose();
        }

        /// <summary>Position de test à envoyer : LED de la lyre, sa calibration en cours, direction (degrés).</summary>
        public event Action<IReadOnlyList<Guid>, LyreCalibrationData, double, double> PoseRequested;

        /// <summary>Calibration de chaque lyre (après « Enregistrer »).</summary>
        public IReadOnlyList<Lyre> Result => _lyres;

        private Lyre current => _lyreCombo.SelectedIndex >= 0 ? _lyres[_lyreCombo.SelectedIndex] : null;

        public void ApplyTheme()
        {
            // Appelé une première fois par le constructeur de MetroForm, avant les contrôles
            if (_saveButton == null) return;
            var palette = ThemeManager.Palette;
            foreach (var label in _texts) label.ForeColor = palette.Text;
            foreach (var label in _notes) label.ForeColor = palette.MutedText;
            foreach (var check in new[] { _panReverse, _tiltReverse, _hanging }) check.ForeColor = palette.Text;
            styleButton(_copyButton, false);
            styleButton(_saveButton, true);
            styleButton(_cancelButton, false);
            refresh();
        }

        private void loadLyre()
        {
            var lyre = current;
            if (lyre == null) return;
            var wasLoading = _loading;
            _loading = true;
            var c = lyre.Calibration;
            _panRange.Value = (decimal)c.PanRange;
            _tiltRange.Value = (decimal)c.TiltRange;
            _panFront.Value = (decimal)Math.Round(c.PanFront, 1);
            _tiltVertical.Value = (decimal)Math.Round(c.TiltVertical, 1);
            _panReverse.Checked = c.PanReverse;
            _tiltReverse.Checked = c.TiltReverse;
            _hanging.Checked = c.Hanging;
            // Pas encore placée : hauteur d'une lyre posée par terre
            _stageHeight.Value = clampTo(_stageHeight, c.Placed || c.StageHeight > 0 ? c.StageHeight : 0.3);
            _loading = wasLoading;
            if (!_loading) sendPose();
            refresh();
        }

        private static decimal clampTo(NumericUpDown number, double value)
        {
            return Math.Max(number.Minimum, Math.Min(number.Maximum, (decimal)Math.Round(value, 1)));
        }

        private NumericUpDown meters(int min, int max)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = 1, Increment = 0.5M, Width = 62, Font = TextFont };
        }

        private void valueChanged()
        {
            if (_loading || current == null) return;
            current.Calibration = new LyreCalibrationData
            {
                // La place (gauche / droite, profondeur) se règle sur le plan
                Placed = current.Calibration.Placed,
                StageX = current.Calibration.StageX,
                StageDepth = current.Calibration.StageDepth,
                StageHeight = (double)_stageHeight.Value,
                PanRange = (double)_panRange.Value,
                TiltRange = (double)_tiltRange.Value,
                PanFront = (double)_panFront.Value,
                TiltVertical = (double)_tiltVertical.Value,
                PanReverse = _panReverse.Checked,
                TiltReverse = _tiltReverse.Checked,
                Hanging = _hanging.Checked
            };
            // On voit tout de suite l'effet du réglage sur le faisceau
            sendPose();
            refresh();
        }

        private void sendPose()
        {
            var lyre = current;
            if (lyre == null) return;
            var pose = Poses[_pose];
            PoseRequested?.Invoke(lyre.LedKeys, lyre.Calibration, pose.Azimuth, pose.Elevation);
        }

        private void copyToOthers()
        {
            var lyre = current;
            if (lyre == null) return;
            foreach (var other in _lyres.Where(x => x != lyre))
            {
                // Chaque lyre garde sa place sur scène
                var copy = lyre.Calibration.Clone();
                copy.Placed = other.Calibration.Placed;
                copy.StageX = other.Calibration.StageX;
                copy.StageDepth = other.Calibration.StageDepth;
                copy.StageHeight = other.Calibration.StageHeight;
                other.Calibration = copy;
            }
            StatusNotifier.Show($"Calibration de {lyre.Name} copiée vers les {_lyres.Count - 1} autre(s) lyre(s), sauf leur place sur scène");
        }

        private void refresh()
        {
            if (_saveButton == null) return;
            for (int i = 0; i < _poseButtons.Count; i++) styleButton(_poseButtons[i], i == _pose);
            _copyButton.Enabled = _lyres.Count > 1;
            var lyre = current;
            if (lyre != null)
            {
                var c = lyre.Calibration;
                _placedNote.Text = c.Placed
                    ? $"{lyre.Name} : {MovementGenerator.PlaceText(c.StageX, c.StageDepth)}, tête à {c.StageHeight:0.#} m du sol."
                    : $"{lyre.Name} : place pas encore indiquée ; faites-la glisser sur le plan.";
            }
            refreshPlan();
        }

        /// <summary>Plan : toutes les lyres (place indiquée, sinon supposée), celle en réglage entourée.</summary>
        private void refreshPlan()
        {
            if (_plan == null) return;
            var items = new List<HStagePlan.Lyre>();
            for (int i = 0; i < _lyres.Count; i++)
            {
                MovementGenerator.StagePosition(_lyres[i].Calibration, i, _lyres.Count, out var x, out var depth, out _);
                items.Add(new HStagePlan.Lyre
                {
                    Name = _lyres[i].Name,
                    Color = HDmxMonitorGrid.LedColor(i),
                    X = x,
                    Depth = depth,
                    Known = _lyres[i].Calibration.Placed
                });
            }
            _plan.SetLyres(items, _lyreCombo.SelectedIndex);
        }

        /// <summary>Lyre déplacée sur le plan : sa place est indiquée (elle devient la lyre en réglage).</summary>
        private void lyreMoved(int index, double x, double depth)
        {
            if (index < 0 || index >= _lyres.Count) return;
            var calibration = _lyres[index].Calibration.Clone();
            if (!calibration.Placed && calibration.StageHeight <= 0) calibration.StageHeight = 0.3;
            calibration.Placed = true;
            calibration.StageX = x;
            calibration.StageDepth = depth;
            _lyres[index].Calibration = calibration;
            if (_lyreCombo.SelectedIndex != index) _lyreCombo.SelectedIndex = index;
            else refresh();
        }

        private NumericUpDown number(int min, int max, int decimals, decimal increment)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = decimals, Increment = increment, Width = 80, Font = TextFont };
        }

        private CheckBox check(string text) => new CheckBox { Text = text, AutoSize = true, Font = TextFont };

        private Label text(string value)
        {
            var label = new Label { Text = value, Font = NoteFont, AutoSize = true, Margin = new Padding(6, 6, 0, 0) };
            _notes.Add(label);
            return label;
        }

        private static FlowLayoutPanel inline(params Control[] controls)
        {
            var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            foreach (var control in controls)
            {
                if (control is Button) control.Margin = new Padding(10, 0, 0, 0);
                panel.Controls.Add(control);
            }
            return panel;
        }

        private void addRow(TableLayoutPanel layout, string title, Control control)
        {
            var label = new Label { Text = title, Font = TextFont, AutoSize = true, Margin = new Padding(0, 7, 8, 0) };
            _texts.Add(label);
            control.Margin = new Padding(0, 4, 0, 4);
            layout.Controls.Add(label, 0, layout.RowCount);
            layout.Controls.Add(control, 1, layout.RowCount);
            layout.RowCount++;
        }

        private static void styleButton(Button button, bool active)
        {
            var palette = ThemeManager.Palette;
            button.BackColor = active ? ThemeManager.Accent : palette.Surface;
            button.ForeColor = active ? ThemeManager.AccentText : palette.Text;
            button.FlatAppearance.BorderColor = active ? ThemeManager.Accent : palette.Border;
        }

        private static NoFocusButton button(string text, int width)
        {
            return new NoFocusButton
            {
                Text = text,
                Size = new Size(width, 32),
                FlatStyle = FlatStyle.Flat,
                Font = TextFont,
                Cursor = Cursors.Hand,
                Margin = new Padding(8, 0, 0, 0)
            };
        }
    }
}
