using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Carte de l'univers DMX (canaux 1 à 512) : un bloc par LED (les LED liées partagent le leur),
    /// sur plusieurs lignes quand des blocs se chevauchent ; les canaux en conflit sont marqués en orange.
    /// Survol : nom et canaux de la LED.
    /// </summary>
    public sealed class HPatchMap : Control, IThemeable
    {
        private const int AxisHeight = 18;
        private const int MaxLaneHeight = 22;
        private static readonly Font BlockFont = new Font("Segoe UI", 8F);
        private static readonly Font AxisFont = new Font("Segoe UI", 7.5F);
        public static readonly Color ConflictColor = Color.FromArgb(235, 120, 30);

        private readonly ToolTip _toolTip = new ToolTip { InitialDelay = 200, ReshowDelay = 100 };
        private List<Block> _blocks = new List<Block>();
        private List<Tuple<int, int>> _conflictRanges = new List<Tuple<int, int>>();
        private int _lanes = 1;
        private Block _hover;

        public HPatchMap()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Disposed += (s, e) => _toolTip.Dispose();
        }

        /// <summary>Texte en haut à droite (« Aperçu de l'adressage proposé »...).</summary>
        public string Caption { get; set; }

        /// <summary>LED à dessiner (adresses à montrer : actuelles ou proposées).</summary>
        public void SetFixtures(IList<PatchFixture> fixtures)
        {
            var units = fixtures
                .GroupBy(x => x.FixtureId != null ? $"{x.FixtureId}:{x.Address}" : x.Key.ToString())
                .Select(g => new Block
                {
                    Members = g.ToList(),
                    Address = g.First().Address,
                    Size = g.Max(x => x.Size)
                })
                .OrderBy(x => x.Address)
                .ToList();

            // Lignes : un bloc va sur la première ligne où il ne chevauche rien
            var laneEnds = new List<int>();
            for (int i = 0; i < units.Count; i++)
            {
                var block = units[i];
                block.Order = i;
                var lane = laneEnds.FindIndex(end => end < block.Address);
                if (lane < 0)
                {
                    laneEnds.Add(block.End);
                    lane = laneEnds.Count - 1;
                }
                else
                {
                    laneEnds[lane] = block.End;
                }
                block.Lane = lane;
            }

            // Canaux disputés par des blocs différents
            var count = new int[DmxAddressing.UniverseSize + 2];
            foreach (var block in units)
            {
                for (int c = Math.Max(1, block.Address); c <= Math.Min(DmxAddressing.UniverseSize, block.End); c++) count[c]++;
            }
            var ranges = new List<Tuple<int, int>>();
            for (int c = 1; c <= DmxAddressing.UniverseSize; c++)
            {
                if (count[c] < 2) continue;
                var first = c;
                while (c + 1 <= DmxAddressing.UniverseSize && count[c + 1] >= 2) c++;
                ranges.Add(Tuple.Create(first, c));
            }
            foreach (var block in units)
            {
                block.Conflict = block.Address < 1 || block.End > DmxAddressing.UniverseSize
                    || ranges.Any(r => block.Address <= r.Item2 && r.Item1 <= block.End);
            }

            _blocks = units;
            _conflictRanges = ranges;
            _lanes = Math.Max(1, laneEnds.Count);
            _hover = null;
            Invalidate();
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        private int laneHeight => Math.Max(8, Math.Min(MaxLaneHeight, (Height - AxisHeight - 4) / _lanes));

        private float xOf(int channel) => (channel - 1) * (Width - 1) / (float)DmxAddressing.UniverseSize;

        private RectangleF rectOf(Block block)
        {
            var left = xOf(Math.Max(1, block.Address));
            var right = xOf(Math.Min(DmxAddressing.UniverseSize, block.End) + 1);
            return new RectangleF(left, 2 + block.Lane * laneHeight, Math.Max(2, right - left - 1), laneHeight - 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var palette = ThemeManager.Palette;
            g.Clear(palette.Canvas);
            var chartBottom = Height - AxisHeight;

            // Canaux en conflit : bandes orange sur toute la hauteur
            using (var brush = new SolidBrush(Color.FromArgb(70, ConflictColor)))
            {
                foreach (var range in _conflictRanges)
                {
                    var left = xOf(range.Item1);
                    g.FillRectangle(brush, left, 0, Math.Max(2, xOf(range.Item2 + 1) - left), chartBottom);
                }
            }

            foreach (var block in _blocks)
            {
                var rect = rectOf(block);
                using (var brush = new SolidBrush(HDmxMonitorGrid.LedColor(block.Order)))
                {
                    g.FillRectangle(brush, rect);
                }
                if (block.Conflict || block == _hover)
                {
                    using (var pen = new Pen(block.Conflict ? ConflictColor : palette.Text, 2))
                    {
                        g.DrawRectangle(pen, rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
                    }
                }
                var label = block.Label;
                var textRect = Rectangle.Round(rect);
                if (TextRenderer.MeasureText(label, BlockFont).Width < textRect.Width - 2 && textRect.Height >= 12)
                {
                    TextRenderer.DrawText(g, label, BlockFont, textRect, Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
            }

            // Axe : 1, 64, 128… 512
            using (var pen = new Pen(palette.Border))
            {
                g.DrawLine(pen, 0, chartBottom, Width, chartBottom);
                foreach (var channel in new[] { 1, 64, 128, 192, 256, 320, 384, 448, 512 })
                {
                    var x = xOf(channel);
                    g.DrawLine(pen, x, chartBottom, x, chartBottom + 4);
                    var text = channel.ToString();
                    var width = TextRenderer.MeasureText(text, AxisFont).Width;
                    var left = (int)Math.Max(0, Math.Min(Width - width, x - width / 2f));
                    TextRenderer.DrawText(g, text, AxisFont, new Point(left, chartBottom + 4), palette.MutedText, TextFormatFlags.NoPadding);
                }
            }

            if (!string.IsNullOrEmpty(Caption))
            {
                var size = TextRenderer.MeasureText(Caption, BlockFont);
                TextRenderer.DrawText(g, Caption, BlockFont, new Point(Width - size.Width - 4, chartBottom - size.Height - 2),
                    ThemeManager.Accent, TextFormatFlags.NoPadding);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var block = _blocks.LastOrDefault(x => rectOf(x).Contains(e.Location));
            if (block == _hover) return;
            _hover = block;
            Invalidate();
            if (block == null)
            {
                _toolTip.Hide(this);
                return;
            }
            var text = string.Join("\n", block.Members.Select(x => $"{x.Name} ({x.FixtureName}) : canaux {x.Address} à {x.End}"));
            if (block.Members.Count > 1) text += "\nMême modèle, même adresse : LED liées (même sortie)";
            if (block.Conflict) text += "\nConflit : des canaux sont partagés avec une autre LED";
            _toolTip.Show(text, this, e.X + 14, e.Y + 18);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = null;
            _toolTip.Hide(this);
            Invalidate();
        }

        private sealed class Block
        {
            public List<PatchFixture> Members;
            public int Address;
            public int Size;
            public int Order;
            public int Lane;
            public bool Conflict;
            public int End => Address + Size - 1;
            public string Label => Members.Count > 1 ? $"{Members[0].Name} +{Members.Count - 1}" : Members[0].Name;
        }
    }
}
