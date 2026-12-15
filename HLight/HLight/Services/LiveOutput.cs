using System;

namespace HLight.Services
{
    /// <summary>
    /// État global de la sortie lumière, appliqué par-dessus tout le reste
    /// (scènes, animations, flash) au moment d'écrire l'univers DMX :
    ///  - Grand Master : multiplie l'intensité de toutes les LED (0 à 255) ;
    ///  - Blackout : coupe toute la sortie, instantanément et sans fondu ;
    ///  - Fondu au noir : éteint progressivement toutes les lumières et envoie tout de suite les lyres
    ///    à Pan 0 / Tilt 0, moteurs à pleine vitesse ; désactivé, les lumières reviennent progressivement
    ///    et les lyres regagnent leur position, moteurs à pleine vitesse.
    /// </summary>
    public static class LiveOutput
    {
        public const int MaxLevel = 255;

        /// <summary>Durée de fondu par cran du fader « Fondu » (1 à 100 crans → jusqu'à 5 s).</summary>
        public const int FadeMsPerStep = 50;

        /// <summary>Durée du fondu au noir (et du retour).</summary>
        public const int RestFadeMs = 3000;

        private static int _grandMaster = MaxLevel;
        private static bool _blackout;
        private static bool _rest;
        private static double _restLevel = 1;
        private static long _lastUpdateMs = -1;

        /// <summary>Levé (thread UI) quand le Grand Master ou le Blackout change.</summary>
        public static event EventHandler Changed;

        public static int GrandMaster
        {
            get { return _grandMaster; }
            set
            {
                var level = Math.Max(0, Math.Min(MaxLevel, value));
                if (level == _grandMaster) return;
                _grandMaster = level;
                Changed?.Invoke(null, EventArgs.Empty);
            }
        }

        public static bool Blackout
        {
            get { return _blackout; }
            set
            {
                if (value == _blackout) return;
                _blackout = value;
                Changed?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>Fondu au noir demandé (les lumières s'éteignent, les lyres vont à Pan 0 / Tilt 0).</summary>
        public static bool Rest
        {
            get { return _rest; }
            set
            {
                if (value == _rest) return;
                _rest = value;
                Changed?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Avancement du fondu au noir : 1 = sortie normale, 0 = tout éteint. Multiplie l'intensité ;
        /// moteurs des lyres à pleine vitesse tant qu'il est inférieur à 1.
        /// </summary>
        public static double RestLevel => _restLevel;

        /// <summary>Boucle de sortie (25 ms) : fait avancer le fondu au noir ou le retour.</summary>
        public static void Update(long nowMs)
        {
            var elapsed = _lastUpdateMs < 0 ? 0 : nowMs - _lastUpdateMs;
            _lastUpdateMs = nowMs;
            var target = _rest ? 0.0 : 1.0;
            if (_restLevel == target) return;
            var step = elapsed / (double)RestFadeMs;
            _restLevel = target < _restLevel ? Math.Max(0, _restLevel - step) : Math.Min(1, _restLevel + step);
        }

        /// <summary>
        /// Durée de fondu courante (fader « Fondu ») appliquée aux nouvelles LED.
        /// </summary>
        public static int FadeTimeMs { get; set; }

        /// <summary>
        /// Convertit une valeur du fader « Fondu » (aussi stockée dans Animation.Fader) en durée.
        /// 1 (minimum) = changement instantané, comme avant.
        /// </summary>
        public static int FadeTimeFromFader(int faderValue)
        {
            return faderValue <= 1 ? 0 : faderValue * FadeMsPerStep;
        }

        public static string FormatFadeTime(int fadeTimeMs)
        {
            return fadeTimeMs <= 0 ? "instantané" : (fadeTimeMs / 1000.0).ToString("0.00") + " s";
        }
    }
}
