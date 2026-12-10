using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Choix d'une couleur RVB : roue (teinte autour, saturation du centre vers le bord)
    /// et couleurs prédéfinies. La roue donne des couleurs pleines : l'intensité se règle
    /// avec le Dimmer. <see cref="ColorPicked"/> est levé pendant le glisser (réglage en direct).
    /// </summary>
    public class HColorPicker : Control, IThemeable
    {
        public sealed class Preset
        {
            public string Name { get; }
            public Color Color { get; }
            public Preset(string name, int r, int g, int b)
            {
                Name = name;
                Color = Color.FromArgb(r, g, b);
            }
        }

        /// <summary>Couleurs courantes en éclairage (valeurs DMX pleines).</summary>
        public static readonly IReadOnlyList<Preset> Presets = new[]
        {
            new Preset("Rouge", 255, 0, 0),
            new Preset("Orange", 255, 80, 0),
            new Preset("Ambre", 255, 150, 0),
            new Preset("Jaune", 255, 255, 0),
            new Preset("Vert citron", 128, 255, 0),
            new Preset("Vert", 0, 255, 0),
            new Preset("Cyan", 0, 255, 255),
            new Preset("Bleu ciel", 0, 128, 255),
            new Preset("Bleu", 0, 0, 255),
            new Preset("Violet", 128, 0, 255),
            new Preset("Magenta", 255, 0, 255),
            new Preset("Rose", 255, 60, 140),
            new Preset("Blanc chaud", 255, 190, 110),
            new Preset("Blanc", 255, 255, 255),
        };

        private const int TitleHeight = 24;
        private const int WheelSize = 200;
        private const int SwatchSize = 30;
        private const int SwatchGap = 6;
        private const int SwatchColumns = 7;
        private const int PreviewSize = 64;
        // Bord de la roue où la couleur est pleinement saturée : pas besoin de viser le dernier pixel
        private const double SaturatedEdge = 4;

        private static readonly Dictionary<int, Bitmap> WheelCache = new Dictionary<int, Bitmap>();

        private readonly ToolTip _toolTip = new ToolTip();
        private Color _color = Color.Black;
        private bool _draggingWheel;
        private int _hoveredSwatch = -1;

        /// <summary>L'utilisateur a choisi une couleur (roue ou couleur prédéfinie).</summary>
        public event Action<Color> ColorPicked;

        public HColorPicker()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            // Tout tient dans la hauteur de la roue : le bas du panneau des canaux est souvent caché
            Size = new Size(WheelSize + 16 + SwatchColumns * (SwatchSize + SwatchGap), TitleHeight + WheelSize);
            Cursor = Cursors.Hand;
            Disposed += (s, e) => _toolTip.Dispose();
        }

        /// <summary>Couleur affichée (celle des LED sélectionnées). Ne lève pas <see cref="ColorPicked"/>.</summary>
        public Color Color
        {
            get => _color;
            set
            {
                var color = Color.FromArgb(value.R, value.G, value.B);
                if (color == _color) return;
                _color = color;
                Invalidate();
            }
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        // ---------------------------------------------------------------- Géométrie

        private static Rectangle WheelBounds => new Rectangle(0, TitleHeight, WheelSize, WheelSize);

        private Rectangle swatchBounds(int index)
        {
            var row = index / SwatchColumns;
            var column = index % SwatchColumns;
            // À droite de la roue, sous l'aperçu
            var left = WheelSize + 16;
            var top = TitleHeight + PreviewSize + 20;
            return new Rectangle(left + column * (SwatchSize + SwatchGap), top + row * (SwatchSize + SwatchGap), SwatchSize, SwatchSize);
        }

        private int swatchAt(Point point)
        {
            for (int i = 0; i < Presets.Count; i++)
            {
                if (swatchBounds(i).Contains(point)) return i;
            }
            return -1;
        }

        private Rectangle PreviewBounds => new Rectangle(WheelSize + 16, TitleHeight + 4, PreviewSize, PreviewSize);

        // ---------------------------------------------------------------- Souris

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            var swatch = swatchAt(e.Location);
            if (swatch >= 0)
            {
                pick(Presets[swatch].Color);
                return;
            }
            if (isInWheel(e.Location))
            {
                _draggingWheel = true;
                Capture = true;
                pickFromWheel(e.Location);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingWheel)
            {
                pickFromWheel(e.Location);
                return;
            }

            var swatch = swatchAt(e.Location);
            if (swatch != _hoveredSwatch)
            {
                _hoveredSwatch = swatch;
                _toolTip.SetToolTip(this, swatch >= 0 ? Presets[swatch].Name : null);
                Invalidate();
            }
            Cursor = swatch >= 0 || isInWheel(e.Location) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _draggingWheel = false;
            Capture = false;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoveredSwatch == -1) return;
            _hoveredSwatch = -1;
            Invalidate();
        }

        private static bool isInWheel(Point point)
        {
            var radius = WheelSize / 2.0;
            var dx = point.X - WheelBounds.X - radius;
            var dy = point.Y - WheelBounds.Y - radius;
            return dx * dx + dy * dy <= radius * radius;
        }

        private void pickFromWheel(Point point)
        {
            var radius = WheelSize / 2.0;
            var dx = point.X - WheelBounds.X - radius;
            var dy = point.Y - WheelBounds.Y - radius;
            // Hors de la roue pendant le glisser : on reste sur le bord
            var saturation = Math.Min(1.0, Math.Sqrt(dx * dx + dy * dy) / (radius - SaturatedEdge));
            var hue = (Math.Atan2(-dy, dx) * 180 / Math.PI + 360) % 360;
            pick(FromHsv(hue, saturation, 1));
        }

        private void pick(Color color)
        {
            Color = color;
            ColorPicked?.Invoke(_color);
        }

        // ---------------------------------------------------------------- Dessin

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var palette = ThemeManager.Palette;
            g.Clear(palette.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var title = new SolidBrush(palette.Text))
            using (var font = new Font("Segoe UI", 9f, FontStyle.Bold))
            {
                g.DrawString("Couleur", font, title, 0, 2);
            }

            g.DrawImage(getWheel(WheelSize), WheelBounds);
            drawWheelMarker(g);

            // Aperçu et valeurs
            var preview = PreviewBounds;
            using (var brush = new SolidBrush(_color)) g.FillRectangle(brush, preview);
            using (var pen = new Pen(palette.Border)) g.DrawRectangle(pen, preview);
            using (var text = new SolidBrush(palette.MutedText))
            using (var font = new Font("Segoe UI", 8.5f))
            {
                g.DrawString($"R  {_color.R}\nV  {_color.G}\nB  {_color.B}", font, text, preview.Right + 12, preview.Y + 4);
            }

            // Couleurs prédéfinies
            for (int i = 0; i < Presets.Count; i++)
            {
                var bounds = swatchBounds(i);
                using (var brush = new SolidBrush(Presets[i].Color)) g.FillRectangle(brush, bounds);
                var selected = Presets[i].Color.ToArgb() == _color.ToArgb();
                var border = selected ? ThemeManager.Accent : i == _hoveredSwatch ? palette.Text : palette.Border;
                using (var pen = new Pen(border, selected ? 3 : 1))
                {
                    var outline = bounds;
                    if (selected) outline.Inflate(1, 1);
                    g.DrawRectangle(pen, outline);
                }
            }
        }

        private void drawWheelMarker(Graphics g)
        {
            ToHsv(_color, out var hue, out var saturation, out var value);
            if (value <= 0) return; // éteint : pas de position sur la roue

            var radius = WheelSize / 2.0;
            var angle = hue * Math.PI / 180;
            var x = WheelBounds.X + radius + Math.Cos(angle) * saturation * (radius - SaturatedEdge);
            var y = WheelBounds.Y + radius - Math.Sin(angle) * saturation * (radius - SaturatedEdge);
            var marker = new RectangleF((float)x - 7, (float)y - 7, 14, 14);
            using (var outer = new Pen(Color.Black, 3)) g.DrawEllipse(outer, marker);
            using (var inner = new Pen(Color.White, 1.5f)) g.DrawEllipse(inner, marker);
        }

        /// <summary>Roue calculée une fois par taille (bord adouci).</summary>
        private static Bitmap getWheel(int size)
        {
            if (WheelCache.TryGetValue(size, out var cached)) return cached;

            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            var data = bitmap.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var pixels = new int[size * size];
            var radius = size / 2.0;
            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    var dx = px + 0.5 - radius;
                    var dy = py + 0.5 - radius;
                    var distance = Math.Sqrt(dx * dx + dy * dy);
                    var alpha = Math.Max(0, Math.Min(1, radius - distance)); // 1 px adouci au bord
                    if (alpha <= 0) continue;
                    var hue = (Math.Atan2(-dy, dx) * 180 / Math.PI + 360) % 360;
                    var color = FromHsv(hue, Math.Min(1, distance / (radius - SaturatedEdge)), 1);
                    pixels[py * size + px] = ((int)(alpha * 255) << 24) | (color.R << 16) | (color.G << 8) | color.B;
                }
            }
            for (int row = 0; row < size; row++)
            {
                Marshal.Copy(pixels, row * size, data.Scan0 + row * data.Stride, size);
            }
            bitmap.UnlockBits(data);
            WheelCache[size] = bitmap;
            return bitmap;
        }

        // ---------------------------------------------------------------- Conversions

        public static Color FromHsv(double hue, double saturation, double value)
        {
            var c = value * saturation;
            var x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
            var m = value - c;
            double r, g, b;
            if (hue < 60) { r = c; g = x; b = 0; }
            else if (hue < 120) { r = x; g = c; b = 0; }
            else if (hue < 180) { r = 0; g = c; b = x; }
            else if (hue < 240) { r = 0; g = x; b = c; }
            else if (hue < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromArgb(toByte(r + m), toByte(g + m), toByte(b + m));
        }

        public static void ToHsv(Color color, out double hue, out double saturation, out double value)
        {
            double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
            var max = Math.Max(r, Math.Max(g, b));
            var min = Math.Min(r, Math.Min(g, b));
            var delta = max - min;
            value = max;
            saturation = max <= 0 ? 0 : delta / max;
            if (delta <= 0) hue = 0;
            else if (max == r) hue = 60 * (((g - b) / delta) % 6);
            else if (max == g) hue = 60 * ((b - r) / delta + 2);
            else hue = 60 * ((r - g) / delta + 4);
            if (hue < 0) hue += 360;
        }

        private static int toByte(double value)
        {
            return (int)Math.Round(Math.Max(0, Math.Min(1, value)) * 255);
        }
    }
}
