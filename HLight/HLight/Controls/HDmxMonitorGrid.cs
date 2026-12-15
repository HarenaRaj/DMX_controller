using HLight.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Moniteur DMX : les 512 canaux de l'univers en grille, avec leur valeur en temps réel.
    /// Chaque case a une barre de niveau, un liseré de couleur par LED (orange : conflit d'adresse)
    /// et s'entoure quand sa valeur change. Survol : infos du canal ; clic : garder ce canal affiché.
    /// </summary>
    public sealed class HDmxMonitorGrid : Control, IThemeable
    {
        public const int ChannelCount = DmxSender.UniverseSize;
        public const int MinCellWidth = 38;
        public const int MinCellHeight = 34;
        private const int ChangeFadeMs = 800;
        private const int StripeHeight = 3;

        private static readonly Font NumberFont = new Font("Segoe UI", 7F);
        private static readonly Font ValueFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        private static readonly Color ConflictColor = Color.FromArgb(235, 120, 30);

        private readonly byte[] _values = new byte[ChannelCount];
        // Instant du dernier changement (ms de _clock), -1 : jamais vu changer
        private readonly long[] _changedAt = Enumerable.Repeat(-1L, ChannelCount).ToArray();
        private readonly HashSet<int> _fading = new HashSet<int>();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private List<DmxPatchChannel>[] _patch = new List<DmxPatchChannel>[ChannelCount];
        private bool _primed;
        private int _columns = 32;
        private int _hover = -1;
        private int _pinned = -1;
        private bool _percent;

        public HDmxMonitorGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>Canal affiché dans la barre d'infos changé (survol, clic, valeur).</summary>
        public event EventHandler InfoChanged;

        /// <summary>Canal à détailler (index 0-based) : survolé, sinon gardé par un clic (-1 : aucun).</summary>
        public int ShownChannel => _hover >= 0 ? _hover : _pinned;

        public int PinnedChannel => _pinned;

        /// <summary>Valeurs en % au lieu de 0 à 255.</summary>
        public bool ShowPercent
        {
            get { return _percent; }
            set
            {
                if (_percent == value) return;
                _percent = value;
                Invalidate();
            }
        }

        public byte ValueAt(int index) => _values[index];

        public IReadOnlyList<DmxPatchChannel> PatchAt(int index) => _patch[index];

        /// <summary>Millisecondes depuis le dernier changement de valeur (-1 : pas changé depuis l'ouverture).</summary>
        public long SinceChangeMs(int index) => _changedAt[index] < 0 ? -1 : _clock.ElapsedMilliseconds - _changedAt[index];

        /// <summary>Colonnes pour une largeur donnée : 32 si les cases ont la place, sinon 16.</summary>
        public static int ColumnsFor(int width) => width >= 32 * MinCellWidth ? 32 : 16;

        /// <summary>Hauteur minimale de la grille pour une largeur donnée (au-delà : défilement).</summary>
        public static int MinHeightFor(int width) => ChannelCount / ColumnsFor(width) * MinCellHeight;

        public void SetPatch(List<DmxPatchChannel>[] patch)
        {
            if (samePatch(patch)) return;
            _patch = patch;
            Invalidate();
            InfoChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Nouvelles valeurs : seules les cases changées (ou en train de s'éteindre) sont redessinées.</summary>
        public void SetValues(byte[] universe)
        {
            var now = _clock.ElapsedMilliseconds;
            var shownChanged = false;
            var shown = ShownChannel;
            for (int i = 0; i < ChannelCount; i++)
            {
                if (universe[i] == _values[i]) continue;
                _values[i] = universe[i];
                // Ouverture : les valeurs déjà là ne comptent pas comme des changements
                if (_primed)
                {
                    _changedAt[i] = now;
                    _fading.Add(i);
                }
                Invalidate(cellRect(i));
                if (i == shown) shownChanged = true;
            }
            _primed = true;

            if (_fading.Count > 0)
            {
                foreach (var index in _fading.ToList())
                {
                    if (now - _changedAt[index] > ChangeFadeMs) _fading.Remove(index);
                    Invalidate(cellRect(index));
                }
            }
            if (shownChanged) InfoChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            _columns = ColumnsFor(Width);
            base.OnResize(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            setHover(cellAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            setHover(-1);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            var index = cellAt(e.Location);
            if (index < 0) return;
            var old = _pinned;
            _pinned = _pinned == index ? -1 : index;
            if (old >= 0) Invalidate(cellRect(old));
            Invalidate(cellRect(index));
            InfoChanged?.Invoke(this, EventArgs.Empty);
        }

        private void setHover(int index)
        {
            if (index == _hover) return;
            if (_hover >= 0) Invalidate(cellRect(_hover));
            _hover = index;
            if (_hover >= 0) Invalidate(cellRect(_hover));
            InfoChanged?.Invoke(this, EventArgs.Empty);
        }

        private int rows => ChannelCount / _columns;

        private Rectangle cellRect(int index)
        {
            var column = index % _columns;
            var row = index / _columns;
            return Rectangle.FromLTRB(column * Width / _columns, row * Height / rows,
                (column + 1) * Width / _columns, (row + 1) * Height / rows);
        }

        private int cellAt(Point point)
        {
            if (Width <= 0 || Height <= 0 || !ClientRectangle.Contains(point)) return -1;
            var column = Math.Min(_columns - 1, point.X * _columns / Width);
            var row = Math.Min(rows - 1, point.Y * rows / Height);
            return row * _columns + column;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var palette = ThemeManager.Palette;
            g.Clear(palette.Canvas);
            var now = _clock.ElapsedMilliseconds;
            for (int i = 0; i < ChannelCount; i++)
            {
                var rect = cellRect(i);
                if (rect.IntersectsWith(e.ClipRectangle)) paintCell(g, i, rect, palette, now);
            }
        }

        private void paintCell(Graphics g, int index, Rectangle rect, ThemePalette palette, long now)
        {
            // 1 px d'écart : le fond (Canvas) dessine les lignes de la grille
            var inner = Rectangle.FromLTRB(rect.Left + 1, rect.Top + 1, rect.Right - 1, rect.Bottom - 1);
            if (inner.Width <= 2 || inner.Height <= 2) return;
            var owners = _patch[index];
            var patched = owners != null && owners.Count > 0;

            using (var brush = new SolidBrush(patched ? palette.Surface : blend(palette.Canvas, palette.Surface, 0.35)))
            {
                g.FillRectangle(brush, inner);
            }

            // Barre de niveau, du bas vers le haut
            var value = _values[index];
            if (value > 0)
            {
                var height = (int)Math.Round(inner.Height * value / 255.0);
                using (var brush = new SolidBrush(Color.FromArgb(ThemeManager.IsDark ? 115 : 85, ThemeManager.Accent)))
                {
                    g.FillRectangle(brush, inner.Left, inner.Bottom - height, inner.Width, height);
                }
            }

            // Liseré : une couleur par LED, orange si des LED différentes se disputent le canal
            if (patched)
            {
                var color = DmxPatch.IsConflict(owners) ? ConflictColor : LedColor(owners[0].LedOrder);
                using (var brush = new SolidBrush(color))
                {
                    g.FillRectangle(brush, inner.Left, inner.Top, inner.Width, StripeHeight);
                }
            }

            TextRenderer.DrawText(g, (index + 1).ToString(), NumberFont,
                new Rectangle(inner.Left + 2, inner.Top + StripeHeight + 1, inner.Width - 2, 12),
                palette.MutedText, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);

            var text = _percent ? $"{Math.Round(value * 100 / 255.0):0}%" : value.ToString();
            var valueTop = inner.Top + StripeHeight + 10;
            TextRenderer.DrawText(g, text, ValueFont,
                Rectangle.FromLTRB(inner.Left, valueTop, inner.Right, inner.Bottom),
                value == 0 ? palette.MutedText : palette.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            // Valeur qui vient de changer : cadre qui s'efface
            var since = _changedAt[index] < 0 ? long.MaxValue : now - _changedAt[index];
            if (since < ChangeFadeMs)
            {
                var alpha = (int)(230 * (1 - since / (double)ChangeFadeMs));
                using (var pen = new Pen(Color.FromArgb(Math.Max(0, alpha), palette.Text), 2))
                {
                    g.DrawRectangle(pen, inner.Left + 1, inner.Top + 1, inner.Width - 2, inner.Height - 2);
                }
            }

            if (index == _pinned)
            {
                using (var pen = new Pen(ThemeManager.Accent, 2))
                {
                    g.DrawRectangle(pen, inner.Left + 1, inner.Top + 1, inner.Width - 2, inner.Height - 2);
                }
            }
            else if (index == _hover)
            {
                using (var pen = new Pen(palette.MutedText))
                {
                    g.DrawRectangle(pen, inner.Left, inner.Top, inner.Width - 1, inner.Height - 1);
                }
            }
        }

        private bool samePatch(List<DmxPatchChannel>[] patch)
        {
            for (int i = 0; i < ChannelCount; i++)
            {
                var a = _patch[i];
                var b = patch[i];
                if ((a?.Count ?? 0) != (b?.Count ?? 0)) return false;
                if (a == null) continue;
                for (int j = 0; j < a.Count; j++)
                {
                    if (a[j].LedName != b[j].LedName || a[j].Type != b[j].Type || a[j].LedOrder != b[j].LedOrder
                        || a[j].FixtureType != b[j].FixtureType || a[j].FixtureName != b[j].FixtureName
                        || a[j].FirstChannel != b[j].FirstChannel || a[j].LastChannel != b[j].LastChannel)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>Couleur du liseré de la LED n° <paramref name="order"/> : teintes bien séparées d'une LED à la suivante.</summary>
        public static Color LedColor(int order)
        {
            var hue = (order * 137.508 + 200) % 360;
            return fromHsl(hue, 0.6, ThemeManager.IsDark ? 0.55 : 0.48);
        }

        private static Color fromHsl(double hue, double saturation, double lightness)
        {
            var c = (1 - Math.Abs(2 * lightness - 1)) * saturation;
            var x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
            var m = lightness - c / 2;
            double r, g, b;
            if (hue < 60) { r = c; g = x; b = 0; }
            else if (hue < 120) { r = x; g = c; b = 0; }
            else if (hue < 180) { r = 0; g = c; b = x; }
            else if (hue < 240) { r = 0; g = x; b = c; }
            else if (hue < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromArgb((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }

        private static Color blend(Color a, Color b, double amount)
        {
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * amount),
                (int)Math.Round(a.G + (b.G - a.G) * amount),
                (int)Math.Round(a.B + (b.B - a.B) * amount));
        }
    }
}
