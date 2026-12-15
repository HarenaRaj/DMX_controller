using HLight.Controls;
using HLight.Enums;
using HLight.Models;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// Couleur d'une LED selon ses canaux : Rouge / Vert / Bleu (+ Blanc et Temp. couleur), ou Teinte / Saturation
    /// (lyre en mode HSI : Hue 0-255 = tour complet de la roue, Saturation 0 = blanc, 255 = couleur pure).
    /// Temp. couleur : du blanc aussi, de froid (1, blanc bleuté) à chaud (255, blanc orangé) ; 0 = sans.
    /// </summary>
    public static class LedColors
    {
        public static bool HasRgb(IEnumerable<LedChannel> channels)
        {
            return channels.Any(x => x.Type == ChannelType.Red)
                && channels.Any(x => x.Type == ChannelType.Green)
                && channels.Any(x => x.Type == ChannelType.Blue);
        }

        public static bool HasHueSaturation(IEnumerable<LedChannel> channels)
        {
            return channels.Any(x => x.Type == ChannelType.Hue);
        }

        /// <summary>La LED a une couleur réglable (roue de couleur, effets colorés).</summary>
        public static bool HasColor(IEnumerable<LedChannel> channels)
        {
            return HasRgb(channels) || HasHueSaturation(channels);
        }

        /// <summary>
        /// Couleur pleine de la LED, sans le Dimmer ; null si elle n'a pas de canaux de couleur.
        /// <paramref name="withWhite"/> : le canal Blanc (RGBW) s'ajoute aux trois couleurs.
        /// </summary>
        public static Color? BaseColor(IEnumerable<LedChannel> channels, bool withWhite = true)
        {
            int value(ChannelType type) => clampDmx(channels.FirstOrDefault(x => x.Type == type)?.Value ?? 0);

            if (HasHueSaturation(channels))
            {
                return FromHueSaturation(value(ChannelType.Hue), value(ChannelType.Saturation));
            }
            if (!channels.Any(x => x.Type == ChannelType.Red || x.Type == ChannelType.Green || x.Type == ChannelType.Blue))
            {
                return null;
            }
            return Mix(value(ChannelType.Red), value(ChannelType.Green), value(ChannelType.Blue),
                withWhite ? value(ChannelType.White) : 0, withWhite ? value(ChannelType.ColorTemperature) : 0);
        }

        /// <summary>
        /// Rouge / Vert / Bleu plus les blancs : le canal Blanc (neutre, selon sa valeur) et la
        /// Temp. couleur (blanc plein de cette température, dès qu'elle n'est pas à 0).
        /// </summary>
        public static Color Mix(int red, int green, int blue, int white, int colorTemperature)
        {
            int r = clampDmx(red) + clampDmx(white), g = clampDmx(green) + clampDmx(white), b = clampDmx(blue) + clampDmx(white);
            if (colorTemperature > 0)
            {
                var tint = Temperature(colorTemperature);
                r += tint.R;
                g += tint.G;
                b += tint.B;
            }
            return Color.FromArgb(Math.Min(255, r), Math.Min(255, g), Math.Min(255, b));
        }

        /// <summary>
        /// Blanc de la Temp. couleur : 1 = froid (≈ 8000 K, bleuté) à 255 = chaud (≈ 2700 K, orangé).
        /// Couleur d'un corps noir (approximation de Tanner Helland).
        /// </summary>
        public static Color Temperature(int value)
        {
            var kelvin = ColdKelvin - (clampDmx(value) - 1) * (double)(ColdKelvin - WarmKelvin) / 254;
            var t = Math.Max(1, kelvin) / 100;
            double r, g, b;
            if (t <= 66)
            {
                r = 255;
                g = 99.4708025861 * Math.Log(t) - 161.1195681661;
                b = t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
            }
            else
            {
                r = 329.698727446 * Math.Pow(t - 60, -0.1332047592);
                g = 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
                b = 255;
            }
            return Color.FromArgb(clampDmx((int)Math.Round(r)), clampDmx((int)Math.Round(g)), clampDmx((int)Math.Round(b)));
        }

        private const int ColdKelvin = 8000;
        private const int WarmKelvin = 2700;

        public static Color FromHueSaturation(int hue, int saturation)
        {
            return HColorPicker.FromHsv(clampDmx(hue) * 360.0 / 256, clampDmx(saturation) / 255.0, 1);
        }

        /// <summary>Teinte et saturation (0-255) d'une couleur ; son intensité est ignorée (elle passe par le Dimmer).</summary>
        public static void ToHueSaturation(Color color, out int hue, out int saturation)
        {
            HColorPicker.ToHsv(color, out var h, out var s, out _);
            hue = (int)Math.Round(h * 256 / 360) % 256;
            saturation = (int)Math.Round(s * 255);
        }

        private static int clampDmx(int value)
        {
            return value < 0 ? 0 : value > 255 ? 255 : value;
        }
    }
}
