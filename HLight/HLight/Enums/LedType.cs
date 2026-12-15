namespace HLight.Enums
{
    public enum LedType
    {
        LPC007H = 0,
        LPC007 = 1,
        /// <summary>Lyre Beam Wash 7 × 40 W RGBW 4-en-1 (mode standard 17 canaux, « 17CH » sur l'afficheur).</summary>
        BeamWash7 = 2,
        /// <summary>Même lyre en mode HSI 11 canaux (couleur par Teinte / Saturation, pas de R/V/B/Blanc).</summary>
        BeamWash7Hsi = 3,
    }

    /// <summary>Modes DMX d'un même projecteur : une LED placée peut passer de l'un à l'autre.</summary>
    public static class LedModes
    {
        public static LedType[] Of(LedType type)
        {
            switch (type)
            {
                case LedType.BeamWash7:
                case LedType.BeamWash7Hsi:
                    return new[] { LedType.BeamWash7, LedType.BeamWash7Hsi };
                default:
                    return new[] { type };
            }
        }

        public static string Name(LedType type)
        {
            switch (type)
            {
                case LedType.BeamWash7: return "Standard (17 canaux)";
                case LedType.BeamWash7Hsi: return "HSI (11 canaux)";
                default: return type.ToString();
            }
        }
    }
}
