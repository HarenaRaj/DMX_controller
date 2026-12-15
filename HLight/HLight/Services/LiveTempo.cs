using System;

namespace HLight.Services
{
    /// <summary>
    /// Deux horloges de tempo : Couleurs (animations et lecture auto des couleurs, effets) et
    /// Lyres (animations des mouvements). Le tap, la synchro et le panneau TEMPO règlent la cible :
    /// l'horloge de la partie active du groupe sélectionné (un clic dans Lyres ou dans Couleurs).
    /// L'horloge de sortie les fait avancer toutes les deux (<see cref="Update"/>).
    /// </summary>
    public static class LiveTempo
    {
        public static TempoClock Colors { get; } = new TempoClock("Couleurs");
        public static TempoClock Movements { get; } = new TempoClock("Lyres");

        private static TempoClock _target;

        /// <summary>Horloge réglée par le tap, la synchro et le panneau TEMPO.</summary>
        public static TempoClock Target
        {
            get { return _target ?? Colors; }
            set
            {
                var clock = value ?? Colors;
                if (clock == Target) return;
                _target = clock;
                TargetChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>Le tap vise une autre horloge (partie Couleurs ↔ Lyres).</summary>
        public static event EventHandler TargetChanged;

        public static TempoClock[] Clocks => new[] { Colors, Movements };

        public static void Update(long nowMs)
        {
            Colors.Update(nowMs);
            Movements.Update(nowMs);
        }
    }
}
