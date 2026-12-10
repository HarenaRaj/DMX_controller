using HLight.Enums;
using HLight.Models;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace HLight.Controls
{
    /// <summary>
    /// Aperçu d'une scène : une bande verticale par LED, de la couleur qu'elle prend dans la scène
    /// (rouge / vert / bleu × Dimmer). Programme intégré : arc-en-ciel ; stroboscope : hachures.
    /// Utilisé par les boutons de scène et les pas des animations.
    /// </summary>
    public static class ScenePreview
    {
        private static readonly Color[] Rainbow =
        {
            Color.Red, Color.Yellow, Color.Lime, Color.Cyan, Color.Blue, Color.Magenta
        };

        public static void Paint(Graphics graphics, Rectangle bounds, Scene scene, Color separator)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            var leds = scene?.Leds;
            if (leds == null || leds.Count == 0)
            {
                graphics.FillRectangle(Brushes.Black, bounds);
                return;
            }

            var count = leds.Count;
            for (int i = 0; i < count; i++)
            {
                var left = bounds.Left + bounds.Width * i / count;
                var right = bounds.Left + bounds.Width * (i + 1) / count;
                // Plus de LED que de pixels : chaque LED garde au moins un pixel (les dernières se recouvrent)
                if (right <= left) right = left + 1;
                paintLed(graphics, new Rectangle(left, bounds.Top, right - left, bounds.Height), leds[i]);

                // Fine séparation entre deux LED quand la place le permet
                if (i > 0 && bounds.Width / count >= 4)
                {
                    using (var pen = new Pen(separator))
                    {
                        graphics.DrawLine(pen, left, bounds.Top, left, bounds.Bottom - 1);
                    }
                }
            }
        }

        /// <summary>Couleur de la LED dans la scène (noir si éteinte).</summary>
        public static Color ColorOf(Led led)
        {
            var red = valueOf(led, ChannelType.Red);
            var green = valueOf(led, ChannelType.Green);
            var blue = valueOf(led, ChannelType.Blue);
            var dimmer = valueOf(led, ChannelType.Dimmer);
            var level = dimmer < 0 ? 255 : dimmer;

            // LED sans couleur (blanc seul) : blanc selon le Dimmer
            if (red < 0 && green < 0 && blue < 0)
            {
                return dimmer < 0 ? Color.Black : Color.FromArgb(level, level, level);
            }
            return Color.FromArgb(scale(red, level), scale(green, level), scale(blue, level));
        }

        private static void paintLed(Graphics graphics, Rectangle rect, Led led)
        {
            var program = valueOf(led, ChannelType.SetProgram);
            if (program > 0)
            {
                var dimmer = valueOf(led, ChannelType.Dimmer);
                var level = dimmer < 0 ? 255 : dimmer;
                using (var brush = new LinearGradientBrush(rect, Color.Black, Color.Black, LinearGradientMode.Vertical))
                {
                    var blend = new ColorBlend
                    {
                        Colors = Rainbow.Select(x => Color.FromArgb(scale(x.R, level), scale(x.G, level), scale(x.B, level))).ToArray(),
                        Positions = Enumerable.Range(0, Rainbow.Length).Select(x => x / (float)(Rainbow.Length - 1)).ToArray()
                    };
                    brush.InterpolationColors = blend;
                    graphics.FillRectangle(brush, rect);
                }
            }
            else
            {
                using (var brush = new SolidBrush(ColorOf(led)))
                {
                    graphics.FillRectangle(brush, rect);
                }
            }

            if (valueOf(led, ChannelType.Strobe) > 0)
            {
                using (var hatch = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(170, Color.White), Color.Transparent))
                {
                    graphics.FillRectangle(hatch, rect);
                }
            }
        }

        /// <summary>Valeur du canal, -1 si la LED ne l'a pas.</summary>
        private static int valueOf(Led led, ChannelType type)
        {
            var channel = led?.Channels?.FirstOrDefault(x => x.Type == type);
            return channel == null ? -1 : System.Math.Max(0, System.Math.Min(255, channel.Value));
        }

        private static int scale(int value, int level)
        {
            return value <= 0 ? 0 : value * level / 255;
        }
    }
}
