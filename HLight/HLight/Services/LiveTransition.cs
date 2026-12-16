using System;
using System.Diagnostics;

namespace HLight.Services
{
    /// <summary>
    /// Fondu entre deux ambiances : au rappel, chaque LED part de ce qu'elle envoie à ce moment-là
    /// (l'ambiance d'avant, telle qu'elle était, animations comprises) et glisse vers la nouvelle,
    /// qui tourne déjà en dessous. Intensités, couleurs, zoom et position des lyres fondent ;
    /// roues, gobos, stroboscope et vitesses changent tout de suite.
    /// Un nouveau rappel pendant un fondu repart de ce qui sort à cet instant (pas de saut).
    /// </summary>
    public static class LiveTransition
    {
        /// <summary>Fondu d'une ambiance qui n'en a pas choisi (fichiers d'avant cette fonction compris).</summary>
        public const int DefaultFadeMs = 2000;

        /// <summary>Durées proposées dans les menus (0 = instantané).</summary>
        public static readonly int[] PresetFadesMs = { 0, 500, 1000, 2000, 3000, 5000, 10000 };

        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static long _startMs;

        /// <summary>Change à chaque fondu demandé : chaque LED garde alors ce qu'elle envoie comme point de départ.</summary>
        public static int Generation { get; private set; }

        /// <summary>Durée du dernier fondu demandé (0 : changement instantané).</summary>
        public static int DurationMs { get; private set; }

        /// <summary>Levé quand un fondu commence.</summary>
        public static event EventHandler Started;

        /// <summary>
        /// Démarre un fondu de <paramref name="durationMs"/> vers ce qui va être appliqué juste après
        /// (dans le même passage du thread UI, avant la prochaine mise à jour de la sortie).
        /// 0 : changement instantané (coupe aussi un fondu en cours).
        /// </summary>
        public static void Begin(int durationMs)
        {
            DurationMs = Math.Max(0, durationMs);
            _startMs = Clock.ElapsedMilliseconds;
            Generation++;
            Started?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>Avancement du dernier fondu, de 0 à 1 (1 : terminé ou instantané).</summary>
        public static double Progress
        {
            get
            {
                if (DurationMs <= 0) return 1;
                return Math.Min(1, (Clock.ElapsedMilliseconds - _startMs) / (double)DurationMs);
            }
        }

        public static bool IsRunning => Progress < 1;

        /// <summary>Courbe douce (départ et arrivée en douceur), de 0 à 1.</summary>
        public static double Ease(double progress)
        {
            if (progress <= 0) return 0;
            if (progress >= 1) return 1;
            return progress * progress * (3 - 2 * progress);
        }

        /// <summary>Durée effective d'une ambiance : la sienne, ou celle par défaut.</summary>
        public static int FadeOf(int? fadeMs) => fadeMs.HasValue ? Math.Max(0, fadeMs.Value) : DefaultFadeMs;

        /// <summary>« Instantané », « 0,5 s », « 2 s »...</summary>
        public static string FadeText(int fadeMs)
        {
            if (fadeMs <= 0) return "instantané";
            var seconds = fadeMs / 1000.0;
            return (Math.Abs(seconds - Math.Round(seconds)) < 1e-9 ? seconds.ToString("0") : seconds.ToString("0.#")) + " s";
        }
    }
}
