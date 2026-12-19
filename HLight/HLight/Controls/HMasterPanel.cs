using HLight.Enums;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Panneau toujours visible avec les commandes générales du show :
    /// Grand Master, Vitesse des scènes auto et des animations, durée de Fondu, Blackout,
    /// lumière principale et effets (avec leur propre vitesse).
    /// </summary>
    public class HMasterPanel : Panel, IThemeable
    {
        private const int BarWidth = 100;

        public HTrackBar GrandMasterBar { get; }
        public HTrackBar SpeedBar { get; }
        public HTrackBar FadeBar { get; }

        /// <summary>
        /// Vitesse des effets, séparée du fader Vitesse : celui-ci suit l'animation du groupe sélectionné,
        /// les deux se seraient modifiés l'un l'autre.
        /// </summary>
        public TrackBar EffectSpeedBar { get; }

        /// <summary>Lumière principale : froid / chaud / éteint, intensité, LED concernées.</summary>
        public HMainLightPanel MainLights { get; }

        /// <summary>Tap tempo / BPM et synchro des scènes, animations et effets.</summary>
        public HTempoPanel Tempo { get; }

        private readonly Label _titleLabel;
        private readonly NoFocusButton _blackoutButton;
        private readonly NoFocusButton _restButton;
        private readonly Label _helpLabel;
        private readonly Label _effectsTitle;
        private readonly Label _effectsHint;
        private readonly Label _effectSpeedLabel;
        private readonly Dictionary<EffectType, NoFocusButton> _effectButtons = new Dictionary<EffectType, NoFocusButton>();
        private readonly NoFocusButton _stopEffectsButton;

        /// <summary>Bouton d'effet cliqué (la fenêtre choisit les LED concernées).</summary>
        public event Action<EffectType> EffectClicked;

        /// <summary>« Arrêter les effets » cliqué.</summary>
        public event EventHandler StopEffectsClicked;

        /// <summary>Lien « Tous les raccourcis clavier » cliqué.</summary>
        public event EventHandler ShortcutsHelpClicked;

        public HMasterPanel()
        {
            Width = BarWidth * 3 + 20;
            Padding = new Padding(10, 0, 10, 0);
            // Fenêtre basse : le panneau défile plutôt que de couper les effets
            AutoScroll = true;

            _titleLabel = new Label
            {
                Text = "MASTER",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Location = new Point(10, 8),
                AutoSize = true
            };

            GrandMasterBar = createBar(ChannelType.MasterDimmer, 10, 0, LiveOutput.MaxLevel, LiveOutput.GrandMaster);
            GrandMasterBar.ChannelTrackBar.ValueChanged += (s, e) =>
            {
                LiveOutput.GrandMaster = GrandMasterBar.ChannelTrackBar.Value;
                updateLabels();
            };

            SpeedBar = createBar(ChannelType.MasterSpeed, 10 + BarWidth, 100, 5000, 5000);
            SpeedBar.ChannelTrackBar.ValueChanged += (s, e) => updateLabels();

            FadeBar = createBar(ChannelType.Fader, 10 + BarWidth * 2, 1, 100, 1);
            FadeBar.ChannelTrackBar.RightToLeft = RightToLeft.Yes;
            FadeBar.ChannelTrackBar.ValueChanged += (s, e) => updateLabels();

            _blackoutButton = new NoFocusButton
            {
                Location = new Point(10, GrandMasterBar.Bottom + 12),
                Size = new Size(BarWidth * 3, 64),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 14F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _blackoutButton.Click += (s, e) => LiveOutput.Blackout = !LiveOutput.Blackout;

            // Fondu au noir : extinction progressive et lyres à Pan 0 / Tilt 0 (voir LiveOutput.Rest)
            _restButton = new NoFocusButton
            {
                Location = new Point(10, _blackoutButton.Bottom + 8),
                Size = new Size(BarWidth * 3, 40),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _restButton.Click += (s, e) => LiveOutput.ToggleRest();
            // Clic droit : niveau gardé pendant le fondu (mémorisé sur ce PC)
            LiveOutput.RestFloorPercent = Properties.Settings.Default.RestFloorPercent;
            _restButton.ContextMenuStrip = createRestFloorMenu();

            MainLights = new HMainLightPanel(BarWidth * 3)
            {
                Location = new Point(10, _restButton.Bottom + 14)
            };

            Tempo = new HTempoPanel(BarWidth * 3)
            {
                Location = new Point(10, MainLights.Bottom + 14)
            };

            // Effets : 2 × 2 boutons + arrêt
            _effectsTitle = new Label
            {
                Text = "EFFETS",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Location = new Point(10, Tempo.Bottom + 14),
                AutoSize = true
            };
            var effectsTop = _effectsTitle.Bottom + 6;
            var effectWidth = (BarWidth * 3 - 8) / 2;
            var types = new[] { EffectType.Chase, EffectType.Rainbow, EffectType.Strobe, EffectType.Breathe };
            for (int i = 0; i < types.Length; i++)
            {
                var type = types[i];
                var button = new NoFocusButton
                {
                    Location = new Point(10 + (i % 2) * (effectWidth + 8), effectsTop + (i / 2) * 44),
                    Size = new Size(effectWidth, 38),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                    Text = $"{LiveEffects.GetName(type)} ({KeyboardShortcuts.KeyName(KeyboardShortcuts.EffectKeys[type])})",
                    Cursor = Cursors.Hand
                };
                button.Click += (s, e) => EffectClicked?.Invoke(type);
                _effectButtons[type] = button;
                Controls.Add(button);
            }
            // Même échelle que le fader Vitesse (en haut / à droite = plus rapide)
            var effectSpeedTop = effectsTop + 2 * 44;
            _effectSpeedLabel = new Label
            {
                Location = new Point(10, effectSpeedTop),
                Size = new Size(BarWidth * 3, 18),
                Font = new Font("Segoe UI", 9F)
            };
            EffectSpeedBar = new TrackBar
            {
                AutoSize = false,
                Location = new Point(10, _effectSpeedLabel.Bottom),
                Size = new Size(BarWidth * 3, 30),
                Minimum = 100,
                Maximum = 5000,
                Value = 5000,
                SmallChange = 50,
                LargeChange = 250,
                TickStyle = TickStyle.None
            };
            EffectSpeedBar.ValueChanged += (s, e) => updateLabels();
            _stopEffectsButton = new NoFocusButton
            {
                Location = new Point(10, EffectSpeedBar.Bottom + 6),
                Size = new Size(BarWidth * 3, 32),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5F),
                Text = $"Arrêter les effets ({KeyboardShortcuts.KeyName(KeyboardShortcuts.StopEffects)})",
                Cursor = Cursors.Hand
            };
            _stopEffectsButton.Click += (s, e) => StopEffectsClicked?.Invoke(this, EventArgs.Empty);
            _effectsHint = new Label
            {
                Location = new Point(10, _stopEffectsButton.Bottom + 4),
                Size = new Size(BarWidth * 3, 50),
                Font = new Font("Segoe UI", 8.5F),
                Text = "Sur les LED sélectionnées, sinon le groupe sélectionné, sinon toutes. Vitesse : curseur ci-dessus, ou le tempo si la synchro est active."
            };

            // Liste complète dans l'aide F1 ; les boutons affichent déjà leur touche
            _helpLabel = new LinkLabel
            {
                Location = new Point(10, _effectsHint.Bottom + 14),
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5F),
                Text = "Tous les raccourcis clavier (F1)",
                LinkBehavior = LinkBehavior.HoverUnderline
            };
            ((LinkLabel)_helpLabel).LinkClicked += (s, e) => ShortcutsHelpClicked?.Invoke(this, EventArgs.Empty);

            Controls.Add(_titleLabel);
            Controls.Add(GrandMasterBar);
            Controls.Add(SpeedBar);
            Controls.Add(FadeBar);
            Controls.Add(_blackoutButton);
            Controls.Add(_restButton);
            Controls.Add(MainLights);
            Controls.Add(Tempo);
            Controls.Add(_helpLabel);
            Controls.Add(_effectsTitle);
            Controls.Add(_effectSpeedLabel);
            Controls.Add(EffectSpeedBar);
            Controls.Add(_stopEffectsButton);
            Controls.Add(_effectsHint);

            applyHints();
            LiveOutput.Changed += LiveOutput_Changed;
            LiveEffects.Changed += LiveEffects_Changed;
            // « au tempo » / durée du pas des effets
            foreach (var clock in LiveTempo.Clocks) clock.Changed += (s, e) => updateLabels();
            LiveTempo.TargetChanged += (s, e) => updateLabels();
            updateLabels();
            updateBlackoutButton();
            updateEffectButtons();
        }

        /// <summary>Durée de fondu choisie avec le fader « Fondu ».</summary>
        public int FadeTimeMs => LiveOutput.FadeTimeFromFader(FadeBar.ChannelTrackBar.Value);

        /// <summary>Pas de base des effets (ms) selon leur curseur de vitesse (à droite = plus rapide).</summary>
        public int EffectStepMs => Math.Abs(EffectSpeedBar.Value - EffectSpeedBar.Maximum - EffectSpeedBar.Minimum);

        public void ApplyTheme()
        {
            _helpLabel.ForeColor = ThemeManager.Palette.MutedText;
            ((LinkLabel)_helpLabel).LinkColor = ThemeManager.Accent;
            ((LinkLabel)_helpLabel).ActiveLinkColor = ThemeManager.Accent;
            _effectsHint.ForeColor = ThemeManager.Palette.MutedText;
            updateBlackoutButton();
            updateEffectButtons();
        }

        private void applyHints()
        {
            Hints.Set(GrandMasterBar, "Grand Master : intensité générale de toutes les LED");
            Hints.Set(_restButton, $"Fondu au noir (touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.Rest)}) : les lumières baissent en {LiveOutput.RestFadeMs / 1000} s jusqu'au niveau gardé\n" +
                "(clic droit pour le choisir), les animations se figent et les lyres s'éteignent et partent à Pan 0 / Tilt 0.\n" +
                "Lumière principale allumée pendant le fondu : seules les LED principales reviennent ; encore V : elles aussi repartent au noir.\n" +
                "Encore une fois : les lumières reviennent progressivement, les animations reprennent, les lyres regagnent leur position.\n" +
                "Le Blackout (B), lui, coupe tout instantanément.");
            Hints.Set(SpeedBar, "Vitesse de la lecture auto des scènes et de l'animation du groupe sélectionné\n(en haut = plus rapide)");
            Hints.Set(EffectSpeedBar, "Vitesse des effets (à droite = plus rapide)\nIndépendante du fader Vitesse des scènes et animations");
            Hints.Set(FadeBar, "Fondu : durée de la transition quand une scène ou une couleur change\n(en bas = instantané)");
            Hints.Set(_blackoutButton, $"Couper toute la lumière (touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.Blackout)})\n" +
                $"{KeyboardShortcuts.KeyName(KeyboardShortcuts.PanicBlackout)} : blackout immédiat");
            Hints.Set(_effectButtons[EffectType.Chase], "Chenillard : les LED s'allument tour à tour, de gauche à droite\nModule la couleur ou la scène en cours");
            Hints.Set(_effectButtons[EffectType.Rainbow], "Arc-en-ciel : les couleurs défilent d'une LED à l'autre\nL'intensité reste celle du Dimmer");
            Hints.Set(_effectButtons[EffectType.Strobe], "Stroboscope : flashs courts (1 à 20 par seconde selon la vitesse des effets)");
            Hints.Set(_effectButtons[EffectType.Breathe], "Respiration : l'intensité monte et descend doucement");
            Hints.Set(_stopEffectsButton, "Arrêter tous les effets : les LED reviennent à leurs valeurs");
        }

        private void LiveEffects_Changed(object sender, EventArgs e)
        {
            updateEffectButtons();
        }

        /// <summary>Effet en cours : bouton allumé (couleur d'accent).</summary>
        private void updateEffectButtons()
        {
            var palette = ThemeManager.Palette;
            foreach (var entry in _effectButtons)
            {
                var running = LiveEffects.IsRunning(entry.Key);
                var button = entry.Value;
                button.BackColor = running ? ThemeManager.Accent : palette.Surface;
                button.ForeColor = running ? ThemeManager.AccentText : palette.Text;
                button.FlatAppearance.BorderColor = running ? ThemeManager.Accent : palette.Border;
                button.FlatAppearance.BorderSize = 1;
            }
            _stopEffectsButton.Enabled = LiveEffects.IsAnyRunning;
            _stopEffectsButton.BackColor = palette.Surface;
            _stopEffectsButton.ForeColor = palette.Text;
            _stopEffectsButton.FlatAppearance.BorderColor = palette.Border;
        }

        private HTrackBar createBar(ChannelType type, int x, int minimum, int maximum, int value)
        {
            var bar = new HTrackBar
            {
                Location = new Point(x, 36),
                Name = "Master" + type,
                AutoSize = false,
                Type = type
            };
            bar.ChannelTrackBar.Minimum = minimum;
            bar.ChannelTrackBar.Maximum = maximum;
            bar.ChannelTrackBar.Value = value;
            bar.ChannelTrackBar.LargeChange = 15;
            bar.ChannelLabel.Text = ChanneTypeString.GetString(type);
            return bar;
        }

        private void updateLabels()
        {
            var percent = GrandMasterBar.ChannelTrackBar.Value * 100 / LiveOutput.MaxLevel;
            // Deux lignes au plus : « Grand Master » passerait sur deux lignes et couperait le pourcentage
            GrandMasterBar.ChannelLabel.Text = $"Master\n{percent} %";
            FadeBar.ChannelLabel.Text = $"{ChanneTypeString.GetString(ChannelType.Fader)}\n{LiveOutput.FormatFadeTime(FadeTimeMs)}";
            // Synchro tempo : le fader Vitesse est sans effet, on montre le tempo tapé à la place
            var speed = SpeedBar.ChannelTrackBar;
            SpeedBar.ChannelLabel.Text = LiveTempo.Target.IsDriving
                ? $"Vitesse\n{LiveTempo.Target.FormatBpm()}"
                : $"Vitesse\n{Math.Abs(speed.Value - speed.Maximum - speed.Minimum) / 1000.0:0.00} s";
            if (_effectSpeedLabel != null)
            {
                _effectSpeedLabel.Text = LiveTempo.Colors.IsDriving
                    ? $"Vitesse des effets : au tempo des couleurs ({LiveTempo.Colors.FormatBpm()})"
                    : $"Vitesse des effets : pas {EffectStepMs / 1000.0:0.00} s";
            }
        }

        private void LiveOutput_Changed(object sender, EventArgs e)
        {
            if (GrandMasterBar.ChannelTrackBar.Value != LiveOutput.GrandMaster)
            {
                GrandMasterBar.ChannelTrackBar.Value = LiveOutput.GrandMaster;
            }
            updateBlackoutButton();
        }

        private void updateBlackoutButton()
        {
            if (LiveOutput.Blackout)
            {
                _blackoutButton.Text = "BLACKOUT ACTIF (B)";
                _blackoutButton.BackColor = Color.FromArgb(200, 30, 30);
                _blackoutButton.ForeColor = Color.White;
                _blackoutButton.FlatAppearance.BorderColor = Color.FromArgb(150, 0, 0);
            }
            else
            {
                _blackoutButton.Text = "Blackout (B)";
                _blackoutButton.BackColor = ThemeManager.Palette.Surface;
                _blackoutButton.ForeColor = Color.FromArgb(200, 30, 30);
                _blackoutButton.FlatAppearance.BorderColor = Color.FromArgb(200, 30, 30);
            }
            _blackoutButton.FlatAppearance.BorderSize = 2;
            updateRestButton();
        }

        private static readonly int[] RestFloorChoices = { 0, 5, 10, 15, 20, 25, 30, 40, 50 };

        private ContextMenuStrip createRestFloorMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem("Niveau gardé pendant le fondu au noir") { Enabled = false });
            foreach (var percent in RestFloorChoices)
            {
                var item = new ToolStripMenuItem(percent == 0 ? "0 % (noir complet)" : $"{percent} %") { Tag = percent };
                item.Click += (s, e) =>
                {
                    LiveOutput.RestFloorPercent = percent;
                    Properties.Settings.Default.RestFloorPercent = percent;
                    Properties.Settings.Default.Save();
                };
                menu.Items.Add(item);
            }
            menu.Opening += (s, e) =>
            {
                foreach (var item in menu.Items.OfType<ToolStripMenuItem>())
                {
                    if (item.Tag is int percent) item.Checked = percent == LiveOutput.RestFloorPercent;
                }
            };
            return menu;
        }

        private void updateRestButton()
        {
            var key = KeyboardShortcuts.KeyName(KeyboardShortcuts.Rest);
            var palette = ThemeManager.Palette;
            var floor = LiveOutput.RestFloorPercent > 0 ? $"{LiveOutput.RestFloorPercent} %" : "NOIR";
            if (LiveOutput.MainLightsLifted)
            {
                _restButton.Text = $"{floor} · SAUF LUMIÈRE PRINCIPALE ({key})";
                _restButton.BackColor = palette.Text;
                _restButton.ForeColor = palette.Surface;
                _restButton.FlatAppearance.BorderColor = ThemeManager.Accent;
            }
            else if (LiveOutput.Rest)
            {
                _restButton.Text = $"AU NOIR {(LiveOutput.RestFloorPercent > 0 ? floor + " " : "")}· ANIMATIONS FIGÉES ({key})";
                _restButton.BackColor = palette.Text;
                _restButton.ForeColor = palette.Surface;
                _restButton.FlatAppearance.BorderColor = palette.Text;
            }
            else
            {
                _restButton.Text = $"Fondu au noir ({key})";
                _restButton.BackColor = palette.Surface;
                _restButton.ForeColor = palette.Text;
                _restButton.FlatAppearance.BorderColor = palette.Border;
            }
            _restButton.FlatAppearance.BorderSize = 2;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                LiveOutput.Changed -= LiveOutput_Changed;
                LiveEffects.Changed -= LiveEffects_Changed;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Bouton qui ne prend jamais le focus : sinon la barre Espace (pause des animations)
    /// le déclencherait aussi.
    /// </summary>
    public class NoFocusButton : Button
    {
        public NoFocusButton()
        {
            SetStyle(ControlStyles.Selectable, false);
        }
    }
}
