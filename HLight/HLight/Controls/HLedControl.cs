using HLight.Enums;
using System.Windows.Forms;
using System.Drawing;
using HLight.Models;
using System;
using System.Collections.Generic;
using HLight.Services;

namespace HLight
{
    /// <summary>
    /// LED dans l'univers. Trois niveaux de valeurs :
    ///  - <see cref="Led"/> : valeurs cibles (faders, scènes, animations) ;
    ///  - <see cref="OutputLed"/> : valeurs en cours de fondu vers la cible (crossfade) ;
    ///  - flash : valeurs temporaires qui remplacent la sortie tant qu'un bouton Flash est maintenu.
    /// Le Grand Master et le Blackout (<see cref="LiveOutput"/>) s'appliquent en dernier.
    /// </summary>
    public partial class HLedControl : UserControl, IThemeable
    {
        public Led Led { get; set; }
        public Led OutputLed { get; set; }
        public bool IsSelected { get; set; }

        /// <summary>
        /// Durée du crossfade quand la cible change (0 = instantané).
        /// Seuls l'intensité et la couleur sont fondues : stroboscope, programme et vitesse changent net.
        /// </summary>
        public int FadeTimeMs { get; set; } = LiveOutput.FadeTimeMs;

        private int[] _fadeFrom;
        private int[] _fadeTo;
        private long[] _fadeStartMs;

        // Couches de flash actives (la dernière ajoutée est prioritaire)
        private readonly List<KeyValuePair<object, IDictionary<ChannelType, int>>> _flashes =
            new List<KeyValuePair<object, IDictionary<ChannelType, int>>>();

        // Aperçu : la couleur de sortie est dessinée comme la lumière des LED sur la photo du projecteur
        private FixtureLight _fixtureLight;
        private Bitmap _lightBitmap;
        private Color _displayedColor = Color.Empty;

        public HLedControl()
        {
            InitializeComponent();
            // Le halo est peint dans le fond, derrière la photo et les libellés transparents
            this.DoubleBuffered = true;
            this.Disposed += (s, e) => _lightBitmap?.Dispose();
        }

        public HLedControl(Led led) : this()
        {
            this.Led = led;
            this.OutputLed = new Led()
            {
                ChannelBegin = led.ChannelBegin,
                Channels = new List<LedChannel>(),
                StoreLed = led.StoreLed,
            };
            foreach (LedChannel channel in led.Channels)
            {
                var newChannel = new LedChannel()
                {
                    ChannelNumber = channel.ChannelNumber,
                    Type = channel.Type,
                    Value = channel.Value
                };
                this.OutputLed.Channels.Add(newChannel);
            }

            var count = OutputLed.Channels.Count;
            _fadeFrom = new int[count];
            _fadeTo = new int[count];
            _fadeStartMs = new long[count];
            for (int i = 0; i < count; i++)
            {
                _fadeFrom[i] = _fadeTo[i] = OutputLed.Channels[i].Value;
            }

            _fixtureLight = FixtureLight.For(setImageByType(this.Led.StoreLed.Type));
            _lightBitmap = _fixtureLight.CreateBitmap();
            this.LebBox.Image = _lightBitmap;
            this.NameLabel.Text = led.Name;
            ChangeChannel(led.ChannelBegin);
        }

        public void ChangeName(string newName)
        {
            this.NameLabel.Text = newName;
            this.Led.Name = newName;
        }

        public void ChangeChannel(int channel)
        {
            this.ChannelLabel.Text = $"{channel.ToString()} - {channel + this.Led.StoreLed.NumberChannel - 1}";
            this.Led.ChannelBegin = channel;
        }

        public void SetSelected(bool isSelected)
        {
            this.IsSelected = isSelected;
            // Les labels (UseCustomForeColor) héritent de ForeColor
            if (isSelected)
            {
                this.BackColor = ThemeManager.Accent;
                this.ForeColor = ThemeManager.AccentText;
            }
            else
            {
                this.BackColor = ThemeManager.Palette.Canvas;
                this.ForeColor = ThemeManager.Palette.Text;
            }
        }

        public void ApplyTheme()
        {
            SetSelected(IsSelected);
        }

        /// <summary>
        /// Remplace la sortie de la LED tant que le flash est actif (sans fondu).
        /// Les canaux absents de <paramref name="values"/> gardent leur valeur courante.
        /// </summary>
        public void BeginFlash(object source, IDictionary<ChannelType, int> values)
        {
            EndFlash(source);
            _flashes.Add(new KeyValuePair<object, IDictionary<ChannelType, int>>(source, values));
        }

        /// <summary>Fin du flash : la LED revient instantanément à son état précédent.</summary>
        public void EndFlash(object source)
        {
            _flashes.RemoveAll(x => x.Key == source);
        }

        public void EndAllFlashes()
        {
            _flashes.Clear();
        }

        // Couche d'effet (chenillard, arc-en-ciel...) : sous les flashs, au-dessus des valeurs de la LED
        private bool _effectActive;
        private double _effectLevel = 1;
        private bool _effectHasColor;
        private Color _effectColor;

        public bool HasEffect => _effectActive;

        /// <summary>
        /// Effet en cours : <paramref name="level"/> (0 à 1) module l'intensité (le Dimmer, ou R/V/B
        /// si la LED n'a pas de Dimmer) ; <paramref name="color"/>, si donnée, remplace la couleur.
        /// </summary>
        public void SetEffect(double level, Color? color)
        {
            _effectActive = true;
            _effectLevel = Math.Max(0, Math.Min(1, level));
            _effectHasColor = color.HasValue;
            _effectColor = color ?? Color.Empty;
        }

        public void ClearEffect()
        {
            _effectActive = false;
            _effectLevel = 1;
            _effectHasColor = false;
        }

        /// <summary>
        /// Fait avancer le crossfade vers les valeurs cibles et met à jour l'aperçu.
        /// Appelé à intervalle régulier par la fenêtre principale.
        /// </summary>
        public void UpdateOutput(long nowMs)
        {
            for (int i = 0; i < OutputLed.Channels.Count; i++)
            {
                var output = OutputLed.Channels[i];
                var target = ClampDmx(i < Led.Channels.Count ? Led.Channels[i].Value : 0);

                if (target != _fadeTo[i])
                {
                    // Nouvelle cible : le fondu repart de la valeur actuelle (même au milieu d'un fondu)
                    _fadeFrom[i] = output.Value;
                    _fadeTo[i] = target;
                    _fadeStartMs[i] = nowMs;
                }

                if (FadeTimeMs <= 0 || !isFadeable(output.Type))
                {
                    output.Value = target;
                }
                else
                {
                    var progress = (nowMs - _fadeStartMs[i]) / (double)FadeTimeMs;
                    output.Value = progress >= 1
                        ? target
                        : _fadeFrom[i] + (int)Math.Round((target - _fadeFrom[i]) * progress);
                }
            }

            updatePreview();
        }

        /// <summary>
        /// Écrit les valeurs de sortie de la LED dans l'univers DMX (index 0 = canal DMX 1),
        /// à partir de son adresse <see cref="Led.ChannelBegin"/>.
        /// Le Grand Master ne s'applique qu'au canal Dimmer (ou à R/G/B si la LED n'a pas de Dimmer).
        /// Le Blackout met tous les canaux de la LED à 0.
        /// </summary>
        public void WriteDmx(byte[] universe)
        {
            var master = LiveOutput.GrandMaster;
            var hasDimmer = findChannel(OutputLed.Channels, ChannelType.Dimmer) != null;

            for (int i = 0; i < OutputLed.Channels.Count; i++)
            {
                var outputChannel = OutputLed.Channels[i];
                var channelNumber = outputChannel.ChannelNumber > 0 ? outputChannel.ChannelNumber : i + 1;
                var index = Led.ChannelBegin + channelNumber - 2;
                if (index < 0 || index >= universe.Length) continue;

                if (LiveOutput.Blackout)
                {
                    universe[index] = 0;
                    continue;
                }

                var value = getEffectiveValue(outputChannel);
                switch (outputChannel.Type)
                {
                    case ChannelType.Red:
                    case ChannelType.Green:
                    case ChannelType.Blue:
                        if (!hasDimmer) value = value * master / LiveOutput.MaxLevel;
                        break;
                    case ChannelType.Dimmer:
                        value = value * master / LiveOutput.MaxLevel;
                        break;
                    // Strobe, Programme, Vitesse... : valeur brute, jamais modulée par le master
                }

                universe[index] = (byte)ClampDmx(value);
            }
        }

        public void ChangeColor(int a, int r, int g, int b)
        {
            var color = Color.FromArgb(ClampDmx(a), ClampDmx(r), ClampDmx(g), ClampDmx(b));
            if (_fixtureLight == null || color == _displayedColor) return;
            _displayedColor = color;

            // Un seul bitmap réutilisé, redessiné seulement quand la couleur change
            _fixtureLight.Render(_lightBitmap, color);
            // Le fond (halo) et la photo par-dessus
            this.Invalidate(true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (_fixtureLight == null || _displayedColor.IsEmpty) return;

            FixtureLight.PaintHalo(e.Graphics, lensInControl(), this.ClientRectangle, _displayedColor);
        }

        /// <summary>Lentille du projecteur en coordonnées du contrôle (photo affichée en mode Zoom).</summary>
        private RectangleF lensInControl()
        {
            var lens = _fixtureLight.Lens;
            var box = LebBox.Bounds;
            var scale = Math.Min(box.Width / (float)_lightBitmap.Width, box.Height / (float)_lightBitmap.Height);
            var left = box.Left + (box.Width - _lightBitmap.Width * scale) / 2;
            var top = box.Top + (box.Height - _lightBitmap.Height * scale) / 2;
            return new RectangleF(left + lens.X * scale, top + lens.Y * scale, lens.Width * scale, lens.Height * scale);
        }

        /// <summary>L'aperçu reflète la sortie réelle : flash, Dimmer, Grand Master et Blackout compris.</summary>
        private void updatePreview()
        {
            var red = getEffectiveValue(ChannelType.Red);
            var green = getEffectiveValue(ChannelType.Green);
            var blue = getEffectiveValue(ChannelType.Blue);
            var dimmer = findChannel(OutputLed.Channels, ChannelType.Dimmer) == null
                ? LiveOutput.MaxLevel
                : getEffectiveValue(ChannelType.Dimmer);
            var master = LiveOutput.Blackout ? 0 : LiveOutput.GrandMaster;
            var intensity = dimmer * master / LiveOutput.MaxLevel;

            ChangeColor(255, red * intensity / 255, green * intensity / 255, blue * intensity / 255);
        }

        private int getEffectiveValue(LedChannel outputChannel)
        {
            for (int i = _flashes.Count - 1; i >= 0; i--)
            {
                if (_flashes[i].Value.TryGetValue(outputChannel.Type, out var flashValue))
                {
                    return flashValue;
                }
            }
            // Lumière principale (HLedControl.MainLight.cs) : au-dessus des effets et des scènes
            if (tryGetMainLightValue(outputChannel, out var mainValue)) return mainValue;
            if (!_effectActive) return outputChannel.Value;

            var value = outputChannel.Value;
            switch (outputChannel.Type)
            {
                case ChannelType.Red:
                case ChannelType.Green:
                case ChannelType.Blue:
                    if (_effectHasColor)
                    {
                        value = outputChannel.Type == ChannelType.Red ? _effectColor.R
                            : outputChannel.Type == ChannelType.Green ? _effectColor.G
                            : _effectColor.B;
                    }
                    if (!hasDimmer()) value = (int)Math.Round(value * _effectLevel);
                    break;
                case ChannelType.Dimmer:
                    value = (int)Math.Round(value * _effectLevel);
                    break;
            }
            return value;
        }

        private bool hasDimmer()
        {
            return findChannel(OutputLed.Channels, ChannelType.Dimmer) != null;
        }

        private int getEffectiveValue(ChannelType type)
        {
            var channel = findChannel(OutputLed.Channels, type);
            return channel == null ? 0 : ClampDmx(getEffectiveValue(channel));
        }

        private static bool isFadeable(ChannelType type)
        {
            return type == ChannelType.Dimmer
                || type == ChannelType.Red
                || type == ChannelType.Green
                || type == ChannelType.Blue;
        }

        private static LedChannel findChannel(List<LedChannel> channels, ChannelType type)
        {
            foreach (var channel in channels)
            {
                if (channel.Type == type) return channel;
            }
            return null;
        }

        private static int ClampDmx(int value)
        {
            return value < 0 ? 0 : value > 255 ? 255 : value;
        }

        private Image setImageByType(LedType type)
        {
            return AppImages.Fixture(type);
        }
    }
}
