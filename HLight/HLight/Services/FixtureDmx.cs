using HLight.Enums;

namespace HLight.Services
{
    /// <summary>
    /// Dans le logiciel, un canal a le même sens pour tous les projecteurs (faders, scènes,
    /// animations) ; à la sortie DMX, la valeur est convertie quand un modèle l'attend autrement.
    /// </summary>
    public static class FixtureDmx
    {
        // Beam Wash 7 × 40 W, canal Strobe (fiche) : 0-3 working (lyre éteinte), 4-103 strobe lent → rapide,
        // 104-107 open (lumière fixe), puis strobes pulsés / aléatoires, 252-255 closed
        public const int BeamOpen = 105;
        public const int BeamStrobeSlow = 4;
        public const int BeamStrobeFast = 103;

        /// <summary>
        /// Valeur à envoyer pour ce canal de ce modèle. Strobe du logiciel (comme le Par LED) :
        /// 0 = lumière fixe, 1 à 255 = strobe de lent à rapide.
        /// </summary>
        public static int ToDmx(LedType fixture, ChannelType channel, int value)
        {
            if (channel == ChannelType.Strobe && isBeamWash(fixture))
            {
                return value <= 0
                    ? BeamOpen
                    : BeamStrobeSlow + (value - 1) * (BeamStrobeFast - BeamStrobeSlow) / 254;
            }
            return value;
        }

        private static bool isBeamWash(LedType fixture)
        {
            return fixture == LedType.BeamWash7 || fixture == LedType.BeamWash7Hsi;
        }
    }
}
