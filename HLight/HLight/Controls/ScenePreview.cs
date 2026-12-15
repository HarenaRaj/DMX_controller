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
    /// Scène de mouvement seulement (groupe Mouvements) : position du faisceau (Pan, Tilt, Zoom).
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
            var dimmer = valueOf(led, ChannelType.Dimmer);
            var level = dimmer < 0 ? 255 : dimmer;

            // R/V/B (+ Blanc) ou Teinte / Saturation (mode HSI)
            var color = led?.Channels == null ? null : HLight.Services.LedColors.BaseColor(led.Channels);
            // LED sans couleur (blanc seul) : blanc selon le Dimmer
            if (color == null)
            {
                return dimmer < 0 ? Color.Black : Color.FromArgb(level, level, level);
            }
            return Color.FromArgb(scale(color.Value.R, level), scale(color.Value.G, level), scale(color.Value.B, level));
        }

        private static void paintLed(Graphics graphics, Rectangle rect, Led led)
        {
            if (isMovementOnly(led))
            {
                paintPosition(graphics, rect, led);
                return;
            }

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

        private static bool isMovementOnly(Led led)
        {
            var channels = led?.Channels;
            return channels != null && channels.Count > 0
                && channels.All(x => ChannelFilter.IsMovement(x.Type))
                && channels.Any(x => x.Type == ChannelType.Pan || x.Type == ChannelType.Tilt);
        }

        /// <summary>
        /// Fond sombre et tache du faisceau : Pan de gauche à droite, Tilt de haut en bas,
        /// plus large quand le Zoom est ouvert (0 = large).
        /// </summary>
        private static void paintPosition(Graphics graphics, Rectangle rect, Led led)
        {
            using (var background = new SolidBrush(Color.FromArgb(24, 27, 34)))
            {
                graphics.FillRectangle(background, rect);
            }

            int orMiddle(int value) => value < 0 ? 128 : value;
            var pan = orMiddle(valueOf(led, ChannelType.Pan));
            var tilt = orMiddle(valueOf(led, ChannelType.Tilt));
            var zoom = orMiddle(valueOf(led, ChannelType.Zoom));

            var x = rect.Left + (rect.Width - 1) * pan / 255f;
            var y = rect.Top + (rect.Height - 1) * tilt / 255f;
            var size = System.Math.Min(rect.Width, rect.Height);
            var radius = System.Math.Max(1f, size * (0.12f + 0.22f * (255 - zoom) / 255f));

            var clip = graphics.Clip;
            var smoothing = graphics.SmoothingMode;
            graphics.SetClip(rect, CombineMode.Intersect);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var glow = new SolidBrush(Color.FromArgb(70, 255, 236, 170)))
            using (var spot = new SolidBrush(Color.FromArgb(245, 255, 244, 214)))
            {
                graphics.FillEllipse(glow, x - radius * 1.8f, y - radius * 1.8f, radius * 3.6f, radius * 3.6f);
                graphics.FillEllipse(spot, x - radius, y - radius, radius * 2, radius * 2);
            }
            graphics.SmoothingMode = smoothing;
            graphics.Clip = clip;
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
