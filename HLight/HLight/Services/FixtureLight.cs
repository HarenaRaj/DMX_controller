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
        private static readonly Dictionary<Image, FixtureLight> _cache = new Dictionary<Image, FixtureLight>();

        // La face avant (lentille) occupe le quart haut-gauche des photos LPC007 : au-delà,
        // les pixels clairs sont des reflets du boîtier ou l'étiquette du modèle.
        private const float LensMaxX = 0.55f;
        private const float LensMaxY = 0.555f;
        private const int LedThreshold = 90;   // luminosité à partir de laquelle un pixel appartient à une LED
        private const int LedFullAt = 170;     // luminosité où le pixel est entièrement « LED »

        private readonly int _width;
        private readonly int _height;
        private readonly int[] _pixels;
        private readonly int[] _ledIndex;      // pixels des LED
        private readonly float[] _ledWeight;   // 0..1 : part du pixel qui s'allume
        private readonly RectangleF _lens;

        /// <summary>Calcul fait une seule fois par photo (les photos d'<see cref="AppImages"/> sont partagées).</summary>
        public static FixtureLight For(Image fixture)
        {
            if (!_cache.TryGetValue(fixture, out var light))
            {
                light = new FixtureLight(fixture);
                _cache[fixture] = light;
            }
            return light;
        }

        private FixtureLight(Image fixture)
        {
            _width = fixture.Width;
            _height = fixture.Height;
            _pixels = readPixels(fixture);

            // Les deux photos ont la même face avant ; seule LPC007-H porte une étiquette claire
            // à côté. La version sans étiquette sert donc de référence quand elle a la même taille.
            var reference = AppImages.Lpc007;
            var referencePixels = reference != fixture && reference.Width == _width && reference.Height == _height
                ? readPixels(reference)
                : _pixels;

            var maxX = (int)(_width * LensMaxX);
            var maxY = (int)(_height * LensMaxY);
            var indexes = new List<int>();
            var weights = new List<float>();
            int left = maxX, top = maxY, right = 0, bottom = 0;

            for (int y = 0; y <= maxY && y < _height; y++)
            {
                for (int x = 0; x <= maxX && x < _width; x++)
                {
                    var argb = referencePixels[y * _width + x];
                    if ((argb >> 24 & 0xFF) < 200) continue;

                    var luminance = ((argb >> 16 & 0xFF) + (argb >> 8 & 0xFF) + (argb & 0xFF)) / 3;
                    if (luminance < LedThreshold) continue;

                    indexes.Add(y * _width + x);
                    weights.Add(Math.Min(1f, (luminance - LedThreshold) / (float)(LedFullAt - LedThreshold)));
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
                : new RectangleF(0, 0, _width * LensMaxX, _height * LensMaxY);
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
