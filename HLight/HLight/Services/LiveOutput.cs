using System;

namespace HLight.Services
{
    /// <summary>
    /// État global de la sortie lumière, appliqué par-dessus tout le reste
    /// (scènes, animations, flash) au moment d'écrire l'univers DMX :
    ///  - Grand Master : multiplie l'intensité de toutes les LED (0 à 255) ;
    ///  - Blackout : coupe toute la sortie, instantanément et sans fondu.
    /// </summary>
    public static class LiveOutput
    {
        public const int MaxLevel = 255;

        /// <summary>Durée de fondu par cran du fader « Fondu » (1 à 100 crans → jusqu'à 5 s).</summary>
        public const int FadeMsPerStep = 50;

        private static int _grandMaster = MaxLevel;
        private static bool _blackout;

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
