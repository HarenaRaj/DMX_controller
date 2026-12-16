using HLight.Controls;
using HLight.Enums;
using HLight.Models;
using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Forms
{
    /// <summary>
    /// Visualiseur de la scène (menu Outils, Ctrl+E) : les projecteurs en 3D avec leurs faisceaux, pour préparer
    /// un show sans le matériel. Tout vient de l'univers DMX calculé par HLight (comme le moniteur DMX) :
    /// Grand Master, blackout, fondus, effets, lumière principale compris, interface branchée ou non.
    /// Couleur : R/V/B + Blanc + Temp. couleur ou Teinte / Saturation, intensité au Dimmer, stroboscope ;
    /// lyres : Pan / Tilt avec leur calibration (moteurs simulés), ouverture au Zoom.
    /// Place : « Placer les projecteurs » (enregistrée dans le show) ; pour une lyre, c'est aussi sa place de
    /// « Calibrer les lyres » (« Point commun »). Sans place : la disposition des LED dans l'univers
    /// (vue du dessus : en haut = fond de scène, en bas = bord de scène).
    /// Les raccourcis clavier restent actifs (transmis à la fenêtre principale).
    /// </summary>
    public sealed class StageViewForm : DetachedPanelForm
    {
        private const int RefreshMs = 40;
        // Moteurs des lyres : temps pour faire ~63 % du chemin vers la position demandée
        private const double MotorSeconds = 0.18;
        private const double ParBeamAngle = 25;
        private const double NarrowAngle = 6, WideAngle = 60;
        private const double ParHeight = 0.25, LyreHeight = 0.45;
        private const int PanelWidth = 290;

        private static readonly Font SmallFont = new Font("Segoe UI", 9F);
        private static readonly Font NoteFont = new Font("Segoe UI", 8.5F);
        private static readonly Font HeaderFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        private static readonly Font TitleFont = new Font("Segoe UI", 11F, FontStyle.Bold);

        private readonly Func<byte[]> _universe;
        private readonly Func<IEnumerable<HLedControl>> _leds;
        private readonly Action _lyresMoved;
        private readonly HStageView _view;
        private readonly ComboBox _hazeCombo;
        private readonly ComboBox _parCombo;
        private readonly CheckBox _namesCheck;
        private readonly CheckBox _placeToggle;
        private readonly Timer _timer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long _lastTickMs;
        // Direction affichée de chaque lyre (elle rejoint la direction demandée comme un moteur)
        private readonly Dictionary<HLedControl, double[]> _shownDirections = new Dictionary<HLedControl, double[]>();

        // Projecteurs de la dernière image (même ordre que dans la vue) et leur place
        private List<HLedControl> _shown = new List<HLedControl>();
        private Dictionary<HLedControl, Place> _places = new Dictionary<HLedControl, Place>();
        private Dictionary<HLedControl, Place> _layoutPlaces = new Dictionary<HLedControl, Place>();
        // Projecteur en cours de déplacement à la souris : sa place, enregistrée au relâchement
        private readonly Dictionary<HLedControl, Place> _dragged = new Dictionary<HLedControl, Place>();
        private double _stageWidth = 10, _stageDepth = 6;

        // Panneau « Placer les projecteurs »
        private readonly Panel _placePanel;
        private readonly Control _placeEditors;
        private readonly ComboBox _fixtureCombo;
        private readonly Label _kindLabel, _lockLabel;
        private readonly NumericUpDown _xNumeric, _depthNumeric, _heightNumeric, _directionNumeric, _tiltNumeric;
        private readonly Control _aimEditors;
        private readonly CheckBox _aimButton;
        private HLedControl _selected;
        private bool _loadingPanel;
        private string _comboSignature;

        public StageViewForm(ControlForm main, Func<byte[]> universe, Func<IEnumerable<HLedControl>> leds, Action lyresMoved)
            : base(main, "Visualiseur de la scène")
        {
            _universe = universe;
            _leds = leds;
            _lyresMoved = lyresMoved;
            MinimumSize = new Size(700, 460);
            Size = new Size(1280, 780);
            Location = centeredOn(main);

            _view = new HStageView { Dock = DockStyle.Fill };
            _view.FixtureClicked += index => ErrorHandler.Run("Visualiseur de la scène", () => fixtureClicked(index));
            _view.FixtureDragged += (index, x, depth, height) => ErrorHandler.Run("Visualiseur de la scène", () => fixtureDragged(index, x, depth, height));
            _view.FixtureDropped += index => ErrorHandler.Run("Visualiseur de la scène", () => fixtureDropped(index));
            _view.PointPicked += (x, depth, height) => ErrorHandler.Run("Visualiseur de la scène", () => pointPicked(x, depth, height));

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 40,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0)
            };
            toolbar.Controls.Add(button("Vue du public", 120, (s, e) => _view.SetView(HStageView.Preset.Audience)));
            toolbar.Controls.Add(button("Vue de dessus", 120, (s, e) => _view.SetView(HStageView.Preset.Top)));
            toolbar.Controls.Add(button("Vue de côté", 110, (s, e) => _view.SetView(HStageView.Preset.Side)));

            toolbar.Controls.Add(label("Fumée"));
            _hazeCombo = combo(110, "Aucune", "Légère", "Moyenne", "Épaisse");
            _hazeCombo.SelectedIndex = 2;
            _hazeCombo.SelectedIndexChanged += (s, e) => _view.Haze = new[] { 0, 0.3, 0.55, 0.9 }[_hazeCombo.SelectedIndex];
            toolbar.Controls.Add(_hazeCombo);

            toolbar.Controls.Add(label("PAR non placés"));
            _parCombo = combo(170, "vers le mur du fond", "vers le haut");
            _parCombo.SelectedIndex = 0;
            Hints.Set(_parCombo, "Direction des PAR qui n'ont pas encore leur place (« Placer les projecteurs »)");
            toolbar.Controls.Add(_parCombo);

            _namesCheck = new CheckBox { Text = "Noms", Checked = true, AutoSize = true, Font = SmallFont, Margin = new Padding(14, 7, 0, 0) };
            _namesCheck.CheckedChanged += (s, e) => _view.ShowNames = _namesCheck.Checked;
            toolbar.Controls.Add(_namesCheck);

            _placeToggle = toggleButton("📐 Placer les projecteurs", 190, 30);
            _placeToggle.Margin = new Padding(18, 0, 0, 0);
            Hints.Set(_placeToggle, "Place, hauteur et orientation de chaque projecteur (enregistrées dans le show)");
            _placeToggle.CheckedChanged += (s, e) => showPlacePanel(_placeToggle.Checked);
            toolbar.Controls.Add(_placeToggle);

            // ---- Panneau de placement
            _fixtureCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = PanelWidth - 30, Font = SmallFont, Margin = new Padding(0, 0, 0, 6) };
            _fixtureCombo.SelectedIndexChanged += (s, e) =>
            {
                if (_loadingPanel) return;
                if (_fixtureCombo.SelectedItem is FixtureItem item) select(item.Led);
            };
            _kindLabel = note("Cliquez sur un projecteur dans la vue, ou choisissez-le ci-dessus.");
            _lockLabel = note("🔒 Show verrouillé : les projecteurs ne se déplacent pas (Ctrl+L pour déverrouiller).");

            _xNumeric = numeric(-HStageView.MaxSide, HStageView.MaxSide, 2, 0.1M);
            _depthNumeric = numeric(HStageView.MinDepth, HStageView.MaxDepth, 2, 0.1M);
            _heightNumeric = numeric(0, HStageView.MaxHeight, 2, 0.1M);
            _directionNumeric = numeric(-180, 180, 0, 5);
            _tiltNumeric = numeric(-90, 90, 0, 5);
            foreach (var n in new[] { _xNumeric, _depthNumeric, _heightNumeric, _directionNumeric, _tiltNumeric })
            {
                n.ValueChanged += (s, e) => ErrorHandler.Run("Visualiseur de la scène", panelChanged);
            }
            Hints.Set(_xNumeric, "Distance au milieu de la scène, vu du public : positif à droite, négatif à gauche");
            Hints.Set(_depthNumeric, "Distance depuis le bord de scène vers le fond ; négatif : devant la scène, dans le public");
            Hints.Set(_heightNumeric, "Hauteur de la lentille au-dessus du sol (posé par terre : 0,3 ; sur un pont : 3 à 6)");
            Hints.Set(_directionNumeric, "0 = vers le fond, 90 = vers la droite, −90 = vers la gauche, 180 = vers le public");
            Hints.Set(_tiltNumeric, "90 = vers le haut, 0 = à l'horizontale, −90 = vers le sol");

            _aimButton = toggleButton("🎯 Viser un point", 130, 28);
            _aimButton.Margin = new Padding(0, 4, 6, 0);
            Hints.Set(_aimButton, "Puis cliquez sur le sol ou le mur dans la vue : le PAR vise ce point (clic droit : annuler)");
            _aimButton.CheckedChanged += (s, e) =>
            {
                if (_loadingPanel) return;
                if (_aimButton.Checked && ShowLock.Refuse("orienter les projecteurs"))
                {
                    setPicking(false);
                    return;
                }
                _view.Picking = _aimButton.Checked;
            };
            var upButton = button("⬆ Vers le haut", 120, (s, e) => ErrorHandler.Run("Visualiseur de la scène", () => setAim(0, 90)));
            upButton.Margin = new Padding(0, 4, 0, 0);
            upButton.Height = 28;

            _aimEditors = stack(
                header("Orientation du faisceau"),
                row("Direction", _directionNumeric, "°"),
                row("Inclinaison", _tiltNumeric, "°"),
                note("Direction : 0 = vers le fond, 90 = à droite, −90 = à gauche, 180 = vers le public. Inclinaison : 90 = vers le haut, −90 = vers le sol."),
                flow(_aimButton, upButton));

            var resetButton = button("↺ Reprendre la place de l'univers", PanelWidth - 30, (s, e) => ErrorHandler.Run("Visualiseur de la scène", resetPlace));
            resetButton.Margin = new Padding(0, 14, 0, 0);
            Hints.Set(resetButton, "Le projecteur reprend la place tirée de la disposition des LED dans l'univers");

            _placeEditors = stack(
                header("Place sur scène"),
                row("À droite du milieu", _xNumeric, "m"),
                row("Depuis le bord de scène", _depthNumeric, "m"),
                row("Hauteur", _heightNumeric, "m"),
                _aimEditors,
                resetButton);

            var title = new Label { Text = "Placer les projecteurs", Font = TitleFont, AutoSize = true, Margin = new Padding(0, 0, 0, 8) };
            var tip = note("Dans la vue : glisser un projecteur pour le déplacer, Maj + glisser pour le monter ou le descendre. Tout est enregistré dans le show (Ctrl+Z pour annuler).");
            tip.Margin = new Padding(0, 16, 0, 0);
            var content = stack(title, _fixtureCombo, _kindLabel, _lockLabel, _placeEditors, tip);
            _placePanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = PanelWidth,
                Padding = new Padding(14, 10, 6, 6),
                AutoScroll = true,
                Visible = false
            };
            _placePanel.Controls.Add(content);

            var footer = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 22,
                Font = SmallFont,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Text = "Ce que recevraient les projecteurs (blackout, master, fondus et effets compris), même sans interface. " +
                       "Sans place donnée : disposition des LED dans l'univers (en haut = fond de scène)."
            };

            Controls.Add(_view);
            Controls.Add(_placePanel);
            Controls.Add(footer);
            Controls.Add(toolbar);
            ThemeManager.Apply(this);
            _lockLabel.ForeColor = ShowLock.LockedColor;

            ShowLock.Changed += ShowLock_Changed;
            applyLock();

            _timer = new Timer { Interval = RefreshMs };
            _timer.Tick += (s, e) => ErrorHandler.Run("Visualiseur de la scène", refresh);
            Shown += (s, e) =>
            {
                refresh();
                _timer.Start();
            };
            FormClosed += (s, e) =>
            {
                _timer.Dispose();
                ShowLock.Changed -= ShowLock_Changed;
            };
        }

        // ---------------------------------------------------------------- Projecteurs

        private void refresh()
        {
            var now = _clock.ElapsedMilliseconds;
            var dt = Math.Max(0, Math.Min(0.5, (now - _lastTickMs) / 1000.0));
            _lastTickMs = now;

            var universe = _universe();
            var document = ShowStore.Current.Document;
            var leds = _leds().Where(x => !x.IsDisposed && x.Led != null).ToList();
            var dataByKey = document.Leds.GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.First());

            placeFixtures(leds, dataByKey);
            _view.SetStage(_stageWidth, _stageDepth, 5);

            var fixtures = new List<HStageView.Fixture>();
            foreach (var ledControl in leds)
            {
                var channels = channelsOf(ledControl, universe);
                int value(ChannelType type) => channels.FirstOrDefault(x => x.Type == type)?.Value ?? 0;
                bool has(ChannelType type) => channels.Any(x => x.Type == type);

                var place = _places[ledControl];
                dataByKey.TryGetValue(ledControl.Led.Key, out var data);
                var fixture = new HStageView.Fixture
                {
                    Name = ledControl.Led.Name,
                    X = place.X,
                    Depth = place.Depth,
                    Height = place.Height,
                    IsLyre = place.IsLyre,
                    Hanging = place.IsLyre && data?.Calibration != null && data.Calibration.Hanging,
                    Color = LedColors.BaseColor(channels) ?? Color.White,
                    Intensity = has(ChannelType.Dimmer) ? value(ChannelType.Dimmer) / 255.0 : 1
                };
                if (!strobeOpen(ledControl, value(ChannelType.Strobe), has(ChannelType.Strobe), now)) fixture.Intensity = 0;

                if (place.IsLyre)
                {
                    var calibration = LyreKinematics.Of(data);
                    LyreKinematics.PadAngles(calibration, value(ChannelType.Pan) * 256 + value(ChannelType.PanFine),
                        value(ChannelType.Tilt) * 256 + value(ChannelType.TiltFine), out var pan, out var tilt);
                    LyreKinematics.PadAim(calibration, pan, tilt, out var azimuth, out var elevation);
                    var d = LyreKinematics.Direction(azimuth, elevation);
                    // Repère des lyres (x devant = vers le public, y à gauche) → scène (à droite, vers le fond, en haut)
                    var shown = motor(ledControl, new[] { -d.Y, -d.X, d.Z }, dt);
                    fixture.DirX = shown[0];
                    fixture.DirDepth = shown[1];
                    fixture.DirUp = shown[2];
                    fixture.BeamAngle = has(ChannelType.Zoom)
                        ? NarrowAngle + (WideAngle - NarrowAngle) * (255 - value(ChannelType.Zoom)) / 255.0
                        : ParBeamAngle;
                }
                else
                {
                    fixture.BeamAngle = ParBeamAngle;
                    aimOf(place, out var direction, out var tilt);
                    directionVector(direction, tilt, out fixture.DirX, out fixture.DirDepth, out fixture.DirUp);
                }
                fixtures.Add(fixture);
            }
            foreach (var gone in _shownDirections.Keys.Where(x => !leds.Contains(x)).ToList()) _shownDirections.Remove(gone);
            _shown = leds;
            if (_selected != null && !leds.Contains(_selected)) select(null);
            _view.SelectedIndex = _selected == null ? -1 : leds.IndexOf(_selected);
            _view.SetFixtures(fixtures);
            if (_placePanel.Visible) syncPanel();
        }

        private struct Place
        {
            public double X, Depth, Height;
            public bool IsLyre;
            /// <summary>PAR orienté (place enregistrée) : direction et inclinaison en degrés.</summary>
            public bool HasAim;
            public double Direction, Tilt;
            /// <summary>Place enregistrée dans le show (sinon : tirée de l'univers).</summary>
            public bool Saved;
        }

        private static bool isLyre(HLedControl ledControl)
        {
            return ledControl.Led.Channels.Any(x => x.Type == ChannelType.Pan) && ledControl.Led.Channels.Any(x => x.Type == ChannelType.Tilt);
        }

        /// <summary>
        /// Place de chaque projecteur en mètres : celle enregistrée (lyre : sa calibration ; PAR : sa place), sinon
        /// la disposition des LED dans l'univers, étirée sur environ 8 m de large et 4,5 m de profondeur
        /// (en bas = bord de scène). Un projecteur glissé à la souris est à sa place provisoire.
        /// </summary>
        private void placeFixtures(List<HLedControl> leds, Dictionary<Guid, LedData> dataByKey)
        {
            var places = new Dictionary<HLedControl, Place>();
            var layout = new Dictionary<HLedControl, Place>();
            if (leds.Count > 0)
            {
                var centers = leds.ToDictionary(x => x, x => new PointF(x.Left + x.Width / 2f, x.Top + x.Height / 2f));
                var minX = centers.Values.Min(p => p.X);
                var maxX = centers.Values.Max(p => p.X);
                var minY = centers.Values.Min(p => p.Y);
                var maxY = centers.Values.Max(p => p.Y);
                var sx = clamp(8.0 / Math.Max(1, maxX - minX), 0.004, 0.03);
                var sy = clamp(4.5 / Math.Max(1, maxY - minY), 0.004, 0.03);
                var middleX = (minX + maxX) / 2;

                foreach (var ledControl in leds)
                {
                    var lyre = isLyre(ledControl);
                    var c = centers[ledControl];
                    var fromLayout = new Place
                    {
                        X = Math.Round((c.X - middleX) * sx, 2),
                        Depth = Math.Round(0.5 + (maxY - c.Y) * sy, 2),
                        Height = lyre ? LyreHeight : ParHeight,
                        IsLyre = lyre
                    };
                    layout[ledControl] = fromLayout;

                    dataByKey.TryGetValue(ledControl.Led.Key, out var data);
                    var place = fromLayout;
                    if (lyre && data?.Calibration != null && data.Calibration.Placed)
                    {
                        place = new Place
                        {
                            X = data.Calibration.StageX,
                            Depth = data.Calibration.StageDepth,
                            Height = Math.Max(0, data.Calibration.StageHeight),
                            IsLyre = true,
                            Saved = true
                        };
                    }
                    else if (!lyre && data?.StagePlace != null)
                    {
                        var s = data.StagePlace;
                        place = new Place { X = s.X, Depth = s.Depth, Height = s.Height, HasAim = true, Direction = s.Direction, Tilt = s.Tilt, Saved = true };
                    }
                    if (_dragged.TryGetValue(ledControl, out var dragged)) place = dragged;
                    places[ledControl] = place;
                }
            }
            _places = places;
            _layoutPlaces = layout;
            // Pendant un glisser, la scène garde sa taille (la vue ne bouge pas sous la souris)
            if (_dragged.Count > 0) return;
            _stageWidth = places.Count == 0 ? 10 : Math.Max(10, places.Values.Max(p => Math.Abs(p.X)) * 2 + 3);
            _stageDepth = places.Count == 0 ? 6 : Math.Max(6, places.Values.Max(p => p.Depth) + 1.5);
        }

        /// <summary>Direction du faisceau d'un PAR : la sienne, sinon le choix « PAR non placés ».</summary>
        private void aimOf(Place place, out double direction, out double tilt)
        {
            if (place.HasAim)
            {
                direction = place.Direction;
                tilt = place.Tilt;
                return;
            }
            direction = 0;
            // Vers le mur du fond, à 3 m de haut : le PAR éclaire aussi ce qui est devant le mur
            tilt = _parCombo.SelectedIndex == 1
                ? 90
                : Math.Round(Math.Atan2(3 - place.Height, Math.Max(0.3, _stageDepth - place.Depth)) * 180 / Math.PI);
        }

        /// <summary>Direction (0 = vers le fond, + = à droite) et inclinaison (+ = vers le haut) → vecteur de la scène.</summary>
        private static void directionVector(double direction, double tilt, out double x, out double depth, out double up)
        {
            var a = direction * Math.PI / 180;
            var e = tilt * Math.PI / 180;
            x = Math.Cos(e) * Math.Sin(a);
            depth = Math.Cos(e) * Math.Cos(a);
            up = Math.Sin(e);
        }

        /// <summary>Canaux de la LED avec la valeur qui part dans l'univers DMX (à son adresse).</summary>
        private static List<LedChannel> channelsOf(HLedControl ledControl, byte[] universe)
        {
            var result = new List<LedChannel>();
            var output = ledControl.OutputLed ?? ledControl.Led;
            for (int i = 0; i < output.Channels.Count; i++)
            {
                var channel = output.Channels[i];
                var number = channel.ChannelNumber > 0 ? channel.ChannelNumber : i + 1;
                var index = ledControl.Led.ChannelBegin + number - 2;
                var value = index >= 0 && index < universe.Length ? universe[index] : 0;
                result.Add(new LedChannel { Type = channel.Type, ChannelNumber = number, Value = value });
            }
            return result;
        }

        /// <summary>
        /// Stroboscope : la lumière est-elle là en ce moment ? Lyre (valeur DMX de la fiche) : 104-107 fixe,
        /// 0-3 et 252-255 éteinte, sinon strobe ; PAR : 0 fixe, sinon strobe de lent à rapide.
        /// </summary>
        private static bool strobeOpen(HLedControl ledControl, int value, bool hasStrobe, long nowMs)
        {
            if (!hasStrobe) return true;
            var type = ledControl.Led.StoreLed?.Type;
            var beam = type == LedType.BeamWash7 || type == LedType.BeamWash7Hsi;
            double speed;
            if (beam)
            {
                if (value >= FixtureDmx.BeamOpen - 1 && value <= FixtureDmx.BeamOpen + 2) return true;
                if (value <= 3 || value >= 252) return false;
                speed = value <= FixtureDmx.BeamStrobeFast
                    ? (value - FixtureDmx.BeamStrobeSlow) / (double)(FixtureDmx.BeamStrobeFast - FixtureDmx.BeamStrobeSlow)
                    : 0.6;
            }
            else
            {
                if (value <= 0) return true;
                speed = value / 255.0;
            }
            var period = 500 - 430 * speed;   // ms entre deux éclairs
            return nowMs % (long)period < period * 0.3;
        }

        /// <summary>Direction montrée : rejoint la direction demandée en douceur (moteurs de la lyre).</summary>
        private double[] motor(HLedControl ledControl, double[] target, double dt)
        {
            if (!_shownDirections.TryGetValue(ledControl, out var shown))
            {
                _shownDirections[ledControl] = target;
                return target;
            }
            var k = 1 - Math.Exp(-dt / MotorSeconds);
            var next = new double[3];
            for (int i = 0; i < 3; i++) next[i] = shown[i] + (target[i] - shown[i]) * k;
            var length = Math.Sqrt(next[0] * next[0] + next[1] * next[1] + next[2] * next[2]);
            // Passage par l'axe (demi-tour exact) : on prend directement la nouvelle direction
            if (length < 1e-3) next = target;
            else for (int i = 0; i < 3; i++) next[i] /= length;
            _shownDirections[ledControl] = next;
            return next;
        }

        // ---------------------------------------------------------------- Placement

        private void showPlacePanel(bool show)
        {
            _placePanel.Visible = show;
            if (!show) setPicking(false);
            applyLock();
            if (show) syncPanel(force: true);
        }

        private void fixtureClicked(int index)
        {
            if (index < 0 || index >= _shown.Count) return;
            select(_shown[index]);
            // Un clic sur un projecteur ouvre le panneau : on voit sa place et on peut la changer
            if (!_placeToggle.Checked) _placeToggle.Checked = true;
        }

        private void select(HLedControl ledControl)
        {
            if (_selected == ledControl) return;
            _selected = ledControl;
            setPicking(false);
            _view.SelectedIndex = ledControl == null ? -1 : _shown.IndexOf(ledControl);
            // Le focus quitte les champs : ils montrent le nouveau projecteur
            if (_placeEditors.ContainsFocus) _view.Focus();
            syncPanel(force: true);
        }

        private void fixtureDragged(int index, double x, double depth, double height)
        {
            if (index < 0 || index >= _shown.Count) return;
            var ledControl = _shown[index];
            if (!_places.TryGetValue(ledControl, out var place)) return;
            if (!_dragged.ContainsKey(ledControl) && !place.IsLyre && !place.HasAim)
            {
                // PAR sans orientation : il garde celle qu'il avait à l'écran
                aimOf(place, out place.Direction, out place.Tilt);
                place.HasAim = true;
            }
            place.X = x;
            place.Depth = depth;
            place.Height = height;
            _dragged[ledControl] = place;
            refresh();
        }

        private void fixtureDropped(int index)
        {
            if (index < 0 || index >= _shown.Count) return;
            var ledControl = _shown[index];
            if (!_dragged.TryGetValue(ledControl, out var place)) return;
            _dragged.Remove(ledControl);
            save(ledControl, place);
            refresh();
        }

        private void pointPicked(double x, double depth, double height)
        {
            var ledControl = _selected;
            setPicking(false);
            if (double.IsNaN(x) || ledControl == null || !_places.TryGetValue(ledControl, out var place) || place.IsLyre) return;
            var dx = x - place.X;
            var dd = depth - place.Depth;
            var dz = height - place.Height;
            var flat = Math.Sqrt(dx * dx + dd * dd);
            if (flat < 1e-3 && Math.Abs(dz) < 1e-3) return;
            setAim(Math.Round(Math.Atan2(dx, dd) * 180 / Math.PI), Math.Round(Math.Atan2(dz, flat) * 180 / Math.PI));
        }

        private void setAim(double direction, double tilt)
        {
            var ledControl = _selected;
            if (ledControl == null || !_places.TryGetValue(ledControl, out var place) || place.IsLyre) return;
            place.HasAim = true;
            place.Direction = direction;
            place.Tilt = tilt;
            save(ledControl, place);
            refresh();
            syncPanel(force: true);
        }

        /// <summary>Un champ du panneau a changé : la place du projecteur sélectionné est enregistrée.</summary>
        private void panelChanged()
        {
            if (_loadingPanel || _selected == null || !_places.TryGetValue(_selected, out var place)) return;
            place.X = (double)_xNumeric.Value;
            place.Depth = (double)_depthNumeric.Value;
            place.Height = (double)_heightNumeric.Value;
            if (!place.IsLyre)
            {
                place.HasAim = true;
                place.Direction = (double)_directionNumeric.Value;
                place.Tilt = (double)_tiltNumeric.Value;
            }
            save(_selected, place);
            refresh();
        }

        /// <summary>
        /// Enregistre la place dans le show (une étape Annuler ; les réglages rapprochés du même projecteur n'en font
        /// qu'une). Lyre : sa calibration (place pour « Point commun »), ses mouvements sont recalculés.
        /// </summary>
        private void save(HLedControl ledControl, Place place)
        {
            if (ShowLock.Refuse("placer les projecteurs"))
            {
                syncPanel(force: true);
                return;
            }
            var data = ShowStore.Current.Document.Leds.FirstOrDefault(x => x.Key == ledControl.Led.Key);
            if (data == null) return;
            if (place.IsLyre)
            {
                var calibration = data.Calibration?.Clone() ?? new LyreCalibrationData();
                calibration.Placed = true;
                calibration.StageX = Math.Round(place.X, 2);
                calibration.StageDepth = Math.Round(place.Depth, 2);
                calibration.StageHeight = Math.Round(place.Height, 2);
                if (data.Calibration != null && data.Calibration.SameAs(calibration)) return;
                data.Calibration = calibration;
                ShowStore.Current.MarkChanged($"Placer la lyre « {data.Name} »");
                _lyresMoved?.Invoke();
            }
            else
            {
                var stagePlace = new StagePlaceData
                {
                    X = Math.Round(place.X, 2),
                    Depth = Math.Round(place.Depth, 2),
                    Height = Math.Round(place.Height, 2),
                    Direction = normalizeDirection(place.Direction),
                    Tilt = Math.Max(-90, Math.Min(90, Math.Round(place.Tilt)))
                };
                if (stagePlace.SameAs(data.StagePlace)) return;
                data.StagePlace = stagePlace;
                ShowStore.Current.MarkChanged($"Placer « {data.Name} »");
            }
        }

        /// <summary>Le projecteur sélectionné reprend la place tirée de la disposition dans l'univers.</summary>
        private void resetPlace()
        {
            var ledControl = _selected;
            if (ledControl == null || !_layoutPlaces.TryGetValue(ledControl, out var layout)) return;
            if (ShowLock.Refuse("placer les projecteurs")) return;
            var data = ShowStore.Current.Document.Leds.FirstOrDefault(x => x.Key == ledControl.Led.Key);
            if (data == null) return;
            if (layout.IsLyre)
            {
                // Une lyre garde une place enregistrée (« Point commun » vise depuis là), à sa hauteur actuelle
                if (_places.TryGetValue(ledControl, out var current)) layout.Height = current.Height;
                save(ledControl, layout);
            }
            else if (data.StagePlace != null)
            {
                data.StagePlace = null;
                ShowStore.Current.MarkChanged($"Replacer « {data.Name} » comme dans l'univers");
            }
            refresh();
            syncPanel(force: true);
        }

        private static double normalizeDirection(double direction)
        {
            direction = Math.Round(direction) % 360;
            if (direction > 180) direction -= 360;
            if (direction <= -180) direction += 360;
            return direction;
        }

        private void setPicking(bool picking)
        {
            _view.Picking = picking;
            if (_aimButton.Checked == picking) return;
            _loadingPanel = true;
            _aimButton.Checked = picking;
            _loadingPanel = false;
        }

        /// <summary>Panneau à jour avec la place du projecteur sélectionné (sauf pendant une saisie).</summary>
        private void syncPanel(bool force = false)
        {
            syncFixtureCombo();
            var hasSelection = _selected != null && _places.ContainsKey(_selected);
            _placeEditors.Visible = hasSelection;
            if (!hasSelection)
            {
                setText(_kindLabel, "Cliquez sur un projecteur dans la vue, ou choisissez-le ci-dessus.");
                return;
            }
            var place = _places[_selected];
            setText(_kindLabel, place.IsLyre
                ? "Lyre : sa direction vient de Pan / Tilt. Sa place est aussi celle de « Calibrer les lyres » (« Point commun » vise depuis là)."
                : place.Saved ? "PAR : place et orientation enregistrées dans le show."
                : "PAR : place tirée de la disposition dans l'univers (changez-la pour l'enregistrer).");
            _aimEditors.Visible = !place.IsLyre;

            // Pas pendant une saisie dans un champ (la valeur tapée ne doit pas être remplacée)
            if (!force && _placeEditors.ContainsFocus && !_dragged.ContainsKey(_selected)) return;
            aimOf(place, out var direction, out var tilt);
            _loadingPanel = true;
            try
            {
                setValue(_xNumeric, place.X);
                setValue(_depthNumeric, place.Depth);
                setValue(_heightNumeric, place.Height);
                setValue(_directionNumeric, normalizeDirection(direction));
                setValue(_tiltNumeric, tilt);
            }
            finally
            {
                _loadingPanel = false;
            }
        }

        private static void setText(Label label, string text)
        {
            if (label.Text != text) label.Text = text;
        }

        private void syncFixtureCombo()
        {
            var signature = string.Join("|", _shown.Select(x => x.Led.Key + ":" + x.Led.Name));
            _loadingPanel = true;
            try
            {
                if (signature != _comboSignature)
                {
                    _comboSignature = signature;
                    _fixtureCombo.Items.Clear();
                    foreach (var ledControl in _shown.OrderBy(x => x.Led.Name, StringComparer.CurrentCultureIgnoreCase))
                    {
                        _fixtureCombo.Items.Add(new FixtureItem { Led = ledControl });
                    }
                }
                var index = -1;
                for (int i = 0; i < _fixtureCombo.Items.Count; i++)
                {
                    if (((FixtureItem)_fixtureCombo.Items[i]).Led == _selected) index = i;
                }
                if (_fixtureCombo.SelectedIndex != index) _fixtureCombo.SelectedIndex = index;
            }
            finally
            {
                _loadingPanel = false;
            }
        }

        private sealed class FixtureItem
        {
            public HLedControl Led;
            public override string ToString() => Led.Led.Name;
        }

        private static void setValue(NumericUpDown numeric, double value)
        {
            var v = (decimal)Math.Round(value, numeric.DecimalPlaces);
            v = Math.Max(numeric.Minimum, Math.Min(numeric.Maximum, v));
            if (numeric.Value != v) numeric.Value = v;
        }

        private void ShowLock_Changed(object sender, EventArgs e) => applyLock();

        private void applyLock()
        {
            var locked = ShowLock.IsLocked;
            _lockLabel.Visible = locked;
            _placeEditors.Enabled = !locked;
            _view.Editable = _placePanel.Visible && !locked;
            if (locked) setPicking(false);
        }

        // ---------------------------------------------------------------- Mise en page

        private static NoFocusButton button(string text, int width, EventHandler onClick)
        {
            var b = new NoFocusButton
            {
                Text = text,
                Size = new Size(width, 30),
                FlatStyle = FlatStyle.Flat,
                Font = SmallFont,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 6, 0)
            };
            b.Click += onClick;
            return b;
        }

        private static CheckBox toggleButton(string text, int width, int height)
        {
            return new CheckBox
            {
                Text = text,
                Appearance = Appearance.Button,
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleCenter,
                Size = new Size(width, height),
                Font = SmallFont,
                Cursor = Cursors.Hand
            };
        }

        private static Label label(string text)
        {
            return new Label { Text = text, AutoSize = true, Font = SmallFont, Margin = new Padding(16, 8, 4, 0) };
        }

        private static ComboBox combo(int width, params string[] items)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, Font = SmallFont, Margin = new Padding(0, 4, 0, 0) };
            c.Items.AddRange(items);
            return c;
        }

        private static NumericUpDown numeric(double min, double max, int decimals, decimal increment)
        {
            return new NumericUpDown
            {
                Minimum = (decimal)min,
                Maximum = (decimal)max,
                DecimalPlaces = decimals,
                Increment = increment,
                Width = 72,
                Font = SmallFont,
                TextAlign = HorizontalAlignment.Right
            };
        }

        private static Label header(string text)
        {
            return new Label { Text = text, AutoSize = true, Font = HeaderFont, Margin = new Padding(0, 12, 0, 4) };
        }

        private static Label note(string text)
        {
            return new Label { Text = text, AutoSize = true, MaximumSize = new Size(PanelWidth - 30, 0), Font = NoteFont, Margin = new Padding(0, 2, 0, 2) };
        }

        private static Control row(string caption, Control editor, string unit)
        {
            var name = new Label { Text = caption, Font = SmallFont, AutoSize = false, Size = new Size(150, 26), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0) };
            var suffix = new Label { Text = unit, Font = SmallFont, AutoSize = true, Margin = new Padding(4, 6, 0, 0) };
            editor.Margin = new Padding(0, 2, 0, 0);
            return flow(name, editor, suffix);
        }

        private static FlowLayoutPanel flow(params Control[] controls)
        {
            var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
            panel.Controls.AddRange(controls);
            return panel;
        }

        private static FlowLayoutPanel stack(params Control[] controls)
        {
            var panel = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            panel.Controls.AddRange(controls);
            return panel;
        }

        private Point centeredOn(Form owner)
        {
            var area = Screen.FromControl(owner).WorkingArea;
            var width = Math.Min(Width, area.Width);
            var height = Math.Min(Height, area.Height);
            Size = new Size(width, height);
            var x = owner.Left + (owner.Width - width) / 2;
            var y = owner.Top + (owner.Height - height) / 2;
            return new Point(Math.Max(area.Left, Math.Min(x, area.Right - width)), Math.Max(area.Top, Math.Min(y, area.Bottom - height)));
        }

        private static double clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
    }
}
