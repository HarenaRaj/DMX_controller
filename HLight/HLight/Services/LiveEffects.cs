using HLight.Controls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Services
{
    public enum EffectType
    {
        Chase,
        Rainbow,
        Strobe,
        Breathe
    }

    /// <summary>
    /// Effets en direct calculés à chaque tick de sortie (chenillard, arc-en-ciel, stroboscope,
    /// respiration). Ils se posent par-dessus la sortie des LED (<see cref="HLedControl.SetEffect"/>) :
    /// les valeurs des LED, scènes et animations restent intactes et reviennent à l'arrêt de l'effet.
    /// Une LED n'a qu'un effet à la fois. Chenillard, stroboscope et respiration ne modulent que
    /// l'intensité (les couleurs de la scène ou de l'animation restent) ; l'arc-en-ciel impose ses couleurs.
    /// Vitesse : curseur des effets, ou le tempo tapé quand la synchro est active (voir <see cref="TempoPhase"/>).
    /// </summary>
    public static class LiveEffects
    {
        private sealed class RunningEffect
        {
            public EffectType Type;
            public List<HLedControl> Leds;
            public double Phase;      // en cycles (ou en pas pour le chenillard)
            public long LastMs;
        }

        private static readonly List<RunningEffect> _effects = new List<RunningEffect>();

        /// <summary>Un effet a démarré ou s'est arrêté (boutons à mettre à jour).</summary>
        public static event EventHandler Changed;

        /// <summary>
        /// Pas de base en ms (100 à 5000), fourni par la fenêtre à partir du fader Vitesse.
        /// </summary>
        public static Func<int> StepMs { get; set; } = () => 500;

        public static string GetName(EffectType type)
        {
            switch (type)
            {
                case EffectType.Chase: return "Chenillard";
                case EffectType.Rainbow: return "Arc-en-ciel";
                case EffectType.Strobe: return "Stroboscope";
                case EffectType.Breathe: return "Respiration";
                default: return type.ToString();
            }
        }

        public static bool IsRunning(EffectType type) => _effects.Any(x => x.Type == type);

        public static bool IsAnyRunning => _effects.Count > 0;

        /// <summary>Toutes ces LED ont déjà cet effet (cliquer à nouveau l'arrête).</summary>
        public static bool IsRunningOn(EffectType type, ICollection<HLedControl> leds)
        {
            var running = new HashSet<HLedControl>(_effects.Where(x => x.Type == type).SelectMany(x => x.Leds));
            return leds.Count > 0 && leds.All(running.Contains);
        }

        /// <summary>
        /// Lance l'effet sur ces LED (ordre gauche → droite pour le chenillard et l'arc-en-ciel).
        /// Un autre effet en cours sur l'une d'elles est retiré de cette LED.
        /// </summary>
        public static void Start(EffectType type, IEnumerable<HLedControl> leds, long nowMs)
        {
            var ordered = leds.Where(x => x != null && !x.IsDisposed).Distinct()
                .OrderBy(x => x.Left).ThenBy(x => x.Top).ToList();
            if (ordered.Count == 0) return;

            detach(ordered);
            _effects.Add(new RunningEffect { Type = type, Leds = ordered, Phase = 0, LastMs = nowMs });
            Changed?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>Arrête les effets de ces LED (bouton OFF d'un groupe...).</summary>
        public static void Stop(IEnumerable<HLedControl> leds)
        {
            var list = leds.ToList();
            if (list.Count == 0 || _effects.Count == 0) return;
            detach(list);
            Changed?.Invoke(null, EventArgs.Empty);
        }

        public static void Stop(EffectType type)
        {
            var stopped = _effects.Where(x => x.Type == type).ToList();
            if (stopped.Count == 0) return;
            foreach (var effect in stopped)
            {
                clear(effect.Leds);
                _effects.Remove(effect);
            }
            Changed?.Invoke(null, EventArgs.Empty);
        }

        public static void StopAll()
        {
            if (_effects.Count == 0) return;
            foreach (var effect in _effects) clear(effect.Leds);
            _effects.Clear();
            Changed?.Invoke(null, EventArgs.Empty);
        }

        private static void detach(ICollection<HLedControl> leds)
        {
            var set = new HashSet<HLedControl>(leds);
            foreach (var effect in _effects)
            {
                effect.Leds.RemoveAll(set.Contains);
            }
            _effects.RemoveAll(x => x.Leds.Count == 0);
            clear(leds);
        }

        private static void clear(IEnumerable<HLedControl> leds)
        {
            foreach (var led in leds)
            {
                if (!led.IsDisposed) led.ClearEffect();
            }
        }

        /// <summary>À appeler à chaque tick, avant <see cref="HLedControl.UpdateOutput"/>.</summary>
        public static void Apply(long nowMs)
        {
            if (_effects.Count == 0) return;
            // Fondu au noir : effets figés, ils reprennent où ils étaient
            if (LiveOutput.AnimationsFrozen)
            {
                foreach (var effect in _effects) effect.LastMs = nowMs;
                return;
            }

            var removedAny = false;
            var step = Math.Max(1, StepMs());
            foreach (var effect in _effects)
            {
                // LED supprimées (show rechargé, suppression...)
                removedAny |= effect.Leds.RemoveAll(x => x.IsDisposed) > 0;
                var count = effect.Leds.Count;
                if (count == 0) continue;

                var elapsed = Math.Max(0, nowMs - effect.LastMs);
                effect.LastMs = nowMs;
                if (LiveTempo.Colors.IsDriving)
                {
                    // Calé sur la grille des temps : suit chaque tap
                    effect.Phase = TempoPhase(effect.Type, LiveTempo.Colors.BeatPosition(nowMs));
                }
                else
                {
                    // Avance progressive : changer la vitesse ne fait pas sauter l'effet
                    effect.Phase += elapsed / (double)PeriodMs(effect.Type, step);
                }

                for (int i = 0; i < count; i++)
                {
                    Compute(effect.Type, effect.Phase, i, count, out var level, out var color);
                    effect.Leds[i].SetEffect(level, color);
                }
            }

            if (removedAny)
            {
                _effects.RemoveAll(x => x.Leds.Count == 0);
                Changed?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Durée d'un cycle (d'un pas pour le chenillard) selon le pas de base du fader Vitesse.
        /// Au plus rapide (100 ms) : 10 LED/s, arc-en-ciel en 3 s, strobe à 10 Hz, respiration en 2 s.
        /// </summary>
        public static int PeriodMs(EffectType type, int stepMs)
        {
            switch (type)
            {
                case EffectType.Chase: return stepMs;
                case EffectType.Rainbow: return stepMs * 30;
                case EffectType.Strobe: return Math.Max(50, Math.Min(1000, stepMs));
                case EffectType.Breathe: return stepMs * 20;
                default: return stepMs;
            }
        }

        /// <summary>
        /// Phase de l'effet quand il suit le tempo (<paramref name="beats"/> = temps écoulés depuis le temps fort) :
        /// chenillard et stroboscope = un pas par division choisie (comme les scènes), respiration = une
        /// respiration par temps, au plus fort sur le temps ; arc-en-ciel = un tour par mesure de 4 temps.
        /// </summary>
        public static double TempoPhase(EffectType type, double beats)
        {
            var division = Math.Max(0.01, LiveTempo.Colors.Division);
            switch (type)
            {
                case EffectType.Chase: return beats / division;
                case EffectType.Strobe: return beats / division;
                case EffectType.Breathe: return beats + 0.5;
                case EffectType.Rainbow: return beats / 4;
                default: return beats;
            }
        }

        /// <summary>Valeur de l'effet pour la LED <paramref name="index"/> sur <paramref name="count"/>.</summary>
        public static void Compute(EffectType type, double phase, int index, int count, out double level, out System.Drawing.Color? color)
        {
            color = null;
            switch (type)
            {
                case EffectType.Chase:
                {
                    // Tête qui avance d'une LED par pas, avec une traînée qui s'éteint derrière elle
                    var head = phase % count;
                    var behind = (head - index + count) % count;
                    var tail = count >= 3 ? 2.0 : 1.0;
                    level = behind < tail ? 1 - behind / tail : 0;
                    break;
                }
                case EffectType.Rainbow:
                {
                    var hue = ((phase % 1) * 360 + index * 360.0 / count) % 360;
                    color = HColorPicker.FromHsv(hue, 1, 1);
                    level = 1;
                    break;
                }
                case EffectType.Strobe:
                {
                    // Allumé un court instant par cycle (au moins un tick de 25 ms)
                    var period = PeriodMs(EffectType.Strobe, StepMs());
                    var onFraction = Math.Max(0.2, 30.0 / period);
                    level = phase % 1 < onFraction ? 1 : 0;
                    break;
                }
                case EffectType.Breathe:
                {
                    // Sinusoïde douce, jamais complètement éteinte
                    var wave = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (phase % 1));
                    level = 0.05 + 0.95 * wave;
                    break;
                }
                default:
                    level = 1;
                    break;
            }
        }
    }
}
