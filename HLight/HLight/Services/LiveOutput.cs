using System;

namespace HLight.Services
{
    /// <summary>
    /// État global de la sortie lumière, appliqué par-dessus tout le reste
    /// (scènes, animations, flash) au moment d'écrire l'univers DMX :
    ///  - Grand Master : multiplie l'intensité de toutes les LED (0 à 255) ;
    ///  - Blackout : coupe toute la sortie, instantanément et sans fondu ;
    ///  - Fondu au noir : baisse progressivement les lumières jusqu'au niveau gardé
    ///    (<see cref="RestFloorPercent"/>, les lyres s'éteignent complètement), fige les animations
    ///    et envoie tout de suite les lyres à Pan 0 / Tilt 0, moteurs à pleine vitesse ; désactivé,
    ///    les lumières reviennent progressivement, les animations reprennent et les lyres regagnent
    ///    leur position. Allumer la lumière principale pendant le fondu le lève pour les seules LED
    ///    principales ; V le remet alors sur toutes.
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
        private static bool _mainLightsLifted;
        private static double _mainRestLevel = 1;
        private static int _restFloorPercent = 15;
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
                _mainLightsLifted = false;
                Changed?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Touche V et bouton « Fondu au noir » : active ou lève le fondu ; s'il est levé pour les seules
        /// LED principales, le remet sur toutes.
        /// </summary>
        public static void ToggleRest()
        {
            if (_rest && _mainLightsLifted)
            {
                _mainLightsLifted = false;
                Changed?.Invoke(null, EventArgs.Empty);
                return;
            }
            Rest = !_rest;
        }

        /// <summary>Fondu au noir actif mais levé pour les LED principales (allumées pendant le fondu).</summary>
        public static bool MainLightsLifted => _rest && _mainLightsLifted;

        /// <summary>Lumière principale allumée pendant le fondu au noir : seules les LED principales reviennent.</summary>
        public static void LiftRestForMainLights()
        {
            if (!_rest || _mainLightsLifted) return;
            _mainLightsLifted = true;
            Changed?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>Animations, lecture auto et effets figés (fondu au noir) ; ils reprennent où ils étaient.</summary>
        public static bool AnimationsFrozen => _rest;

        /// <summary>Niveau gardé pendant le fondu au noir, en % (0 : noir complet). Les lyres s'éteignent toujours.</summary>
        public static int RestFloorPercent
        {
            get { return _restFloorPercent; }
            set
            {
                var percent = Math.Max(0, Math.Min(MaxRestFloorPercent, value));
                if (percent == _restFloorPercent) return;
                _restFloorPercent = percent;
                Changed?.Invoke(null, EventArgs.Empty);
            }
        }

        public const int MaxRestFloorPercent = 50;

        /// <summary>Lyres envoyées à Pan 0 / Tilt 0 (pas les LED principales quand le fondu est levé pour elles).</summary>
        public static bool IsParked(bool mainLight) => _rest && !(mainLight && _mainLightsLifted);

        /// <summary>Avancement du fondu pour cette LED : 1 = sortie normale, 0 = fondu complet.</summary>
        public static double RestProgress(bool mainLight) => mainLight ? _mainRestLevel : _restLevel;

        /// <summary>
        /// Multiplicateur d'intensité du fondu au noir pour cette LED : descend jusqu'au niveau gardé,
        /// jusqu'à 0 pour une lyre (<paramref name="movingHead"/>), qui part au repos.
        /// </summary>
        public static double RestIntensity(bool mainLight, bool movingHead)
        {
            var progress = RestProgress(mainLight);
            if (movingHead) return progress;
            var floor = _restFloorPercent / 100.0;
            return floor + (1 - floor) * progress;
        }

        /// <summary>
        /// Avancement du fondu au noir (hors LED principales levées) : 1 = sortie normale, 0 = fondu complet.
        /// Voir <see cref="RestIntensity"/> pour l'intensité appliquée.
        /// </summary>
        public static double RestLevel => _restLevel;

        /// <summary>Boucle de sortie (25 ms) : fait avancer le fondu au noir ou le retour.</summary>
        public static void Update(long nowMs)
        {
            var elapsed = _lastUpdateMs < 0 ? 0 : nowMs - _lastUpdateMs;
            _lastUpdateMs = nowMs;
            var step = elapsed / (double)RestFadeMs;
            _restLevel = moveToward(_restLevel, _rest ? 0.0 : 1.0, step);
            _mainRestLevel = moveToward(_mainRestLevel, IsParked(mainLight: true) ? 0.0 : 1.0, step);
        }

        private static double moveToward(double level, double target, double step)
        {
            if (level == target) return level;
            return target < level ? Math.Max(target, level - step) : Math.Min(target, level + step);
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
