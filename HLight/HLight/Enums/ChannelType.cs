namespace HLight.Enums
{
    public enum ChannelType
    {
        MasterDimmer = 0,
        MasterSpeed = 1,
        Fader = 2,
        Dimmer = 3,
        Red = 4,
        Green = 5,
        Blue = 6,
        Strobe = 7,
        SetProgram = 8,
        Speed = 9,
        // Lyres (Beam Wash 7 × 40 W RGBW) : ajoutés à la suite pour ne pas décaler les valeurs existantes
        White = 10,
        Pan = 11,
        PanFine = 12,
        Tilt = 13,
        TiltFine = 14,
        PanTiltSpeed = 15,
        Zoom = 16,
        ColorMacro = 17,
        Effect = 18,
        ColorTemperature = 19,
        Reset = 20,
        // Mode HSI des lyres : couleur par teinte et saturation (l'intensité est le Dimmer)
        Hue = 21,
        Saturation = 22,
        // Lyre en mode 17CH : 17e canal (fonctions spéciales, de hautes valeurs font repartir les moteurs) ; tenu à 0
        Function = 23
    }

    public static class ChanneTypeString
    {
        public static string GetString(ChannelType type)
        {
            switch (type)
            {
                case ChannelType.MasterDimmer:
                    return "Grand Master";
                case ChannelType.MasterSpeed:
                    return "Vitesse";
                case ChannelType.Fader:
                    return "Fondu";
                case ChannelType.Dimmer:
                    return "Dimmer";
                case ChannelType.Red:
                    return "Rouge";
                case ChannelType.Green:
                    return "Vert";
                case ChannelType.Blue:
                    return "Bleu";
                case ChannelType.Strobe:
                    return "Stroboscope";
                case ChannelType.SetProgram:
                    return "Programme défini";
                case ChannelType.Speed:
                    return "Vitesse";
                case ChannelType.White:
                    return "Blanc";
                case ChannelType.Pan:
                    return "Pan";
                case ChannelType.PanFine:
                    return "Pan fin";
                case ChannelType.Tilt:
                    return "Tilt";
                case ChannelType.TiltFine:
                    return "Tilt fin";
                case ChannelType.PanTiltSpeed:
                    return "Vitesse moteurs";
                case ChannelType.Zoom:
                    return "Zoom";
                case ChannelType.ColorMacro:
                    return "Macro couleur";
                case ChannelType.Effect:
                    return "Effet";
                case ChannelType.ColorTemperature:
                    return "Temp. couleur";
                case ChannelType.Reset:
                    return "Reset";
                case ChannelType.Function:
                    return "Fonctions";
                case ChannelType.Hue:
                    return "Teinte";
                case ChannelType.Saturation:
                    return "Saturation";
                default:
                    return "";
            }
        }
    }

}
