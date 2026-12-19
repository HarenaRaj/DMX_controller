using HLight.Models.Show;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// Fondu entre deux ambiances : au rappel, chaque LED part de ce qu'elle envoie à ce moment-là
    /// (l'ambiance d'avant, telle qu'elle était, animations comprises) et glisse vers la nouvelle,
    /// qui tourne déjà en dessous. Intensités, couleurs, zoom et position des lyres fondent ;
    /// roues, gobos, stroboscope et vitesses changent tout de suite.
    /// Un nouveau rappel pendant un fondu repart de ce qui sort à cet instant (pas de saut).
    /// Le type de transition change la façon de passer de l'une à l'autre : fondu, par le noir,
    /// balayage de projecteur en projecteur, flash blanc, clignotement...
    /// </summary>
    public static class LiveTransition
    {
        /// <summary>Fondu d'une ambiance qui n'en a pas choisi (fichiers d'avant cette fonction compris).</summary>
        public const int DefaultFadeMs = 2000;

        /// <summary>Durées proposées dans les menus (0 = instantané).</summary>
        public static readonly int[] PresetFadesMs = { 0, 500, 1000, 2000, 3000, 5000, 10000 };

        // Types de transition (enregistrés dans le show)
        public const string Fade = "fade";
        public const string DipToBlack = "black";
        public const string WipeRight = "wipeRight";
        public const string WipeLeft = "wipeLeft";
        public const string FromCenter = "fromCenter";
        public const string ToCenter = "toCenter";
        public const string OneByOne = "random";
        public const string WhiteFlash = "flash";
        public const string Blink = "blink";

        /// <summary>Types proposés dans les menus, dans cet ordre.</summary>
        public static readonly string[] Styles = { Fade, DipToBlack, WipeRight, WipeLeft, FromCenter, ToCenter, OneByOne, WhiteFlash, Blink };

        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static readonly Random Shuffle = new Random();
        private static long _startMs;
        private static Dictionary<Guid, double> _offsets = new Dictionary<Guid, double>();

        /// <summary>Type de la dernière transition demandée.</summary>
        public static string Style { get; private set; } = Fade;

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
        public static void Begin(int durationMs) => Begin(durationMs, Fade, null);

        /// <summary>
        /// Transition de type <paramref name="style"/> ; <paramref name="document"/> donne la place des projecteurs
        /// (balayages : chacun change à son tour, de gauche à droite vu de la console, depuis le centre...).
        /// </summary>
        public static void Begin(int durationMs, string style, ShowDocument document)
        {
            DurationMs = Math.Max(0, durationMs);
            Style = Normalize(style);
            _offsets = document == null ? new Dictionary<Guid, double>() : offsets(document, Style);
            _startMs = Clock.ElapsedMilliseconds;
            Generation++;
            Started?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>Type connu, sinon le fondu.</summary>
        public static string Normalize(string style) => Styles.Contains(style) ? style : Fade;

        /// <summary>Le type change chaque projecteur à son tour (balayage, un par un).</summary>
        public static bool IsSequential(string style)
        {
            return style == WipeRight || style == WipeLeft || style == FromCenter || style == ToCenter || style == OneByOne;
        }

        /// <summary>Quand ce projecteur commence sa transition (0 = tout de suite, 1 = le dernier).</summary>
        public static double OffsetOf(Guid ledKey) => _offsets.TryGetValue(ledKey, out var offset) ? offset : 0;

        /// <summary>Part de la transition que dure celle d'un projecteur (types « chacun son tour »).</summary>
        public static double WindowOf(string style) => style == OneByOne ? 0.25 : IsSequential(style) ? 0.4 : 1;

        public static string StyleName(string style)
        {
            switch (Normalize(style))
            {
                case DipToBlack: return "Par le noir";
                case WipeRight: return "Balayage →";
                case WipeLeft: return "Balayage ←";
                case FromCenter: return "Depuis le centre";
                case ToCenter: return "Vers le centre";
                case OneByOne: return "Un par un";
                case WhiteFlash: return "Flash blanc";
                case Blink: return "Clignotement";
                default: return "Fondu";
            }
        }

        public static string StyleDescription(string style)
        {
            switch (Normalize(style))
            {
                case DipToBlack: return "L'ambiance d'avant s'éteint, les lyres se placent dans le noir, puis la nouvelle s'allume";
                case WipeRight: return "Les projecteurs passent à la nouvelle ambiance l'un après l'autre, de gauche à droite (vu de la console)";
                case WipeLeft: return "Les projecteurs passent à la nouvelle ambiance l'un après l'autre, de droite à gauche (vu de la console)";
                case FromCenter: return "La nouvelle ambiance part du milieu de la scène et s'étend vers les côtés";
                case ToCenter: return "La nouvelle ambiance part des côtés et se referme vers le milieu";
                case OneByOne: return "Les projecteurs passent à la nouvelle ambiance un par un, dans le désordre";
                case WhiteFlash: return "Un éclair blanc d'un coup, qui se fond dans la nouvelle ambiance";
                case Blink: return "Clignote entre les deux ambiances, de plus en plus vers la nouvelle";
                default: return "Les couleurs, intensités et positions glissent en douceur vers la nouvelle ambiance";
            }
        }

        /// <summary>« Fondu 2 s », « Par le noir 3 s », « Instantané ».</summary>
        public static string TransitionText(string style, int fadeMs)
        {
            return fadeMs <= 0 ? "Instantané" : $"{StyleName(style)} {FadeText(fadeMs)}";
        }

        /// <summary>Moment de départ de chaque projecteur pour un type « chacun son tour ».</summary>
        private static Dictionary<Guid, double> offsets(ShowDocument document, string style)
        {
            var result = new Dictionary<Guid, double>();
            var leds = document.Leds ?? new List<LedData>();
            if (!IsSequential(style) || leds.Count < 2) return result;
            if (style == OneByOne)
            {
                var order = leds.OrderBy(x => Shuffle.Next()).ToList();
                for (int i = 0; i < order.Count; i++) result[order[i].Key] = i / (double)(order.Count - 1);
                return result;
            }
            var xs = StageXs(document);
            var min = xs.Values.Min();
            var max = xs.Values.Max();
            var middle = (min + max) / 2;
            var half = Math.Max(1e-6, (max - min) / 2);
            foreach (var pair in xs)
            {
                var fromLeft = (pair.Value - min) / Math.Max(1e-6, max - min);
                var fromCenter = Math.Min(1, Math.Abs(pair.Value - middle) / half);
                double offset;
                switch (style)
                {
                    case WipeLeft: offset = 1 - fromLeft; break;
                    case FromCenter: offset = fromCenter; break;
                    case ToCenter: offset = 1 - fromCenter; break;
                    default: offset = fromLeft; break;
                }
                result[pair.Key] = offset;
            }
            return result;
        }

        /// <summary>
        /// Place de gauche à droite (vu de la console) de chaque projecteur, en mètres : lyre placée (calibration),
        /// PAR placé (visualiseur), sinon sa place dans l'univers ramenée à environ 8 m de large.
        /// </summary>
        public static Dictionary<Guid, double> StageXs(ShowDocument document)
        {
            var leds = document.Leds ?? new List<LedData>();
            var result = new Dictionary<Guid, double>();
            if (leds.Count == 0) return result;
            var minX = leds.Min(x => x.PositionX);
            var maxX = leds.Max(x => x.PositionX);
            var scale = Math.Max(0.004, Math.Min(0.03, 8.0 / Math.Max(1, maxX - minX)));
            var middle = (minX + maxX) / 2.0;
            foreach (var led in leds)
            {
                if (led.Calibration != null && led.Calibration.Placed) result[led.Key] = led.Calibration.StageX;
                else if (led.StagePlace != null) result[led.Key] = led.StagePlace.X;
                else result[led.Key] = (led.PositionX - middle) * scale;
            }
            return result;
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
