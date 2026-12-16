using HLight.Controls;
using HLight.Enums;
using HLight.Repositories;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Forms
{
    public partial class HChannelControl : UserControl
    {
        public List<HLedControl> LedControls { get; set; }
        public List<HLedControl> SelectedLedControls { get; set; }
        public List<HGroupControl> GroupControls { get; set; }

        // Position du premier fader de canal (Grand Master, Vitesse et Fondu sont dans HMasterPanel)
        private const int FirstChannelBarX = 25;

        private const int ChannelBarSpacing = 80;
        private const int ChannelBarTop = 55;

        private List<HTrackBar> _channelBars;

        // Roue de couleur (LED RVB), à droite des faders
        private HColorPicker _colorPicker;

        // Mode DMX de la LED (lyre : standard / HSI), à droite du nom
        private System.Windows.Forms.ComboBox _modeCombo;
        private MetroFramework.Controls.MetroLabel _modeLabel;
        private bool _updatingMode;

        /// <summary>L'utilisateur a choisi un autre mode pour la LED (la fenêtre principale recrée son contrôle).</summary>
        public event Action<HLedControl, LedType> ModeChangeRequested;

        // Position et zoom (lyres), entre les faders et la roue de couleur
        private HPanTiltPad _panTiltPad;
        private const int PanelGap = 30;

        // Faders mis à jour par le programme : ne pas renvoyer la valeur aux LED
        private bool _updatingBars;

        private LedRepository _ledRepository;

        // Aucune LED sélectionnée : le panneau reste affiché avec ce message
        private Label _emptyLabel;

        public HChannelControl()
        {
            InitializeComponent();
            // Lyre à 17 canaux : les faders et la roue de couleur dépassent la largeur de l'écran
            this.AutoScroll = true;
            _channelBars = new List<HTrackBar>();
            _ledRepository = LedRepository.GetInstance();

            _colorPicker = new HColorPicker { Visible = false };
            _colorPicker.ColorPicked += ColorPicker_ColorPicked;
            Controls.Add(_colorPicker);

            _modeLabel = new MetroFramework.Controls.MetroLabel
            {
                AutoSize = true,
                FontSize = MetroFramework.MetroLabelSize.Small,
                Location = new System.Drawing.Point(490, 14),
                Text = "Mode :",
                Visible = false
            };
            _modeCombo = new System.Windows.Forms.ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new System.Drawing.Point(540, 9),
                Width = 170,
                Visible = false
            };
            _modeCombo.SelectedIndexChanged += ModeCombo_SelectedIndexChanged;
            LedInfoPanel.Controls.Add(_modeLabel);
            LedInfoPanel.Controls.Add(_modeCombo);
            LedInfoPanel.Width = 720;

            _panTiltPad = new HPanTiltPad { Visible = false };
            _panTiltPad.AimPicked += PanTiltPad_AimPicked;
            Controls.Add(_panTiltPad);

            _emptyLabel = new Label
            {
                AutoSize = true,
                Location = new System.Drawing.Point(FirstChannelBarX, ChannelBarTop),
                Font = new System.Drawing.Font("Segoe UI", 11F),
                Text = "Sélectionnez une ou plusieurs LED pour régler leurs canaux et leur couleur.\n" +
                       "Clic : une LED · Ctrl+clic : en ajouter · W : toutes",
                Visible = false
            };
            Controls.Add(_emptyLabel);
        }

        public HChannelControl(List<HLedControl> ledControls, 
            List<HLedControl> selectedLedControls, 
            List<HGroupControl> groupControls) : this()
        {
            Init(ledControls, selectedLedControls, groupControls);
        }

        /// <summary>
        /// Affiche les faders des LED sélectionnées (ceux de la dernière sélectionnée) et leurs valeurs.
        /// Sélectionner des LED ne modifie pas leurs valeurs : auparavant, les faders recopiaient
        /// la dernière LED sur toutes les autres.
        /// </summary>
        public void Init(List<HLedControl> ledControls, List<HLedControl> selectedLedControls, List<HGroupControl> groupControls)
        {
            SelectedLedControls = selectedLedControls;
            LedControls = ledControls;
            GroupControls = groupControls;
            if (selectedLedControls.Count == 1)
            {
                ChannelNumeric.Text = selectedLedControls.First().Led.ChannelBegin.ToString();
                NameText.Text = selectedLedControls.First().Led.Name;
            }
            updateModeCombo();

            _emptyLabel.Visible = selectedLedControls.Count == 0;
            if (selectedLedControls.Count == 0)
            {
                // Les faders d'une sélection précédente ne doivent plus rien piloter
                _colorPicker.Visible = false;
                _panTiltPad.Visible = false;
                foreach (var bar in _channelBars) bar.Visible = false;
                LedInfoPanel.Visible = false;
                _emptyLabel.ForeColor = ThemeManager.Palette.MutedText;
                return;
            }

            var reference = SelectedLedControls.Last().Led;
            _updatingBars = true;
            try
            {
                var shown = new HashSet<ChannelType>();
                for (int i = 0; i < reference.Channels.Count; i++)
                {
                    var channel = reference.Channels[i];
                    var bar = _channelBars.FirstOrDefault(x => x.Type == channel.Type);
                    if (bar == null)
                    {
                        bar = new HTrackBar();
                        bar.AutoSize = false;
                        bar.Name = channel.Type.ToString();
                        bar.Type = channel.Type;
                        bar.ChannelLabel.Text = ChanneTypeString.GetString(channel.Type);
                        bar.ChannelTrackBar.LargeChange = 15;
                        // Abonné une seule fois (auparavant à chaque sélection : traitement répété N fois)
                        bar.ChannelTrackBar.ValueChanged += ChannelTrackBar_ValueChanged;
                        _channelBars.Add(bar);
                        this.Controls.Add(bar);
                    }

                    // Positions décalées du défilement en cours (Location est relatif à la zone visible)
                    bar.Location = new System.Drawing.Point(
                        FirstChannelBarX + (ChannelBarSpacing * i) + AutoScrollPosition.X,
                        ChannelBarTop + AutoScrollPosition.Y);
                    bar.Id = reference.Key;
                    var trackBar = bar.ChannelTrackBar;
                    trackBar.Value = Math.Max(trackBar.Minimum, Math.Min(trackBar.Maximum, toBar(channel.Type, channel.Value)));
                    bar.Visible = true;
                    shown.Add(channel.Type);
                }
                // Faders d'un autre modèle de projecteur sélectionné auparavant
                foreach (var bar in _channelBars)
                {
                    if (!shown.Contains(bar.Type)) bar.Visible = false;
                }

                // Roue de couleur : seulement si toutes les LED sélectionnées ont Rouge, Vert et Bleu
                // ou Teinte / Saturation (mode HSI)
                var hasColor = SelectedLedControls.All(x => LedColors.HasColor(x.Led.Channels));
                // Pavé de position : seulement si toutes les LED sélectionnées ont Pan et Tilt
                var hasPosition = SelectedLedControls.All(x => hasChannel(x, ChannelType.Pan)
                    && hasChannel(x, ChannelType.Tilt));
                var left = FirstChannelBarX + ChannelBarSpacing * reference.Channels.Count + 50 + AutoScrollPosition.X;
                var top = ChannelBarTop + AutoScrollPosition.Y;
                _panTiltPad.Visible = hasPosition;
                if (hasPosition)
                {
                    _panTiltPad.Location = new System.Drawing.Point(left, top);
                    left += _panTiltPad.Width + PanelGap;
                    updatePanTiltPad();
                }

                _colorPicker.Visible = hasColor;
                _colorPicker.Location = new System.Drawing.Point(left, top);
                if (hasColor)
                {
                    _colorPicker.Color = colorOf(SelectedLedControls.Last());
                }
            }
            finally
            {
                _updatingBars = false;
            }
        }

        private void ChannelTrackBar_ValueChanged(object sender, EventArgs e)
        {
            if (_updatingBars) return;
            var trackBar = (TrackBar)sender;
            var type = ((HTrackBar)trackBar.Parent).Type;
            foreach (var ledControl in SelectedLedControls)
            {
                var channel = ledControl.Led.Channels.FirstOrDefault(x => x.Type == type);
                if (channel != null) channel.Value = toBar(type, trackBar.Value);
            }

            if (_colorPicker.Visible && SelectedLedControls.Count > 0
                && (type == ChannelType.Red || type == ChannelType.Green || type == ChannelType.Blue
                    || type == ChannelType.Hue || type == ChannelType.Saturation))
            {
                _colorPicker.Color = colorOf(SelectedLedControls.Last());
            }
            if (_panTiltPad.Visible) updatePanTiltPad();
        }

        /// <summary>Liste des modes : seulement pour une LED seule dont le projecteur a plusieurs modes.</summary>
        private void updateModeCombo()
        {
            var ledControl = SelectedLedControls.Count == 1 ? SelectedLedControls[0] : null;
            var type = ledControl?.Led?.StoreLed?.Type;
            var modes = type.HasValue ? LedModes.Of(type.Value) : new LedType[0];
            var visible = modes.Length > 1;
            _modeLabel.Visible = visible;
            _modeCombo.Visible = visible;
            if (!visible) return;

            _updatingMode = true;
            try
            {
                _modeCombo.Items.Clear();
                foreach (var mode in modes) _modeCombo.Items.Add(new ModeItem(mode));
                _modeCombo.SelectedIndex = Array.IndexOf(modes, type.Value);
            }
            finally
            {
                _updatingMode = false;
            }
        }

        private void ModeCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_updatingMode || SelectedLedControls == null || SelectedLedControls.Count != 1) return;
            if (!(_modeCombo.SelectedItem is ModeItem item)) return;
            var ledControl = SelectedLedControls[0];
            if (ledControl.Led.StoreLed.Type == item.Mode) return;
            // Après l'événement : le remplacement de la LED remplit à nouveau cette liste
            BeginInvoke((Action)(() => ModeChangeRequested?.Invoke(ledControl, item.Mode)));
        }

        private sealed class ModeItem
        {
            public LedType Mode { get; }
            public ModeItem(LedType mode) { Mode = mode; }
            public override string ToString() => LedModes.Name(Mode);
        }

        /// <summary>
        /// Direction choisie sur le pavé (Pan / Tilt en degrés) : chaque LED sélectionnée la convertit avec
        /// sa calibration en Pan / Tilt et leurs canaux fins. Les faders montrent la dernière sélectionnée.
        /// </summary>
        private void PanTiltPad_AimPicked(double panDegrees, double tiltDegrees)
        {
            (ChannelType, int)[] values = null;
            foreach (var ledControl in SelectedLedControls)
            {
                int current(ChannelType type) => Math.Max(0, Math.Min(255, ledControl.Led.Channels.FirstOrDefault(x => x.Type == type)?.Value ?? 0));
                // Au plus près de la position actuelle de cette lyre : pas de tour à l'envers en repassant « devant »
                LyreKinematics.PadDmxFrom(calibrationOf(ledControl), panDegrees, tiltDegrees,
                    current(ChannelType.Pan) * 256 + current(ChannelType.PanFine), current(ChannelType.Tilt) * 256 + current(ChannelType.TiltFine),
                    out var pan16, out var tilt16);
                values = new[]
                {
                    (ChannelType.Pan, pan16 >> 8), (ChannelType.PanFine, pan16 & 0xFF),
                    (ChannelType.Tilt, tilt16 >> 8), (ChannelType.TiltFine, tilt16 & 0xFF),
                };
                foreach (var (type, value) in values) setChannel(ledControl, type, value);
            }
            if (values == null) return;

            _updatingBars = true;
            try
            {
                foreach (var (type, value) in values) setBar(type, value);
            }
            finally
            {
                _updatingBars = false;
            }
        }

        /// <summary>Le pavé montre la dernière LED sélectionnée : position, zoom et couleur du faisceau.</summary>
        private void updatePanTiltPad()
        {
            var ledControl = SelectedLedControls.LastOrDefault();
            if (ledControl == null) return;
            int value(ChannelType type) => Math.Max(0, Math.Min(255,
                ledControl.Led.Channels.FirstOrDefault(x => x.Type == type)?.Value ?? 0));

            // Couleur du faisceau (R/V/B + Blanc, ou Teinte / Saturation), à l'intensité du Dimmer (noir = éteint)
            var full = LedColors.BaseColor(ledControl.Led.Channels) ?? System.Drawing.Color.White;
            var dimmer = hasChannel(ledControl, ChannelType.Dimmer) ? value(ChannelType.Dimmer) : 255;
            var color = System.Drawing.Color.FromArgb(full.R * dimmer / 255, full.G * dimmer / 255, full.B * dimmer / 255);

            _panTiltPad.SetCalibration(calibrationOf(ledControl));
            _panTiltPad.SetValues(value(ChannelType.Pan), value(ChannelType.PanFine),
                value(ChannelType.Tilt), value(ChannelType.TiltFine), value(ChannelType.Zoom), color);
        }

        /// <summary>Couleur choisie : appliquée à toutes les LED sélectionnées, faders mis à jour.</summary>
        private void ColorPicker_ColorPicked(System.Drawing.Color color)
        {
            // Mode HSI : la même couleur en teinte / saturation (la roue donne des couleurs pleines)
            LedColors.ToHueSaturation(color, out var hue, out var saturation);
            foreach (var ledControl in SelectedLedControls)
            {
                setChannel(ledControl, ChannelType.Red, color.R);
                setChannel(ledControl, ChannelType.Green, color.G);
                setChannel(ledControl, ChannelType.Blue, color.B);
                setChannel(ledControl, ChannelType.Hue, hue);
                setChannel(ledControl, ChannelType.Saturation, saturation);
            }

            _updatingBars = true;
            try
            {
                setBar(ChannelType.Red, color.R);
                setBar(ChannelType.Green, color.G);
                setBar(ChannelType.Blue, color.B);
                setBar(ChannelType.Hue, hue);
                setBar(ChannelType.Saturation, saturation);
            }
            finally
            {
                _updatingBars = false;
            }
            if (_panTiltPad.Visible) updatePanTiltPad();
        }

        /// <summary>
        /// Valeur DMX ↔ position du fader. Vitesse moteurs des lyres : 0 = rapide, 255 = lent ;
        /// le fader est inversé pour que « en haut = plus rapide », comme le fader Vitesse du Master.
        /// (La conversion est sa propre inverse.)
        /// </summary>
        private static int toBar(ChannelType type, int value)
        {
            return type == ChannelType.PanTiltSpeed ? 255 - value : value;
        }

        private void setBar(ChannelType type, int value)
        {
            var bar = _channelBars.FirstOrDefault(x => x.Type == type);
            if (bar == null) return;
            var trackBar = bar.ChannelTrackBar;
            trackBar.Value = Math.Max(trackBar.Minimum, Math.Min(trackBar.Maximum, toBar(type, value)));
        }

        private static void setChannel(HLedControl ledControl, ChannelType type, int value)
        {
            var channel = ledControl.Led.Channels.FirstOrDefault(x => x.Type == type);
            if (channel != null) channel.Value = value;
        }

        /// <summary>Calibration de la lyre (« devant », sens, courses), celle par défaut si elle n'a pas été calibrée.</summary>
        private static Models.Show.LyreCalibrationData calibrationOf(HLedControl ledControl)
        {
            var key = ledControl.Led.Key;
            return LyreKinematics.Of(ShowStore.Current.Document?.Leds?.FirstOrDefault(x => x.Key == key));
        }

        private static bool hasChannel(HLedControl ledControl, ChannelType type)
        {
            return ledControl.Led.Channels.Any(x => x.Type == type);
        }

        /// <summary>Couleur montrée par la roue : R/V/B sans le Blanc, ou Teinte / Saturation.</summary>
        private static System.Drawing.Color colorOf(HLedControl ledControl)
        {
            return LedColors.BaseColor(ledControl.Led.Channels, withWhite: false) ?? System.Drawing.Color.Black;
        }

        private void NameText_TextChanged(object sender, System.EventArgs e)
        {
            if (SelectedLedControls.Count == 1)
            {
                SelectedLedControls.First().ChangeName(NameText.Text);
                _ledRepository.UpdateName(SelectedLedControls[0].Led.Key, NameText.Text);
            }
        }

        private void ChannelNumeric_TextChanged(object sender, System.EventArgs e)
        {
            if (SelectedLedControls.Count == 1)
            {
                SelectedLedControls.First().ChangeChannel((int)ChannelNumeric.Value);
            }
        }

        private void ChannelNumeric_ValueChanged(object sender, EventArgs e)
        {
            if (SelectedLedControls == null || SelectedLedControls.Count != 1) return;
            _ledRepository.UpdateChannelNumber(SelectedLedControls[0].Led.Key, (int)ChannelNumeric.Value);
        }
    }
}
