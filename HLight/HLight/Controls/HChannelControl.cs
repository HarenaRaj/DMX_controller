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

        // Faders mis à jour par le programme : ne pas renvoyer la valeur aux LED
        private bool _updatingBars;

        private LedRepository _ledRepository;

        // Aucune LED sélectionnée : le panneau reste affiché avec ce message
        private Label _emptyLabel;

        public HChannelControl()
        {
            InitializeComponent();
            _channelBars = new List<HTrackBar>();
            _ledRepository = LedRepository.GetInstance();

            _colorPicker = new HColorPicker { Visible = false };
            _colorPicker.ColorPicked += ColorPicker_ColorPicked;
            Controls.Add(_colorPicker);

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

            _emptyLabel.Visible = selectedLedControls.Count == 0;
            if (selectedLedControls.Count == 0)
            {
                // Les faders d'une sélection précédente ne doivent plus rien piloter
                _colorPicker.Visible = false;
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

                    bar.Location = new System.Drawing.Point(FirstChannelBarX + (ChannelBarSpacing * i), ChannelBarTop);
                    bar.Id = reference.Key;
                    var trackBar = bar.ChannelTrackBar;
                    trackBar.Value = Math.Max(trackBar.Minimum, Math.Min(trackBar.Maximum, channel.Value));
                    bar.Visible = true;
                    shown.Add(channel.Type);
                }
                // Faders d'un autre modèle de projecteur sélectionné auparavant
                foreach (var bar in _channelBars)
                {
                    if (!shown.Contains(bar.Type)) bar.Visible = false;
                }

                // Roue de couleur : seulement si toutes les LED sélectionnées ont Rouge, Vert et Bleu
                var hasColor = SelectedLedControls.All(x => hasChannel(x, ChannelType.Red)
                    && hasChannel(x, ChannelType.Green) && hasChannel(x, ChannelType.Blue));
                _colorPicker.Visible = hasColor;
                _colorPicker.Location = new System.Drawing.Point(
                    FirstChannelBarX + ChannelBarSpacing * reference.Channels.Count + 50, ChannelBarTop);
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
                if (channel != null) channel.Value = trackBar.Value;
            }

            if (_colorPicker.Visible && SelectedLedControls.Count > 0
                && (type == ChannelType.Red || type == ChannelType.Green || type == ChannelType.Blue))
            {
                _colorPicker.Color = colorOf(SelectedLedControls.Last());
            }
        }

        /// <summary>Couleur choisie : appliquée à toutes les LED sélectionnées, faders mis à jour.</summary>
        private void ColorPicker_ColorPicked(System.Drawing.Color color)
        {
            foreach (var ledControl in SelectedLedControls)
            {
                setChannel(ledControl, ChannelType.Red, color.R);
                setChannel(ledControl, ChannelType.Green, color.G);
                setChannel(ledControl, ChannelType.Blue, color.B);
            }

            _updatingBars = true;
            try
            {
                setBar(ChannelType.Red, color.R);
                setBar(ChannelType.Green, color.G);
                setBar(ChannelType.Blue, color.B);
            }
            finally
            {
                _updatingBars = false;
            }
        }

        private void setBar(ChannelType type, int value)
        {
            var bar = _channelBars.FirstOrDefault(x => x.Type == type);
            if (bar == null) return;
            var trackBar = bar.ChannelTrackBar;
            trackBar.Value = Math.Max(trackBar.Minimum, Math.Min(trackBar.Maximum, value));
        }

        private static void setChannel(HLedControl ledControl, ChannelType type, int value)
        {
            var channel = ledControl.Led.Channels.FirstOrDefault(x => x.Type == type);
            if (channel != null) channel.Value = value;
        }

        private static bool hasChannel(HLedControl ledControl, ChannelType type)
        {
            return ledControl.Led.Channels.Any(x => x.Type == type);
        }

        private static System.Drawing.Color colorOf(HLedControl ledControl)
        {
            int value(ChannelType type) => Math.Max(0, Math.Min(255,
                ledControl.Led.Channels.FirstOrDefault(x => x.Type == type)?.Value ?? 0));
            return System.Drawing.Color.FromArgb(value(ChannelType.Red), value(ChannelType.Green), value(ChannelType.Blue));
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
