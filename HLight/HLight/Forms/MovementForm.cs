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
    /// Réglage d'un mouvement généré des lyres : forme (cercle, 8, balayages), amplitude en Pan et en Tilt,
    /// centre (glisser sur l'aperçu), durée d'un tour, pas par tour, sens, placement des lyres entre elles.
    /// Chaque réglage lève <see cref="Changed"/> : le groupe le montre en direct sur les lyres.
    /// </summary>
    public sealed class MovementForm : MetroForm, IThemeable
    {
        private static readonly Font TextFont = new Font("Segoe UI", 9.5F);
        private static readonly Font NoteFont = new Font("Segoe UI", 8.5F);
        private static readonly Font ShapeFont = new Font("Segoe UI", 9F, FontStyle.Bold);

        private readonly HMovementPreview _preview;
        private readonly HStagePlan _plan;
        private readonly Dictionary<string, NoFocusButton> _shapeButtons = new Dictionary<string, NoFocusButton>();
        private readonly TrackBar _amplitudePan, _amplitudeTilt, _azimuth, _elevation;
        private readonly Label _amplitudePanValue, _amplitudeTiltValue, _azimuthValue, _elevationValue, _stepValue, _spreadNote, _previewNote;
        private readonly NumericUpDown _cycle, _targetX, _targetDepth, _targetHeight;
        private readonly CheckBox _focus;
        private readonly Label _focusNote;
        private readonly FlowLayoutPanel _aimRow, _elevationRow, _targetRow;
        private IReadOnlyList<LyreCalibrationData> _calibrations;
        private readonly ComboBox _points, _spread, _zoomMode;
        private readonly TrackBar _zoomFrom, _zoomTo;
        private readonly Label _zoomFromValue, _zoomToValue, _zoomToText;
        private readonly CheckBox _reverse, _allLyres, _livePreview;
        private readonly TextBox _name;
        private readonly NoFocusButton _recenterButton, _calibrateButton, _saveButton, _cancelButton;
        private readonly List<Label> _texts = new List<Label>();
        private readonly List<Label> _notes = new List<Label>();
        private readonly IReadOnlyList<string> _lyres;
        private readonly int _minStepMs, _maxStepMs;
        private MovementData _movement;
        private double _lowestElevation;
        private bool _loading = true;

        /// <param name="movement">Réglages de départ.</param>
        /// <param name="cycleMs">Durée d'un tour.</param>
        /// <param name="name">Nom de l'animation (bouton).</param>
        /// <param name="lyres">Lyres du groupe, de gauche à droite (aperçu, placement des lyres).</param>
        /// <param name="canApplyToAll">« Une liste par lyre » : proposer de créer le mouvement dans chaque liste.</param>
        /// <param name="isNew">Création (sinon : modification).</param>
        public MovementForm(MovementData movement, int cycleMs, string name, IReadOnlyList<string> lyres,
            bool canApplyToAll, bool isNew, int minStepMs, int maxStepMs, double lowestElevation,
            IReadOnlyList<LyreCalibrationData> calibrations = null)
        {
            Text = isNew ? "Nouveau mouvement des lyres" : "Régler le mouvement";
            Size = new Size(1100, 860);
            _lowestElevation = lowestElevation;
            _calibrations = calibrations ?? new LyreCalibrationData[0];
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Resizable = false;
            ShowInTaskbar = false;
            Padding = new Padding(24, 64, 24, 16);

            _movement = MovementGenerator.Normalize(movement);
            _lyres = lyres != null && lyres.Count > 0 ? lyres : new[] { "Lyre" };
            _minStepMs = minStepMs;
            _maxStepMs = maxStepMs;

            // --- Aperçu à gauche ---
            // Empilés les uns sous les autres : rien ne se recouvre quand l'affichage est agrandi (textes sur plus de lignes)
            var left = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 360, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            _preview = new HMovementPreview { Size = new Size(340, 300), Margin = new Padding(0, 0, 0, 8) };
            _preview.AimPicked += (azimuth, elevation) => setAim(azimuth, elevation);
            _previewNote = note("Le demi-ballon que balaie le faisceau, vu du dessus : centre = vertical, bord = horizon, " +
                "en haut devant. Glisser : choisir où vise le mouvement · double-clic : devant.\n" +
                "Les points marquent les pas : la tête glisse de l'un à l'autre sans s'arrêter.");
            _previewNote.Margin = new Padding(0, 0, 0, 8);
            _previewNote.MaximumSize = new Size(340, 0);
            _calibrateButton = button("Calibrer les lyres…", 160);
            _calibrateButton.Margin = new Padding(0, 0, 0, 10);
            _calibrateButton.Click += (s, e) => CalibrateRequested?.Invoke(this, EventArgs.Empty);
            Hints.Set(_calibrateButton, "Où est « devant », courses de Pan (540°) et de Tilt, sens des canaux, lyre posée ou suspendue :\n" +
                "à régler une fois, en regardant le faisceau, pour que les formes soient justes");
            // Point commun : le plan de la scène, on fait glisser le point visé ★
            _plan = new HStagePlan { Size = new Size(340, 220), Visible = false, Margin = Padding.Empty };
            _plan.TargetMoved += (x, depth) => setTarget(x, depth);
            Hints.Set(_plan, "Point commun : faites glisser l'étoile (ou cliquez) là où les lyres doivent viser.\n" +
                "La place des lyres se règle dans « Calibrer les lyres… »");
            left.Controls.Add(_preview);
            left.Controls.Add(_previewNote);
            left.Controls.Add(_calibrateButton);
            left.Controls.Add(_plan);

            // --- Réglages à droite ---
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8, 0, 0, 0) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // 7 formes par rangée
            var shapes = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty, MaximumSize = new Size(7 * 76, 0) };
            foreach (var shape in MovementGenerator.Shapes)
            {
                var value = shape;
                var button = new NoFocusButton
                {
                    Text = MovementGenerator.ShapeSymbol(shape) + "\n" + shortShapeName(shape),
                    Font = ShapeFont,
                    FlatStyle = FlatStyle.Flat,
                    Size = new Size(70, 48),
                    Margin = new Padding(0, 0, 6, 6),
                    Cursor = Cursors.Hand
                };
                button.Click += (s, e) =>
                {
                    _movement.Shape = value;
                    if (_name.Text.Trim().Length == 0 || isDefaultName(_name.Text)) _name.Text = MovementGenerator.ShapeSymbol(value);
                    changed();
                };
                Hints.Set(button, MovementGenerator.ShapeDescription(shape));
                _shapeButtons[shape] = button;
                shapes.Controls.Add(button);
            }
            addRow(layout, "Forme", shapes);

            // Point commun : toutes les lyres visent le même point de la scène (au lieu d'une direction)
            _focus = new CheckBox { Text = "Un point de la scène : toutes les lyres visent le même endroit (le chanteur…)", Checked = _movement.Focus, AutoSize = true, Font = TextFont };
            _focus.CheckedChanged += (s, e) => { _movement.Focus = _focus.Checked; changed(); };
            addRow(layout, "Point commun", _focus);
            _targetX = meters(-50, 50, _movement.TargetX);
            _targetDepth = meters(-50, 50, _movement.TargetDepth);
            _targetHeight = meters(-10, 30, _movement.TargetHeight);
            _targetX.ValueChanged += (s, e) => { if (!_settingAim) { _movement.TargetX = (double)_targetX.Value; changed(); } };
            _targetDepth.ValueChanged += (s, e) => { if (!_settingAim) { _movement.TargetDepth = (double)_targetDepth.Value; changed(); } };
            _targetHeight.ValueChanged += (s, e) => { _movement.TargetHeight = (double)_targetHeight.Value; changed(); };
            Hints.Set(_targetX, "Mètres à droite du centre de la scène, vu de la console (négatif : à gauche)");
            Hints.Set(_targetDepth, "Mètres depuis le bord de scène vers le fond (négatif : devant la scène, dans le public)");
            Hints.Set(_targetHeight, "Hauteur du point visé au-dessus du sol (1,5 m : le buste d'une personne debout)");
            _targetRow = inline(_targetX, text("m à droite"), _targetDepth, text("m du bord"), _targetHeight, text("m du sol"));
            addRow(layout, "Point visé", _targetRow);
            _focusNote = note("");
            _focusNote.MaximumSize = new Size(500, 0);
            addRow(layout, "", _focusNote);

            _azimuth = slider(-180, 180, _movement.Azimuth, 180);
            _azimuthValue = valueLabel(100);
            _azimuth.ValueChanged += (s, e) => { if (!_settingAim) { _movement.Azimuth = _azimuth.Value; changed(); } };
            _recenterButton = button("Devant", 80);
            _recenterButton.Click += (s, e) => setAim(0, _movement.Elevation);
            _aimRow = inline(_azimuth, _azimuthValue, _recenterButton);
            addRow(layout, "Vise vers", _aimRow);

            _elevation = slider(-90, 90, _movement.Elevation, 180);
            _elevationValue = valueLabel(150);
            _elevation.ValueChanged += (s, e) => { if (!_settingAim) { _movement.Elevation = _elevation.Value; changed(); } };
            _elevationRow = inline(_elevation, _elevationValue);
            addRow(layout, "Hauteur visée", _elevationRow);

            _amplitudePan = slider(0, (int)MovementGenerator.MaxAmplitude, _movement.Width, 180);
            _amplitudePanValue = valueLabel(160);
            _amplitudePan.ValueChanged += (s, e) => { _movement.Width = _amplitudePan.Value; changed(); };
            addRow(layout, "Amplitude ↔", inline(_amplitudePan, _amplitudePanValue));

            _amplitudeTilt = slider(0, (int)MovementGenerator.MaxAmplitude, _movement.Height, 180);
            _amplitudeTiltValue = valueLabel(160);
            _amplitudeTilt.ValueChanged += (s, e) => { _movement.Height = _amplitudeTilt.Value; changed(); };
            addRow(layout, "Amplitude ↕", inline(_amplitudeTilt, _amplitudeTiltValue));

            _cycle = new NumericUpDown { DecimalPlaces = 1, Increment = 0.5M, Width = 70, Font = TextFont };
            _stepValue = valueLabel();
            _stepValue.Width = 220;
            _cycle.ValueChanged += (s, e) => changed();
            addRow(layout, "Durée d'un tour", inline(_cycle, text("s"), _stepValue));

            _points = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70, Font = TextFont };
            foreach (var count in MovementGenerator.PointChoices) _points.Items.Add(count);
            if (!MovementGenerator.PointChoices.Contains(_movement.Points)) _points.Items.Add(_movement.Points);
            _points.SelectedItem = _movement.Points;
            _points.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingPoints) return;
                // Même durée de tour : le pas change
                var seconds = _cycle.Value;
                _movement.Points = (int)_points.SelectedItem;
                updateCycleLimits();
                _cycle.Value = Math.Max(_cycle.Minimum, Math.Min(_cycle.Maximum, seconds));
                changed();
            };
            addRow(layout, "Pas par tour", inline(_points, text("plus de pas : tracé plus fin ; au tempo : un pas par temps")));

            // Zoom : ne change pas, fixe, ou qui respire (du début du tour à la mi-tour, puis retour)
            _zoomMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, Font = TextFont };
            _zoomMode.Items.AddRange(new object[] { "Ne change pas", "Fixe", "Respire" });
            _zoomMode.SelectedIndex = _movement.Zoom == null ? 0 : _movement.ZoomTo == null ? 1 : 2;
            _zoomFrom = slider(0, 100, opening(_movement.Zoom ?? 255), 80);
            _zoomTo = slider(0, 100, opening(_movement.ZoomTo ?? 0), 80);
            _zoomFromValue = valueLabel(90);
            _zoomToValue = valueLabel(90);
            _zoomToText = text("→");
            _zoomMode.SelectedIndexChanged += (s, e) => { readZoom(); changed(); };
            _zoomFrom.ValueChanged += (s, e) => { readZoom(); changed(); };
            _zoomTo.ValueChanged += (s, e) => { readZoom(); changed(); };
            Hints.Set(_zoomMode, "Zoom des lyres pendant ce mouvement :\n" +
                "Ne change pas : le zoom reste où il est · Fixe : toujours la même ouverture\n" +
                "Respire : le faisceau s'ouvre ou se resserre jusqu'à la mi-tour, puis revient");
            Hints.Set(_zoomFrom, "Ouverture du faisceau : à gauche serré (faisceau fin), à droite large");
            Hints.Set(_zoomTo, "Ouverture à mi-tour (Respire) : à gauche serré, à droite large");
            addRow(layout, "Zoom", inline(_zoomMode, _zoomFrom, _zoomFromValue, _zoomToText, _zoomTo, _zoomToValue));

            _reverse = new CheckBox { Text = "Sens inverse", Checked = _movement.Reverse, AutoSize = true, Font = TextFont };
            _reverse.CheckedChanged += (s, e) => { _movement.Reverse = _reverse.Checked; changed(); };
            addRow(layout, "Sens", _reverse);

            _spread = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Font = TextFont };
            foreach (var spread in MovementGenerator.Spreads) _spread.Items.Add(MovementGenerator.SpreadName(spread));
            _spread.SelectedIndex = Math.Max(0, Array.IndexOf(MovementGenerator.Spreads, _movement.Spread));
            _spread.SelectedIndexChanged += (s, e) => { _movement.Spread = MovementGenerator.Spreads[_spread.SelectedIndex]; changed(); };
            _spreadNote = note("");
            _spreadNote.MaximumSize = new Size(360, 0);
            if (_lyres.Count >= 2)
            {
                addRow(layout, $"{_lyres.Count} lyres", _spread);
                addRow(layout, "", _spreadNote);
            }

            _allLyres = new CheckBox
            {
                Text = $"Dans la liste de chaque lyre ({string.Join(", ", _lyres)})",
                Checked = true,
                AutoSize = true,
                Font = TextFont
            };
            _allLyres.CheckedChanged += (s, e) => changed();
            if (canApplyToAll) addRow(layout, "Créer", _allLyres);

            _name = new TextBox { Width = 160, Font = TextFont, MaxLength = 12, Text = string.IsNullOrWhiteSpace(name) ? MovementGenerator.ShapeSymbol(_movement.Shape) : name };
            addRow(layout, "Nom du bouton", inline(_name, text("court : il s'affiche sur le bouton")));

            _livePreview = new CheckBox { Text = "Voir en direct sur les lyres pendant le réglage", Checked = true, AutoSize = true, Font = TextFont };
            _livePreview.CheckedChanged += (s, e) => changed();
            addRow(layout, "Aperçu", _livePreview);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 8, 0, 0)
            };
            _saveButton = button(isNew ? "Créer" : "Enregistrer", 110);
            _saveButton.Click += (s, e) => save();
            _cancelButton = button("Annuler", 100);
            _cancelButton.Click += (s, e) => Close();
            buttons.Controls.Add(_saveButton);
            buttons.Controls.Add(_cancelButton);

            Controls.Add(layout);
            Controls.Add(left);
            Controls.Add(buttons);

            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    Close();
                }
                else if (e.KeyCode == Keys.Enter && !_points.DroppedDown && !_spread.DroppedDown && !_zoomMode.DroppedDown)
                {
                    e.Handled = e.SuppressKeyPress = true;
                    save();
                }
            };

            updateCycleLimits();
            _cycle.Value = Math.Max(_cycle.Minimum, Math.Min(_cycle.Maximum, (decimal)Math.Round(cycleMs / 1000.0, 1)));
            ThemeManager.Apply(this);
            _loading = false;
            refresh();
        }

        /// <summary>Un réglage a changé (aperçu en direct sur les lyres).</summary>
        public event EventHandler Changed;

        /// <summary>« Calibrer les lyres… » : le groupe ouvre la calibration, puis appelle <see cref="CalibrationChanged"/>.</summary>
        public event EventHandler CalibrateRequested;

        /// <summary>Calibration modifiée : zone hors d'atteinte redessinée, aperçu relancé sur les lyres.</summary>
        public void CalibrationChanged(double lowestElevation, IReadOnlyList<LyreCalibrationData> calibrations = null)
        {
            _lowestElevation = lowestElevation;
            if (calibrations != null) _calibrations = calibrations;
            refresh();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private bool _settingAim;

        /// <summary>Point visé glissé sur le plan : les cases se mettent à jour.</summary>
        private void setTarget(double x, double depth)
        {
            _movement.TargetX = x;
            _movement.TargetDepth = depth;
            _settingAim = true;
            try
            {
                _targetX.Value = Math.Max(_targetX.Minimum, Math.Min(_targetX.Maximum, (decimal)Math.Round(x, 1)));
                _targetDepth.Value = Math.Max(_targetDepth.Minimum, Math.Min(_targetDepth.Maximum, (decimal)Math.Round(depth, 1)));
            }
            finally
            {
                _settingAim = false;
            }
            changed();
        }

        private void setAim(double azimuth, double elevation)
        {
            _movement.Azimuth = MovementGenerator.wrap180(azimuth);
            _movement.Elevation = Math.Max(-90, Math.Min(90, elevation));
            _settingAim = true;
            try
            {
                _azimuth.Value = (int)Math.Round(Math.Max(_azimuth.Minimum, Math.Min(_azimuth.Maximum, _movement.Azimuth)));
                _elevation.Value = (int)Math.Round(Math.Max(_elevation.Minimum, Math.Min(_elevation.Maximum, _movement.Elevation)));
            }
            finally
            {
                _settingAim = false;
            }
            changed();
        }

        /// <summary>Réglages actuels (copie).</summary>
        public MovementData Movement => _movement.Clone();

        /// <summary>Durée d'un tour choisie.</summary>
        public int CycleMs => (int)Math.Round(_cycle.Value * 1000);

        public string MovementName => string.IsNullOrWhiteSpace(_name.Text) ? MovementGenerator.ShapeSymbol(_movement.Shape) : _name.Text.Trim();

        public bool ApplyToAllLyres => _allLyres.Checked;

        public bool LivePreview => _livePreview.Checked;

        /// <summary>Où en sont les lyres qui jouent l'aperçu (en tours) : l'aperçu se cale dessus ; null : sa propre horloge.</summary>
        public Func<double?> LiveTimeline
        {
            set => _preview.TimelineSource = value;
        }

        public void ApplyTheme()
        {
            // Appelé une première fois par le constructeur de MetroForm, avant les contrôles
            if (_saveButton == null) return;
            var palette = ThemeManager.Palette;
            foreach (var label in _texts) label.ForeColor = palette.Text;
            foreach (var label in _notes) label.ForeColor = palette.MutedText;
            foreach (var check in new[] { _reverse, _allLyres, _livePreview, _focus }) check.ForeColor = palette.Text;
            foreach (var bar in new[] { _amplitudePan, _amplitudeTilt, _azimuth, _elevation, _zoomFrom, _zoomTo }) bar.BackColor = BackColor;
            styleButton(_recenterButton, false);
            styleButton(_calibrateButton, false);
            styleButton(_saveButton, true);
            styleButton(_cancelButton, false);
            refresh();
        }

        private bool _syncingPoints;

        /// <summary>Polygone : les pas par tour sont ramenés à un multiple du nombre de coins (liste mise à jour, même durée de tour).</summary>
        private void syncPoints()
        {
            var points = MovementGenerator.Normalize(_movement).Points;
            if (points == _movement.Points) return;
            var seconds = _cycle.Value;
            _movement.Points = points;
            _syncingPoints = true;
            try
            {
                if (!_points.Items.Contains(points)) _points.Items.Add(points);
                _points.SelectedItem = points;
            }
            finally
            {
                _syncingPoints = false;
            }
            updateCycleLimits();
            _cycle.Value = Math.Max(_cycle.Minimum, Math.Min(_cycle.Maximum, seconds));
        }

        private void changed()
        {
            if (_loading) return;
            syncPoints();
            refresh();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void refresh()
        {
            if (_saveButton == null) return;
            foreach (var pair in _shapeButtons) styleButton(pair.Value, pair.Key == _movement.Shape);
            // Balayage, éventail, croisement : une seule amplitude compte
            var group = MovementGenerator.IsGroupShape(_movement.Shape);
            _amplitudePan.Enabled = _movement.Shape != MovementData.SweepTilt;
            _amplitudeTilt.Enabled = _movement.Shape != MovementData.SweepPan && !group;
            _amplitudePanValue.Text = group ? $"± {_movement.Width:0}° pour les lyres du bord" : $"± {_movement.Width:0}° ({_movement.Width * 2:0}° de large)";
            // Éventail et croisement placent eux-mêmes les lyres de gauche à droite
            _spread.Enabled = !group;
            // Point commun : la direction vient du point de la scène
            _targetRow.Enabled = _movement.Focus;
            _aimRow.Enabled = !_movement.Focus;
            _elevationRow.Enabled = !_movement.Focus;
            var unplaced = Enumerable.Range(0, _lyres.Count).Count(i => i >= _calibrations.Count || _calibrations[i] == null || !_calibrations[i].Placed);
            _focusNote.Text = !_movement.Focus ? "Sinon, toutes les lyres visent dans la même direction (réglée ci-dessous)."
                : unplaced == 0 ? $"Vise {MovementGenerator.TargetText(_movement)} · la forme se fait autour de ce point (amplitude 0 : immobile)."
                : $"{unplaced} lyre(s) sans position sur scène : supposées au sol au bord de scène, {MovementGenerator.DefaultLyreSpacing:0} m d'écart. " +
                  "Indiquez leur vraie place dans « Calibrer les lyres… ».";
            _amplitudeTiltValue.Text = $"± {_movement.Height:0}° ({_movement.Height * 2:0}° de haut)";
            var aim = MovementGenerator.AimText(_movement.Azimuth, _movement.Elevation).Split(new[] { ", " }, StringSplitOptions.None);
            _azimuthValue.Text = aim[0];
            _elevationValue.Text = aim.Length > 1 ? aim[1] : "";
            _stepValue.Text = $"un pas toutes les {CycleMs / (double)_movement.Points / 1000.0:0.00} s";
            _spreadNote.Text = MovementGenerator.SpreadDescription(_movement.Spread);
            _zoomFrom.Enabled = _movement.Zoom != null;
            _zoomFromValue.Visible = _movement.Zoom != null;
            _zoomTo.Visible = _zoomToText.Visible = _zoomToValue.Visible = _zoomMode.SelectedIndex == 2;
            _zoomFromValue.Text = MovementGenerator.ZoomText(zoomOf(_zoomFrom.Value));
            _zoomToValue.Text = MovementGenerator.ZoomText(zoomOf(_zoomTo.Value));
            _preview.SetMovement(_movement, CycleMs, _lyres, _lowestElevation, _calibrations);
            refreshPlan();
        }

        /// <summary>Plan de la scène (Point commun) : les lyres à leur place et le point visé.</summary>
        private void refreshPlan()
        {
            _plan.Visible = _movement.Focus;
            if (!_movement.Focus) return;
            var items = new List<HStagePlan.Lyre>();
            for (int i = 0; i < _lyres.Count; i++)
            {
                var calibration = i < _calibrations.Count ? _calibrations[i] : null;
                MovementGenerator.StagePosition(calibration, i, _lyres.Count, out var x, out var depth, out _);
                items.Add(new HStagePlan.Lyre
                {
                    Name = _lyres[i],
                    Color = HDmxMonitorGrid.LedColor(i),
                    X = x,
                    Depth = depth,
                    Known = calibration != null && calibration.Placed
                });
            }
            _plan.SetLyres(items);
            _plan.SetTarget(true, _movement.TargetX, _movement.TargetDepth);
        }

        /// <summary>Zoom du mouvement d'après la liste et les curseurs (ouverture en %).</summary>
        private void readZoom()
        {
            var mode = _zoomMode.SelectedIndex;
            _movement.Zoom = mode == 0 ? (int?)null : zoomOf(_zoomFrom.Value);
            _movement.ZoomTo = mode == 2 ? zoomOf(_zoomTo.Value) : (int?)null;
        }

        /// <summary>Canal Zoom (255 = serré) → ouverture du faisceau en % (0 = serré, 100 = large).</summary>
        private static int opening(int zoom) => (int)Math.Round((255 - zoom) * 100 / 255.0);

        private static int zoomOf(int opening) => (int)Math.Round(255 - opening * 255 / 100.0);

        private void updateCycleLimits()
        {
            // Pas entre les limites du fader Vitesse
            _cycle.Minimum = (decimal)Math.Ceiling(_movement.Points * _minStepMs / 100.0) / 10;
            _cycle.Maximum = (decimal)Math.Floor(_movement.Points * _maxStepMs / 100.0) / 10;
        }

        private void save()
        {
            DialogResult = DialogResult.OK;
            Close();
        }

        private static string shortShapeName(string shape)
        {
            switch (shape)
            {
                case MovementData.Eight: return "Huit";
                // Le symbole (↔ / ↕) dit le sens ; l'info-bulle le nom complet
                case MovementData.SweepPan: return "Balayage";
                case MovementData.SweepTilt: return "Balayage";
                case MovementData.Circle: return "Cercle";
                case MovementData.Cross: return "Croisé";
                default: return MovementGenerator.ShapeName(shape);
            }
        }

        private static bool isDefaultName(string name) => MovementGenerator.Shapes.Any(x => MovementGenerator.ShapeSymbol(x) == name.Trim());

        private static NumericUpDown meters(int min, int max, double value)
        {
            return new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                DecimalPlaces = 1,
                Increment = 0.5M,
                Width = 62,
                Font = TextFont,
                Value = (decimal)Math.Max(min, Math.Min(max, Math.Round(value, 1)))
            };
        }

        private static TrackBar slider(int min, int max, double value, int width)
        {
            return new TrackBar
            {
                Minimum = min,
                Maximum = max,
                TickStyle = TickStyle.None,
                Width = width,
                Value = (int)Math.Round(Math.Max(min, Math.Min(max, value))),
                AutoSize = false,
                Height = 28,
                SmallChange = 1,
                LargeChange = 5
            };
        }

        private Label valueLabel(int width = 60)
        {
            var label = new Label { Font = TextFont, AutoSize = false, Width = width, Height = 24, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(6, 2, 0, 0) };
            _texts.Add(label);
            return label;
        }

        private Label text(string value)
        {
            var label = new Label { Text = value, Font = NoteFont, AutoSize = true, Margin = new Padding(6, 6, 0, 0) };
            _notes.Add(label);
            return label;
        }

        private Label note(string value)
        {
            var label = new Label { Text = value, Font = NoteFont, AutoSize = true };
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
