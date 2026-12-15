namespace HLight.Enums
{
    /// <summary>
    /// Lecture des animations d'un groupe avec « Une liste par lyre » : chaque lyre seule, ou la même
    /// animation (même numéro) lancée sur toutes les lyres, ensemble ou décalées les unes des autres.
    /// </summary>
    public enum LyreAnimationMode
    {
        /// <summary>Chaque lyre joue sa propre animation (rien n'est lancé sur les autres).</summary>
        Independent,
        /// <summary>Toutes les lyres changent de mouvement en même temps.</summary>
        Together,
        /// <summary>Vague : chaque lyre change de mouvement un peu après la précédente (de la première à la dernière).</summary>
        Cascade,
        /// <summary>Vague dans l'autre sens (de la dernière à la première).</summary>
        CascadeReverse,
        /// <summary>Une lyre sur deux décalée d'un demi-pas.</summary>
        Alternate
    }

    public static class LyreAnimationModes
    {
        public static readonly LyreAnimationMode[] All =
        {
            LyreAnimationMode.Independent, LyreAnimationMode.Together, LyreAnimationMode.Cascade,
            LyreAnimationMode.CascadeReverse, LyreAnimationMode.Alternate
        };

        public static string Name(this LyreAnimationMode mode)
        {
            switch (mode)
            {
                case LyreAnimationMode.Together: return "Ensemble";
                case LyreAnimationMode.Cascade: return "En cascade (1re → dernière)";
                case LyreAnimationMode.CascadeReverse: return "En cascade (dernière → 1re)";
                case LyreAnimationMode.Alternate: return "Alternée (une sur deux)";
                default: return "Indépendantes";
            }
        }

        public static string Description(this LyreAnimationMode mode)
        {
            switch (mode)
            {
                case LyreAnimationMode.Together:
                    return "Lancer une animation la lance aussi (même numéro) sur toutes les lyres : elles changent de mouvement en même temps";
                case LyreAnimationMode.Cascade:
                    return "Même animation sur toutes les lyres, chacune un peu après la précédente : le mouvement passe d'une lyre à l'autre comme une vague";
                case LyreAnimationMode.CascadeReverse:
                    return "Comme « En cascade », en partant de la dernière lyre";
                case LyreAnimationMode.Alternate:
                    return "Même animation sur toutes les lyres, une sur deux décalée d'un demi-pas";
                default:
                    return "Chaque lyre joue seulement l'animation lancée dans sa liste";
            }
        }

        /// <summary>
        /// Décalage de la lyre n° <paramref name="index"/> (sur <paramref name="count"/>), en fraction de pas
        /// (0 = en même temps, 0,5 = un demi-pas plus tard). Une vague se répartit sur un pas.
        /// </summary>
        public static double Offset(this LyreAnimationMode mode, int index, int count)
        {
            if (count < 2) return 0;
            switch (mode)
            {
                case LyreAnimationMode.Cascade: return index / (double)count;
                case LyreAnimationMode.CascadeReverse: return (count - 1 - index) / (double)count;
                case LyreAnimationMode.Alternate: return index % 2 == 1 ? 0.5 : 0;
                default: return 0;
            }
        }

        public static LyreAnimationMode Parse(string value)
        {
            foreach (var mode in All)
            {
                if (mode.ToString() == value) return mode;
            }
            return LyreAnimationMode.Independent;
        }
    }
}
