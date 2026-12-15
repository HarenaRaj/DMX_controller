namespace HLight.Enums
{
    /// <summary>
    /// Canaux pilotés par un groupe : une même LED peut être dans un groupe Couleurs et dans un
    /// groupe Mouvements, chacun avec ses scènes, ses animations, sa vitesse et son fondu.
    /// </summary>
    public enum GroupChannels
    {
        All = 0,
        Colors = 1,
        Movements = 2,
    }

    public static class ChannelFilter
    {
        /// <summary>Canaux de mouvement des lyres : position, vitesse moteurs, zoom, reset.</summary>
        public static bool IsMovement(ChannelType type)
        {
            switch (type)
            {
                case ChannelType.Pan:
                case ChannelType.PanFine:
                case ChannelType.Tilt:
                case ChannelType.TiltFine:
                case ChannelType.PanTiltSpeed:
                case ChannelType.Zoom:
                case ChannelType.Reset:
                case ChannelType.Function:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Le groupe pilote-t-il ce canal ? (Couleurs : tout sauf les mouvements)</summary>
        public static bool Includes(this GroupChannels channels, ChannelType type)
        {
            switch (channels)
            {
                case GroupChannels.Colors: return !IsMovement(type);
                case GroupChannels.Movements: return IsMovement(type);
                default: return true;
            }
        }

        public static string Name(GroupChannels channels)
        {
            switch (channels)
            {
                case GroupChannels.Colors: return "Couleurs";
                case GroupChannels.Movements: return "Mouvements";
                default: return "Tous canaux";
            }
        }
    }
}
