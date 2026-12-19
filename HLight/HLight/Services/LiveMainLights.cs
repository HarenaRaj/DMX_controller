using HLight.Models.Show;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace HLight.Services
{
    public enum MainLightState
    {
        Off,
        Cool,
        Warm
    }

    /// <summary>
    /// Lumière principale : éclairage de base (blanc froid, blanc chaud ou éteint) des LED choisies.
    /// Tant qu'une LED est principale, elle ignore scènes, animations et effets ; le flash,
    /// le Grand Master et le Blackout s'appliquent toujours.
    /// L'état et l'intensité sont du direct (non enregistrés) ; la liste des LED est dans le show.
    /// </summary>
    public static class LiveMainLights
    {
        public const int MaxLevel = 255;

        /// <summary>Durée du fondu entre deux états (froid, chaud, éteint).</summary>
        public static int FadeMs { get; set; } = 1000;

        private static MainLightState _state = MainLightState.Off;
        private static MainLightState _lastOnState = MainLightState.Cool;
        private static int _level = MaxLevel;
        private static int _memberCount;

        /// <summary>Levé (thread UI) quand l'état ou l'intensité change.</summary>
        public static event EventHandler Changed;

        /// <summary>Levé quand des LED deviennent principales ou cessent de l'être (repères visuels).</summary>
        public static event EventHandler MembersChanged;

        public static MainLightState State
        {
            get { return _state; }
            set
            {
                // Allumée pendant le fondu au noir (même état redemandé) : le fondu est levé pour elle seule
                if (value != MainLightState.Off) LiveOutput.LiftRestForMainLights();
                if (value == _state) return;
                _state = value;
                if (value != MainLightState.Off) _lastOnState = value;
                Changed?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>Intensité 0 à 255, appliquée au Dimmer (ou au rouge, vert et bleu sans Dimmer).</summary>
        public static int Level
        {
            get { return _level; }
            set
            {
                var level = Math.Max(0, Math.Min(MaxLevel, value));
                if (level == _level) return;
                _level = level;
                Changed?.Invoke(null, EventArgs.Empty);
            }
        }

        public static int LevelPercent => (int)Math.Round(_level * 100.0 / MaxLevel);

        /// <summary>Nombre de LED principales au dernier passage de <see cref="Apply"/>.</summary>
        public static int MemberCount => _memberCount;

        /// <summary>Ajoute <paramref name="percent"/> % (négatif pour baisser), au pas de 10 %.</summary>
        public static void Step(int percent)
        {
            var target = (int)Math.Round((LevelPercent + percent) / 10.0) * 10;
            Level = (int)Math.Round(Math.Max(0, Math.Min(100, target)) * MaxLevel / 100.0);
        }

        public static string GetName(MainLightState state)
        {
            switch (state)
            {
                case MainLightState.Cool: return "Froid";
                case MainLightState.Warm: return "Chaud";
                default: return "Éteint";
            }
        }

        public static Color ToColor(RgbData rgb)
        {
            return rgb == null ? Color.White : Color.FromArgb(clamp(rgb.R), clamp(rgb.G), clamp(rgb.B));
        }

        /// <summary>
        /// Pose la lumière principale sur les LED du show qui en font partie et la retire des autres.
        /// Appelé à chaque pas de sortie, avant <see cref="HLedControl.UpdateOutput"/> : l'appartenance suit
        /// ainsi le show sans autre branchement (annuler, ouvrir un fichier, supprimer une LED...).
        /// </summary>
        public static void Apply(IEnumerable<HLedControl> ledControls, MainLightsData data, long nowMs)
        {
            var keys = data?.LedKeys;
            var colorState = _state == MainLightState.Off ? _lastOnState : _state;
            // Éteint : la couleur reste celle du dernier blanc, seule l'intensité descend
            var color = ToColor(colorState == MainLightState.Warm ? data?.Warm : data?.Cool);
            var on = _state != MainLightState.Off;

            var count = 0;
            var membersChanged = false;
            foreach (var ledControl in ledControls)
            {
                var isMember = keys != null && ledControl.Led != null && keys.Contains(ledControl.Led.Key);
                if (isMember)
                {
                    count++;
                    membersChanged |= !ledControl.IsMainLight;
                    ledControl.SetMainLight(color, on, _level, FadeMs, nowMs);
                }
                else if (ledControl.IsMainLight)
                {
                    membersChanged = true;
                    ledControl.ClearMainLight();
                }
            }

            if (membersChanged || count != _memberCount)
            {
                _memberCount = count;
                MembersChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        private static int clamp(int value) => Math.Max(0, Math.Min(255, value));
    }
}
