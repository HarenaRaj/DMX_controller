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
        /// LED du même modèle à la même adresse DMX dont cette LED reprend la sortie
        /// (<see cref="Services.LinkedLeds"/>) : c'est elle qui écrit dans l'univers. Null : LED seule à son adresse.
        /// </summary>
        public HLedControl MirrorSource { get; set; }

        /// <summary>
        /// Dernier changement d'une valeur cible (fader, scène, animation...), horloge de la boucle de sortie.
        /// Des LED de modèles différents sur les mêmes canaux : la dernière modifiée est écrite en dernier.
        /// </summary>
        public long LastChangeMs { get; private set; }

        /// <summary>
        /// Durée du crossfade quand la cible change (0 = instantané).
        /// Seuls l'intensité, la couleur, la position (Pan / Tilt) et le zoom sont fondus :
        /// stroboscope, programme, vitesse, macros... changent net.
        /// </summary>
        public int FadeTimeMs { get; set; } = LiveOutput.FadeTimeMs;
        /// <summary>Fondu de Pan / Tilt / Zoom : un groupe Mouvements le règle sans toucher à celui des couleurs.</summary>
        public int MoveFadeTimeMs { get; set; } = LiveOutput.FadeTimeMs;

        private int[] _fadeFrom;
        private int[] _fadeTo;
        private long[] _fadeStartMs;
        // Valeur de chaque canal avant le fondu entre ambiances (point de départ des fondus par canal)
        private int[] _raw;

        // Fondu entre ambiances (LiveTransition) : ce qui sortait au rappel, mélangé vers la nouvelle ambiance
        private int _transitionGeneration = LiveTransition.Generation;
        private int[] _transitionFrom;
        private long _transitionStartMs;
        private int _transitionMs;
        private string _transitionStyle = LiveTransition.Fade;
        private double _transitionOffset;
        // Avancement de la transition (0 à 1, linéaire) et, en clignotement, la nouvelle ambiance affichée
        private double _transitionProgress = 1;
        private bool _blinkShowsNew;

        // Blanc par Temp. couleur (0 = sans, 1 à 255 = blanc à fond) : il ne fond pas, il s'allume ou s'éteint d'un coup.
        // Un fondu qui l'allume ou l'éteint passe donc par le noir du Dimmer : l'ancienne couleur descend,
        // tout change au noir, la nouvelle monte (même durée).
        private int _ctIndex = -2, _dimmerIndex = -2;
        private int[] _dipFrom;
        private long _dipStartMs;
        private int _dipMs;
        private bool _transitionDip;
        // Horloge de la dernière mise à jour (stroboscope de l'aperçu)
        private long _nowMs;

        // Couches de flash actives (la dernière ajoutée est prioritaire)
        private readonly List<KeyValuePair<object, IDictionary<ChannelType, int>>> _flashes =
            new List<KeyValuePair<object, IDictionary<ChannelType, int>>>();

        // Aperçu : la couleur de sortie est dessinée comme la lumière des LED sur la photo du projecteur
        private FixtureLight _fixtureLight;
        private Bitmap _lightBitmap;
        private Color _displayedColor = Color.Empty;

        // Lyre : petit repère de position (Pan / Tilt) et de zoom dessiné sur la photo
        private bool _hasPosition;
        private int _shownPan = -1, _shownTilt = -1, _shownZoom = -1;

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
            _raw = new int[count];
            for (int i = 0; i < count; i++)
            {
                _fadeFrom[i] = _fadeTo[i] = _raw[i] = OutputLed.Channels[i].Value;
            }

            _fixtureLight = FixtureLight.For(this.Led.StoreLed.Type);
            _lightBitmap = _fixtureLight.CreateBitmap();
            this.LebBox.Image = _lightBitmap;
            _hasPosition = findChannel(OutputLed.Channels, ChannelType.Pan) != null
                && findChannel(OutputLed.Channels, ChannelType.Tilt) != null;
            if (_hasPosition) this.LebBox.Paint += LebBox_PaintPosition;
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

        public bool HasFlash => _flashes.Count > 0;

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
            _nowMs = nowMs;
            updateTransition(nowMs);
            var dip = updateWhiteDip(nowMs);
            for (int i = 0; i < OutputLed.Channels.Count; i++)
            {
                var output = OutputLed.Channels[i];
                var target = ClampDmx(i < Led.Channels.Count ? Led.Channels[i].Value : 0);

                if (target != _fadeTo[i])
                {
                    // Nouvelle cible : le fondu repart de la valeur actuelle (même au milieu d'un fondu)
                    _fadeFrom[i] = _raw[i];
                    _fadeTo[i] = target;
                    _fadeStartMs[i] = nowMs;
                    LastChangeMs = nowMs;
                }

                int value;
                var fadeTimeMs = ChannelFilter.IsMovement(output.Type) ? MoveFadeTimeMs : FadeTimeMs;
                if (fadeTimeMs <= 0 || !isFadeable(output.Type))
                {
                    value = target;
                }
                else
                {
                    var progress = (nowMs - _fadeStartMs[i]) / (double)fadeTimeMs;
                    value = progress >= 1
                        ? target
                        : _fadeFrom[i] + (int)Math.Round((target - _fadeFrom[i]) * progress);
                }
                // Le blanc (Temp. couleur) s'allume ou s'éteint : fondu par le noir
                if (dip >= 0 && isDipChannel(output.Type)) value = dipValue(output.Type, _dipFrom[i], target, dip);
                // Transition entre ambiances par le noir : en dessous, les couleurs sont déjà à leur valeur
                // (à la fin de la transition, rien ne revient en arrière)
                if (_transitionDip && isDipChannel(output.Type))
                {
                    value = target;
                    _fadeFrom[i] = target;
                }
                _raw[i] = value;

                // Fondu entre ambiances : de ce qui sortait au rappel vers la nouvelle ambiance (qui tourne déjà)
                if (_transitionFrom != null && i < _transitionFrom.Length && isFadeable(output.Type))
                {
                    value = blendTransition(output.Type, _transitionFrom[i], value, target);
                }
                output.Value = value;
            }

            updatePreview();
        }

        /// <summary>
        /// Écrit les valeurs de sortie de la LED dans l'univers DMX (index 0 = canal DMX 1),
        /// à partir de son adresse <see cref="Led.ChannelBegin"/>.
        /// Le Grand Master ne s'applique qu'au canal Dimmer (ou à R/G/B/Blanc si la LED n'a pas de Dimmer).
        /// Le Blackout met tous les canaux de la LED à 0.
        /// </summary>
        public void WriteDmx(byte[] universe)
        {
            // Même adresse qu'une autre LED : c'est elle qui écrit (même sortie)
            if (MirrorSource != null) return;

            // Fondu au noir : l'intensité baisse progressivement ; les lyres partent tout de suite
            // à Pan 0 / Tilt 0, moteurs à pleine vitesse (aussi pendant le retour, jusqu'à la fin du fondu)
            // Niveau gardé (sauf lyres) ; LED principales allumées pendant le fondu : levé pour elles seules
            var rest = LiveOutput.RestIntensity(IsMainLight, _hasPosition);
            var parked = LiveOutput.IsParked(IsMainLight);
            var fastMotors = parked || LiveOutput.RestProgress(IsMainLight) < 1;
            var master = (int)Math.Round(LiveOutput.GrandMaster * rest);
            var hasDimmer = findChannel(OutputLed.Channels, ChannelType.Dimmer) != null;
            var fixture = Led.StoreLed?.Type ?? OutputLed.StoreLed?.Type ?? LedType.LPC007H;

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
                    case ChannelType.White:
                        if (!hasDimmer) value = value * master / LiveOutput.MaxLevel;
                        break;
                    case ChannelType.Dimmer:
                        value = value * master / LiveOutput.MaxLevel;
                        break;
                    case ChannelType.Pan:
                    case ChannelType.PanFine:
                    case ChannelType.Tilt:
                    case ChannelType.TiltFine:
                        if (parked) value = 0;
                        break;
                    case ChannelType.PanTiltSpeed:
                        // 0 = moteurs les plus rapides
                        if (fastMotors) value = 0;
                        break;
                    // Strobe, Programme, Vitesse... : valeur brute, jamais modulée par le master
                }

                // Valeur propre au modèle (ex. Strobe du Beam : 0 → « open », 1-255 → strobe 4-103)
                universe[index] = (byte)ClampDmx(FixtureDmx.ToDmx(fixture, outputChannel.Type, ClampDmx(value)));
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
            var color = baseColor();
            var red = color.R;
            var green = color.G;
            var blue = color.B;
            var dimmer = findChannel(OutputLed.Channels, ChannelType.Dimmer) == null
                ? LiveOutput.MaxLevel
                : getEffectiveValue(ChannelType.Dimmer);
            var master = LiveOutput.Blackout ? 0 : (int)Math.Round(LiveOutput.GrandMaster * LiveOutput.RestIntensity(IsMainLight, _hasPosition));
            var intensity = dimmer * master / LiveOutput.MaxLevel;
            // Stroboscope : l'aperçu clignote comme le projecteur (éteint entre deux éclairs)
            if (findChannel(OutputLed.Channels, ChannelType.Strobe) != null && Led.StoreLed != null)
            {
                var strobe = FixtureDmx.ToDmx(Led.StoreLed.Type, ChannelType.Strobe, getEffectiveValue(ChannelType.Strobe));
                if (!FixtureDmx.StrobeLit(Led.StoreLed.Type, strobe, _nowMs)) intensity = 0;
            }

            ChangeColor(255, red * intensity / 255, green * intensity / 255, blue * intensity / 255);
            updatePositionPreview();
        }

        /// <summary>Redessine le repère de position quand Pan, Tilt ou Zoom changent (fondus compris).</summary>
        private void updatePositionPreview()
        {
            if (!_hasPosition) return;
            // Fondu au noir : lyres à Pan 0 / Tilt 0
            var parked = LiveOutput.IsParked(IsMainLight);
            var pan = parked ? 0 : getEffectiveValue(ChannelType.Pan) * 256 + getEffectiveValue(ChannelType.PanFine);
            var tilt = parked ? 0 : getEffectiveValue(ChannelType.Tilt) * 256 + getEffectiveValue(ChannelType.TiltFine);
            var zoom = getEffectiveValue(ChannelType.Zoom);
            if (pan == _shownPan && tilt == _shownTilt && zoom == _shownZoom) return;
            _shownPan = pan;
            _shownTilt = tilt;
            _shownZoom = zoom;
            LebBox.Invalidate();
        }

        /// <summary>
        /// Repère dans le coin haut-droit de la photo, comme le pavé de position du panneau des faders :
        /// Pan en horizontal, Tilt en vertical (0 en haut à gauche) ; la tache montre l'ouverture du zoom.
        /// </summary>
        private void LebBox_PaintPosition(object sender, PaintEventArgs e)
        {
            if (_shownPan < 0 || _lightBitmap == null) return;

            // Photo affichée en mode Zoom : centrée, proportions gardées
            var box = LebBox.ClientSize;
            var scale = Math.Min(box.Width / (float)_lightBitmap.Width, box.Height / (float)_lightBitmap.Height);
            var imageLeft = (box.Width - _lightBitmap.Width * scale) / 2;
            var imageTop = (box.Height - _lightBitmap.Height * scale) / 2;
            var size = Math.Max(16f, _lightBitmap.Width * scale * 0.26f);
            var area = new RectangleF(imageLeft + _lightBitmap.Width * scale - size, imageTop, size, size);

            var g = e.Graphics;
            var smoothing = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var background = new SolidBrush(Color.FromArgb(190, 25, 25, 25))) g.FillRectangle(background, area);
            using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255)))
            {
                g.DrawLine(pen, area.X + size / 2, area.Top + 1, area.X + size / 2, area.Bottom - 1);
                g.DrawLine(pen, area.Left + 1, area.Y + size / 2, area.Right - 1, area.Y + size / 2);
            }
            using (var pen = new Pen(Color.FromArgb(140, 140, 140))) g.DrawRectangle(pen, area.X, area.Y, size - 1, size - 1);

            var inset = 3f;
            var x = area.X + inset + (size - 2 * inset) * _shownPan / 65535f;
            var y = area.Y + inset + (size - 2 * inset) * _shownTilt / 65535f;
            // Zoom 0 = faisceau large, 255 = serré
            var radius = 1.5f + size * 0.28f * (255 - _shownZoom) / 255f;
            var spot = new RectangleF(x - radius, y - radius, radius * 2, radius * 2);
            var lit = !_displayedColor.IsEmpty && _displayedColor.R + _displayedColor.G + _displayedColor.B > 0;
            var clip = g.Clip;
            g.SetClip(RectangleF.Inflate(area, -1, -1));
            if (lit)
            {
                using (var brush = new SolidBrush(Color.FromArgb(170, _displayedColor.R, _displayedColor.G, _displayedColor.B)))
                {
                    g.FillEllipse(brush, spot);
                }
            }
            using (var pen = new Pen(Color.FromArgb(160, 255, 255, 255))) g.DrawEllipse(pen, spot);
            using (var dot = new SolidBrush(Color.White)) g.FillEllipse(dot, x - 1.5f, y - 1.5f, 3, 3);
            g.Clip = clip;
            g.SmoothingMode = smoothing;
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
                case ChannelType.White:
                    // Effet coloré : le blanc délaverait sa couleur
                    if (_effectHasColor) value = 0;
                    if (!hasDimmer()) value = (int)Math.Round(value * _effectLevel);
                    break;
                case ChannelType.ColorTemperature:
                    // Blanc froid à chaud : coupé aussi sous un effet coloré
                    if (_effectHasColor) value = 0;
                    break;
                case ChannelType.Hue:
                case ChannelType.Saturation:
                    // Mode HSI : la couleur de l'effet en teinte / saturation
                    if (_effectHasColor)
                    {
                        LedColors.ToHueSaturation(_effectColor, out var hue, out var saturation);
                        value = outputChannel.Type == ChannelType.Hue ? hue : saturation;
                    }
                    break;
                case ChannelType.Dimmer:
                    value = (int)Math.Round(value * _effectLevel);
                    break;
            }
            return value;
        }

        /// <summary>
        /// Couleur de sortie avant intensité : Teinte / Saturation (mode HSI),
        /// sinon Rouge / Vert / Bleu avec le Blanc et la Temp. couleur (blanc froid à chaud) ajoutés.
        /// </summary>
        private Color baseColor()
        {
            if (findChannel(OutputLed.Channels, ChannelType.Hue) != null)
            {
                return LedColors.FromHueSaturation(getEffectiveValue(ChannelType.Hue), getEffectiveValue(ChannelType.Saturation));
            }
            return LedColors.Mix(getEffectiveValue(ChannelType.Red), getEffectiveValue(ChannelType.Green),
                getEffectiveValue(ChannelType.Blue), getEffectiveValue(ChannelType.White),
                getEffectiveValue(ChannelType.ColorTemperature));
        }

        private bool hasDimmer()
        {
            return findChannel(OutputLed.Channels, ChannelType.Dimmer) != null;
        }

        private int getEffectiveValue(ChannelType type)
        {
            // Même adresse qu'une autre LED : l'aperçu montre ce qu'elle envoie réellement
            var source = MirrorSource;
            if (source != null && source != this && source.MirrorSource == null) return source.getEffectiveValue(type);

            var channel = findChannel(OutputLed.Channels, type);
            return channel == null ? 0 : ClampDmx(getEffectiveValue(channel));
        }

        /// <summary>
        /// Transition entre ambiances : une nouvelle transition garde ce que la LED envoie à cet instant comme départ
        /// (avec son type et, balayage ou un par un, le moment où cette LED change).
        /// </summary>
        private void updateTransition(long nowMs)
        {
            var generation = LiveTransition.Generation;
            if (generation != _transitionGeneration)
            {
                _transitionGeneration = generation;
                _transitionMs = LiveTransition.DurationMs;
                _transitionStyle = LiveTransition.Style;
                _transitionOffset = LiveTransition.OffsetOf(Led.Key);
                _transitionStartMs = nowMs;
                _transitionFrom = null;
                _transitionDip = false;
                if (_transitionMs > 0)
                {
                    _transitionFrom = new int[OutputLed.Channels.Count];
                    for (int i = 0; i < _transitionFrom.Length; i++) _transitionFrom[i] = OutputLed.Channels[i].Value;
                    // Le blanc (Temp. couleur) d'avant et celui de la nouvelle ambiance diffèrent : la transition passe par le noir,
                    // et c'est la seule (un passage par le noir entre deux pas, en cours ou à venir, la doublerait)
                    findDipChannels();
                    if (_ctIndex >= 0 && _dimmerIndex >= 0
                        && _transitionStyle != LiveTransition.DipToBlack && _transitionStyle != LiveTransition.WhiteFlash
                        && _transitionStyle != LiveTransition.Blink)
                    {
                        var ctTarget = ClampDmx(_ctIndex < Led.Channels.Count ? Led.Channels[_ctIndex].Value : 0);
                        _transitionDip = (_transitionFrom[_ctIndex] == 0) != (ctTarget == 0);
                        if (_transitionDip) _dipFrom = null;
                    }
                }
            }
            if (_transitionFrom == null) return;
            var progress = (nowMs - _transitionStartMs) / (double)_transitionMs;
            if (progress >= 1)
            {
                _transitionFrom = null;
                _transitionDip = false;
                _transitionProgress = 1;
                return;
            }
            _transitionProgress = Math.Max(0, progress);
            if (_transitionStyle == LiveTransition.Blink)
            {
                // Une bascule toutes les ~150 ms ; la nouvelle ambiance reste allumée de plus en plus longtemps
                var flashes = Math.Max(3, (int)Math.Round(_transitionMs / 150.0));
                var cycle = _transitionProgress * flashes;
                _blinkShowsNew = cycle - Math.Floor(cycle) < _transitionProgress;
            }
        }

        /// <summary>
        /// Fondu par le noir quand le blanc (Temp. couleur) s'allume ou s'éteint : démarre quand sa cible passe
        /// de 0 à une valeur ou l'inverse (fondu des couleurs en cours). Renvoie son avancement (0 à 1), −1 s'il n'y en a pas.
        /// Prépare aussi le même passage par le noir pour la transition entre ambiances.
        /// </summary>
        private double updateWhiteDip(long nowMs)
        {
            findDipChannels();
            if (_ctIndex < 0 || _dimmerIndex < 0) return -1;
            var ctTarget = ClampDmx(_ctIndex < Led.Channels.Count ? Led.Channels[_ctIndex].Value : 0);
            // Pendant une transition qui passe déjà par le noir : pas de second passage
            if (FadeTimeMs > 0 && !_transitionDip && ctTarget != _fadeTo[_ctIndex] && (_raw[_ctIndex] == 0) != (ctTarget == 0))
            {
                _dipFrom = (int[])_raw.Clone();
                _dipStartMs = nowMs;
                _dipMs = FadeTimeMs;
            }
            if (_dipFrom == null) return -1;
            var progress = (nowMs - _dipStartMs) / (double)_dipMs;
            if (progress >= 1)
            {
                _dipFrom = null;
                return -1;
            }
            return Math.Max(0, progress);
        }

        private void findDipChannels()
        {
            if (_ctIndex != -2) return;
            _ctIndex = OutputLed.Channels.FindIndex(x => x.Type == ChannelType.ColorTemperature);
            _dimmerIndex = OutputLed.Channels.FindIndex(x => x.Type == ChannelType.Dimmer);
        }

        /// <summary>Canaux qui passent par le noir : le Dimmer descend puis remonte, les couleurs changent au noir.</summary>
        private static bool isDipChannel(ChannelType type)
        {
            return type == ChannelType.Dimmer || type == ChannelType.Red || type == ChannelType.Green || type == ChannelType.Blue
                || type == ChannelType.White || type == ChannelType.ColorTemperature || type == ChannelType.Hue || type == ChannelType.Saturation;
        }

        // Passage par le noir : descente jusqu'à DipDown, noir jusqu'à DipUp, remontée. Sous DipFloor le Dimmer coupe net :
        // les LED clignotent sur les valeurs très basses, on ne s'y attarde pas.
        private const double DipDown = 0.45, DipUp = 0.55;
        private const int DipFloor = 26;

        /// <summary>
        /// Valeur au point <paramref name="progress"/> (0 à 1) d'un passage par le noir de <paramref name="from"/> à <paramref name="to"/> :
        /// le Dimmer descend (linéaire) puis coupe sous ~10 %, reste au noir, repart de ~10 % ; les couleurs changent
        /// au début du noir (le projecteur a le temps de changer dans le noir).
        /// </summary>
        private static int dipValue(ChannelType type, int from, int to, double progress)
        {
            // Couleurs : au moment où un Dimmer à fond est coupé (plus tôt, il l'est déjà)
            if (type != ChannelType.Dimmer) return progress < DipDown * (1 - DipFloor / 255.0) ? from : to;
            if (progress < DipDown) return dipLevel(from, 1 - progress / DipDown);
            if (progress < DipUp) return 0;
            return dipLevel(to, (progress - DipUp) / (1 - DipUp));
        }

        private static int dipLevel(int full, double share)
        {
            var value = (int)Math.Round(full * Math.Max(0, Math.Min(1, share)));
            return value < DipFloor ? 0 : value;
        }

        /// <summary>
        /// Valeur d'un canal pendant la transition, de <paramref name="from"/> (au rappel) à <paramref name="to"/>
        /// (la nouvelle ambiance, fondus compris) ; <paramref name="target"/> : sa valeur visée.
        /// </summary>
        private int blendTransition(ChannelType type, int from, int to, int target)
        {
            var p = _transitionProgress;
            var movement = type == ChannelType.Pan || type == ChannelType.Tilt || type == ChannelType.Zoom;
            switch (_transitionStyle)
            {
                case LiveTransition.DipToBlack:
                    // Les lyres se placent pendant le noir (du quart aux trois quarts)
                    if (movement) return mix(from, to, LiveTransition.Ease((p - 0.25) / 0.5));
                    if (_dimmerIndex >= 0 && isDipChannel(type)) return dipValue(type, from, to, p);
                    if (isIntensity(type))
                    {
                        return p < 0.5
                            ? (int)Math.Round(from * (1 - LiveTransition.Ease(p * 2)))
                            : (int)Math.Round(to * LiveTransition.Ease(p * 2 - 1));
                    }
                    // Couleur : elle change pendant le noir
                    return p < 0.5 ? from : to;
                case LiveTransition.WhiteFlash:
                    if (movement) return mix(from, to, LiveTransition.Ease(p));
                    const double peak = 0.1;
                    var white = flashValue(type, from);
                    return p < peak
                        ? mix(from, white, p / peak)
                        : mix(white, to, LiveTransition.Ease((p - peak) / (1 - peak)));
                case LiveTransition.Blink:
                    if (movement) return mix(from, to, LiveTransition.Ease(p));
                    return _blinkShowsNew ? to : from;
                default:
                    // Fondu (fenêtre = toute la durée) ou chacun son tour
                    var window = LiveTransition.WindowOf(_transitionStyle);
                    var start = _transitionOffset * (1 - window);
                    var local = (p - start) / window;
                    // Blanc (Temp. couleur) allumé ou éteint : par le noir, vers la valeur visée (sans second passage par le noir)
                    if (_transitionDip && isDipChannel(type)) return dipValue(type, from, target, Math.Max(0, Math.Min(1, local)));
                    return mix(from, to, LiveTransition.Ease(local));
            }
        }

        private static int mix(int from, int to, double amount)
        {
            amount = Math.Max(0, Math.Min(1, amount));
            return from + (int)Math.Round((to - from) * amount);
        }

        /// <summary>Canal qui fait l'intensité : le Dimmer, ou Rouge / Vert / Bleu / Blanc si la LED n'en a pas.</summary>
        private bool isIntensity(ChannelType type)
        {
            if (findChannel(OutputLed.Channels, ChannelType.Dimmer) != null) return type == ChannelType.Dimmer;
            return type == ChannelType.Red || type == ChannelType.Green || type == ChannelType.Blue || type == ChannelType.White;
        }

        /// <summary>Valeur du canal au sommet du flash blanc (tout à fond, sans couleur).</summary>
        private static int flashValue(ChannelType type, int from)
        {
            switch (type)
            {
                case ChannelType.Dimmer:
                case ChannelType.Red:
                case ChannelType.Green:
                case ChannelType.Blue:
                case ChannelType.White:
                    return 255;
                case ChannelType.Saturation:
                case ChannelType.ColorTemperature:
                    return 0;
                default:
                    return from;
            }
        }

        private static bool isFadeable(ChannelType type)
        {
            return type == ChannelType.Dimmer
                || type == ChannelType.Red
                || type == ChannelType.Green
                || type == ChannelType.Blue
                || type == ChannelType.White
                || type == ChannelType.ColorTemperature
                || type == ChannelType.Hue
                || type == ChannelType.Saturation
                || type == ChannelType.Pan
                || type == ChannelType.Tilt
                || type == ChannelType.Zoom;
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
    }
}
