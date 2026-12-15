using HLight.Enums;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HLight.Services
{
    /// <summary>
    /// Dessine la lumière d'un projecteur directement sur sa photo : les points LED de la face
    /// avant prennent la couleur de sortie et un halo de la même couleur rayonne de la lentille.
    /// Projecteur éteint (noir) : la photo d'origine.
    /// </summary>
    public sealed class FixtureLight
    {
        private static readonly Dictionary<LedType, FixtureLight> _cache = new Dictionary<LedType, FixtureLight>();

        /// <summary>
        /// Où chercher les LED sur la photo d'un modèle (coordonnées 0..1 de la photo) :
        /// ailleurs, les pixels clairs sont des reflets du boîtier ou des étiquettes.
        /// </summary>
        private sealed class LensArea
        {
            public RectangleF Bounds;          // zone parcourue
            public PointF[] Circles;           // si donnés : seuls les pixels dans un de ces cercles comptent
            public float CircleRadius;         // rayon des cercles, en fraction de la largeur de la photo
            public int Threshold;              // luminosité à partir de laquelle un pixel appartient à une LED
            public int FullAt;                 // luminosité où le pixel est entièrement « LED »
            public Image Reference;            // photo de référence pour la détection (null : la photo elle-même)
        }

        private static LensArea areaOf(LedType type)
        {
            switch (type)
            {
                case LedType.BeamWash7:
                case LedType.BeamWash7Hsi:
                    // Les 7 lentilles de la tête ; la plaque grise qui les entoure ne s'allume pas
                    return new LensArea
                    {
                        Bounds = RectangleF.FromLTRB(0.3f, 0.07f, 0.72f, 0.5f),
                        Circles = new[]
                        {
                            new PointF(0.410f, 0.154f), new PointF(0.576f, 0.149f),
                            new PointF(0.324f, 0.289f), new PointF(0.478f, 0.287f), new PointF(0.642f, 0.287f),
                            new PointF(0.395f, 0.421f), new PointF(0.545f, 0.421f),
                        },
                        CircleRadius = 0.061f,
                        Threshold = 70,
                        FullAt = 150,
                    };
                default:
                    // La face avant occupe le quart haut-gauche des photos LPC007. Les deux photos
                    // ont la même face avant ; seule LPC007-H porte une étiquette claire à côté :
                    // la version sans étiquette sert de référence.
                    return new LensArea
                    {
                        Bounds = new RectangleF(0, 0, 0.55f, 0.555f),
                        Threshold = 90,
                        FullAt = 170,
                        Reference = AppImages.Lpc007,
                    };
            }
        }

        private readonly int _width;
        private readonly int _height;
        private readonly int[] _pixels;
        private readonly int[] _ledIndex;      // pixels des LED
        private readonly float[] _ledWeight;   // 0..1 : part du pixel qui s'allume
        private readonly RectangleF _lens;

        /// <summary>Calcul fait une seule fois par modèle (les photos d'<see cref="AppImages"/> sont partagées).</summary>
        public static FixtureLight For(LedType type)
        {
            if (!_cache.TryGetValue(type, out var light))
            {
                light = new FixtureLight(AppImages.Fixture(type), areaOf(type));
                _cache[type] = light;
            }
            return light;
        }

        private FixtureLight(Image fixture, LensArea area)
        {
            _width = fixture.Width;
            _height = fixture.Height;
            _pixels = readPixels(fixture);

            var reference = area.Reference;
            var referencePixels = reference != null && reference != fixture
                && reference.Width == _width && reference.Height == _height
                ? readPixels(reference)
                : _pixels;

            var minX = (int)(_width * area.Bounds.Left);
            var minY = (int)(_height * area.Bounds.Top);
            var maxX = (int)(_width * area.Bounds.Right);
            var maxY = (int)(_height * area.Bounds.Bottom);
            var radius = area.CircleRadius * _width;
            var indexes = new List<int>();
            var weights = new List<float>();
            int left = maxX, top = maxY, right = 0, bottom = 0;

            for (int y = minY; y <= maxY && y < _height; y++)
            {
                for (int x = minX; x <= maxX && x < _width; x++)
                {
                    if (area.Circles != null && !inCircle(area.Circles, x, y, radius)) continue;

                    var argb = referencePixels[y * _width + x];
                    if ((argb >> 24 & 0xFF) < 200) continue;

                    var luminance = ((argb >> 16 & 0xFF) + (argb >> 8 & 0xFF) + (argb & 0xFF)) / 3;
                    if (luminance < area.Threshold) continue;

                    indexes.Add(y * _width + x);
                    weights.Add(Math.Min(1f, (luminance - area.Threshold) / (float)(area.FullAt - area.Threshold)));
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                }
            }

            _ledIndex = indexes.ToArray();
            _ledWeight = weights.ToArray();
            _lens = right > left && bottom > top
                ? RectangleF.FromLTRB(left, top, right + 1, bottom + 1)
                : new RectangleF(minX, minY, maxX - minX, maxY - minY);
        }

        private bool inCircle(PointF[] circles, int x, int y, float radius)
        {
            foreach (var center in circles)
            {
                var dx = x - center.X * _width;
                var dy = y - center.Y * _height;
                if (dx * dx + dy * dy <= radius * radius) return true;
            }
            return false;
        }

        public Bitmap CreateBitmap()
        {
            var bitmap = new Bitmap(_width, _height, PixelFormat.Format32bppArgb);
            Render(bitmap, Color.Black);
            return bitmap;
        }

        /// <summary>
        /// Redessine <paramref name="bitmap"/> (créé par <see cref="CreateBitmap"/>) avec la lumière
        /// <paramref name="light"/> : couleur déjà multipliée par l'intensité (noir = éteint).
        /// </summary>
        public void Render(Bitmap bitmap, Color light)
        {
            var level = Math.Max(light.R, Math.Max(light.G, light.B)) / 255f;
            var pixels = _pixels;

            if (level > 0)
            {
                pixels = (int[])_pixels.Clone();

                // Une LED allumée sature vers le blanc en son cœur : la couleur reste lisible
                // même à faible intensité, et le blanc pur ressemble à du blanc.
                var core = 0.35f * level;
                var red = light.R + (255 - light.R) * core;
                var green = light.G + (255 - light.G) * core;
                var blue = light.B + (255 - light.B) * core;
                // Même faiblement allumées, les LED doivent se distinguer des LED éteintes
                var strength = 0.35f + 0.65f * level;

                for (int i = 0; i < _ledIndex.Length; i++)
                {
                    var index = _ledIndex[i];
                    var argb = _pixels[index];
                    var amount = _ledWeight[i] * strength;
                    var r = (argb >> 16 & 0xFF) * (1 - amount) + red * amount;
                    var g = (argb >> 8 & 0xFF) * (1 - amount) + green * amount;
                    var b = (argb & 0xFF) * (1 - amount) + blue * amount;
                    pixels[index] = (int)(argb & 0xFF000000) | (int)r << 16 | (int)g << 8 | (int)b;
                }
            }

            writePixels(bitmap, pixels);
            if (level <= 0) return;

            // Lueur sur le boîtier, limitée aux marges de la photo pour ne pas être coupée par ses bords
            // (le grand halo, lui, est peint derrière la photo : voir PaintHalo)
            var inflateX = Math.Min(_lens.Width * 0.3f, Math.Min(_lens.Left, _width - _lens.Right));
            var inflateY = Math.Min(_lens.Height * 0.3f, Math.Min(_lens.Top, _height - _lens.Bottom));
            using (var graphics = Graphics.FromImage(bitmap))
            {
                fillGlow(graphics, RectangleF.Inflate(_lens, inflateX, inflateY), light, (int)(130 * level));
            }
        }

        /// <summary>Zone de la lentille dans la photo (en pixels de la photo).</summary>
        public RectangleF Lens => _lens;

        /// <summary>
        /// Halo de lumière autour de la lentille, peint derrière la photo (fond du contrôle) :
        /// il peut déborder de l'image et s'élargit avec l'intensité.
        /// </summary>
        /// <param name="bounds">Zone disponible : le halo reste dedans pour ne pas être coupé net.</param>
        public static void PaintHalo(Graphics graphics, RectangleF lens, RectangleF bounds, Color light)
        {
            var level = Math.Max(light.R, Math.Max(light.G, light.B)) / 255f;
            if (level <= 0 || lens.Width <= 0 || lens.Height <= 0) return;

            var spread = 0.45f + 0.35f * level;
            var inflateX = Math.Max(0, Math.Min(lens.Width * spread, Math.Min(lens.Left - bounds.Left, bounds.Right - lens.Right)));
            var inflateY = Math.Max(0, Math.Min(lens.Height * spread, Math.Min(lens.Top - bounds.Top, bounds.Bottom - lens.Bottom)));
            fillGlow(graphics, RectangleF.Inflate(lens, inflateX, inflateY), light, (int)(120 * level));
        }

        private static void fillGlow(Graphics graphics, RectangleF area, Color light, int alpha)
        {
            if (alpha <= 0 || area.Width <= 0 || area.Height <= 0) return;

            using (var path = new GraphicsPath())
            {
                path.AddEllipse(area);
                using (var brush = new PathGradientBrush(path))
                {
                    var glow = Color.FromArgb(light.R, light.G, light.B);
                    brush.CenterPoint = new PointF(area.X + area.Width / 2, area.Y + area.Height / 2);
                    brush.CenterColor = Color.FromArgb(Math.Min(255, alpha), glow);
                    brush.SurroundColors = new[] { Color.FromArgb(0, glow) };
                    // Dense au centre, puis s'estompe progressivement jusqu'au bord
                    brush.Blend = new Blend
                    {
                        Factors = new[] { 0f, 0.35f, 0.8f, 1f },
                        Positions = new[] { 0f, 0.3f, 0.6f, 1f },
                    };
                    var smoothing = graphics.SmoothingMode;
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.FillPath(brush, path);
                    graphics.SmoothingMode = smoothing;
                }
            }
        }

        private static int[] readPixels(Image image)
        {
            using (var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb))
            {
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.DrawImage(image, 0, 0, image.Width, image.Height);
                }
                var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var pixels = new int[bitmap.Width * bitmap.Height];
                    for (int y = 0; y < bitmap.Height; y++)
                    {
                        Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * bitmap.Width, bitmap.Width);
                    }
                    return pixels;
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }
            }
        }

        private void writePixels(Bitmap bitmap, int[] pixels)
        {
            var data = bitmap.LockBits(new Rectangle(0, 0, _width, _height),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < _height; y++)
                {
                    Marshal.Copy(pixels, y * _width, data.Scan0 + y * data.Stride, _width);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }
    }
}
