using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Plan de la scène vu du dessus, en mètres, tel qu'on la voit depuis la console : le bord de scène en bas
    /// (le public et la console en dessous), le fond en haut, la droite à droite. Origine : le milieu du bord de scène.
    /// Les lyres (pleines : place indiquée ; creuses : place supposée) et le point visé ★ se déplacent à la souris
    /// (au quart de mètre). Sert à la calibration (place des lyres) et à « Point commun » (point visé).
    /// </summary>
    public class HStagePlan : Control, IThemeable
    {
        /// <summary>Une lyre sur le plan.</summary>
        public sealed class Lyre
        {
            public string Name;
            public Color Color;
            /// <summary>Mètres à droite du milieu (négatif : à gauche).</summary>
            public double X;
            /// <summary>Mètres depuis le bord de scène vers le fond (négatif : dans le public).</summary>
            public double Depth;
            /// <summary>Place indiquée (sinon : supposée, dessinée en creux).</summary>
            public bool Known;
        }

        private const double Snap = 0.25;
        private const int HitRadius = 12;

        private IReadOnlyList<Lyre> _lyres = new Lyre[0];
        private int _selected = -1;
        private bool _showTarget;
        private double _targetX, _targetDepth;
        // Glisser : -1 = rien, -2 = le point visé, sinon la lyre
        private int _dragging = -1;
        private RectangleF _frozenView;

        public HStagePlan()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(340, 220);
        }

        /// <summary>Les lyres se déplacent à la souris (calibration) ; sinon on ne fait que les voir.</summary>
        public bool AllowLyreDrag { get; set; }

        /// <summary>Lyre déplacée (pendant le glisser) : son rang et sa nouvelle place.</summary>
        public event Action<int, double, double> LyreMoved;

        /// <summary>Lyre cliquée.</summary>
        public event Action<int> LyreSelected;

        /// <summary>Point visé déplacé (pendant le glisser).</summary>
        public event Action<double, double> TargetMoved;

        public void SetLyres(IReadOnlyList<Lyre> lyres, int selected = -1)
        {
            _lyres = lyres ?? new Lyre[0];
            _selected = selected;
            Invalidate();
        }

        /// <summary>Point visé (★) : montré et déplaçable s'il y en a un.</summary>
        public void SetTarget(bool show, double x, double depth)
        {
            _showTarget = show;
            _targetX = x;
            _targetDepth = depth;
            Invalidate();
        }

        public void ApplyTheme() => Invalidate();

        // ---------------------------------------------------------------- Vue (mètres → écran)

        /// <summary>
        /// Zone montrée en mètres (X : de gauche à droite, Y : profondeur) : au moins 16 m de large, 3 m de public
        /// et 9 m de scène, agrandie pour tout voir. Figée pendant un glisser (la vue ne bouge pas sous la souris).
        /// </summary>
        private RectangleF view
        {
            get
            {
                if (_dragging != -1) return _frozenView;
                double minX = -8, maxX = 8, minDepth = -3, maxDepth = 9;
                void include(double x, double depth)
                {
                    minX = Math.Min(minX, x - 1);
                    maxX = Math.Max(maxX, x + 1);
                    minDepth = Math.Min(minDepth, depth - 1);
                    maxDepth = Math.Max(maxDepth, depth + 1);
                }
                foreach (var lyre in _lyres) include(lyre.X, lyre.Depth);
                if (_showTarget) include(_targetX, _targetDepth);
                // Même échelle dans les deux sens : la zone prend les proportions du contrôle
                var area = drawArea;
                var scale = Math.Min(area.Width / (maxX - minX), area.Height / (maxDepth - minDepth));
                var width = area.Width / scale;
                var height = area.Height / scale;
                var centerX = (minX + maxX) / 2;
                var centerDepth = (minDepth + maxDepth) / 2;
                return new RectangleF((float)(centerX - width / 2), (float)(centerDepth - height / 2), (float)width, (float)height);
            }
        }

        private Rectangle drawArea => new Rectangle(0, 0, Math.Max(10, Width - 1), Math.Max(10, Height - 1));

        private PointF toScreen(double x, double depth)
        {
            var v = view;
            var area = drawArea;
            return new PointF((float)(area.X + (x - v.X) / v.Width * area.Width),
                // Le fond en haut, le public en bas
                (float)(area.Bottom - (depth - v.Y) / v.Height * area.Height));
        }

        private void toMeters(Point point, out double x, out double depth)
        {
            var v = view;
            var area = drawArea;
            x = v.X + (point.X - area.X) / (double)area.Width * v.Width;
            depth = v.Y + (area.Bottom - point.Y) / (double)area.Height * v.Height;
            // Au quart de mètre, dans la zone montrée
            x = Math.Round(Math.Max(v.Left, Math.Min(v.Right, x)) / Snap) * Snap;
            depth = Math.Round(Math.Max(v.Top, Math.Min(v.Bottom, depth)) / Snap) * Snap;
        }

        // ---------------------------------------------------------------- Souris

        private int hitTest(Point point)
        {
            if (_showTarget && TargetMoved != null && distance(point, toScreen(_targetX, _targetDepth)) <= HitRadius) return -2;
            var best = -1;
            var bestDistance = (double)HitRadius;
            for (int i = 0; i < _lyres.Count; i++)
            {
                var d = distance(point, toScreen(_lyres[i].X, _lyres[i].Depth));
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            return best;
        }

        private static double distance(Point a, PointF b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var hit = hitTest(e.Location);
            if (hit >= 0)
            {
                _selected = hit;
                LyreSelected?.Invoke(hit);
                Invalidate();
                if (!AllowLyreDrag) return;
            }
            else if (hit == -1 && _showTarget && TargetMoved != null)
            {
                // Clic ailleurs : le point visé y va tout de suite
                hit = -2;
            }
            if (hit == -1) return;
            _frozenView = view;
            _dragging = hit;
            Capture = true;
            moveTo(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging != -1)
            {
                moveTo(e.Location);
                return;
            }
            var hit = hitTest(e.Location);
            Cursor = hit == -2 || (hit >= 0 && AllowLyreDrag) || (_showTarget && TargetMoved != null) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging == -1) return;
            _dragging = -1;
            Capture = false;
            // La vue s'agrandit si besoin, une fois la souris lâchée
            Invalidate();
        }

        private void moveTo(Point point)
        {
            toMeters(point, out var x, out var depth);
            if (_dragging == -2)
            {
                if (x == _targetX && depth == _targetDepth) return;
                _targetX = x;
                _targetDepth = depth;
                Invalidate();
                TargetMoved?.Invoke(x, depth);
            }
            else if (_dragging >= 0 && _dragging < _lyres.Count)
            {
                var lyre = _lyres[_dragging];
                if (lyre.Known && x == lyre.X && depth == lyre.Depth) return;
                lyre.X = x;
                lyre.Depth = depth;
                lyre.Known = true;
                Invalidate();
                LyreMoved?.Invoke(_dragging, x, depth);
            }
        }

        // ---------------------------------------------------------------- Dessin

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = ThemeManager.Palette;
            var g = e.Graphics;
            g.Clear(palette.Canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var v = view;
            var area = drawArea;

            using (var stage = new SolidBrush(palette.Surface))
            using (var grid = new Pen(Color.FromArgb(60, palette.MutedText)) { DashStyle = DashStyle.Dot })
            using (var edge = new Pen(palette.MutedText, 2))
            using (var axis = new Pen(Color.FromArgb(120, palette.MutedText)) { DashStyle = DashStyle.Dash })
            using (var border = new Pen(palette.Border))
            using (var font = new Font("Segoe UI", 7.5F))
            using (var bold = new Font("Segoe UI", 7.5F, FontStyle.Bold))
            using (var muted = new SolidBrush(palette.MutedText))
            {
                // La scène (au-dessus du bord) ; le public en dessous
                var edgeY = toScreen(0, 0).Y;
                g.FillRectangle(stage, area.X, area.Y, area.Width, Math.Max(0, edgeY - area.Y));

                // Quadrillage : un trait par mètre ; chiffres tous les 2 m, dans le public (loin des coins et des libellés)
                var numbersY = area.Bottom - 30;
                for (var x = Math.Ceiling(v.Left); x <= v.Right; x++)
                {
                    var sx = toScreen(x, 0).X;
                    g.DrawLine(x == 0 ? axis : grid, sx, area.Top, sx, area.Bottom);
                    if (x != 0 && (int)x % 2 == 0 && sx > area.Left + 50 && sx < area.Right - 50 && numbersY > edgeY + 2)
                    {
                        var text = $"{Math.Abs(x):0} m";
                        var size = g.MeasureString(text, font);
                        g.DrawString(text, font, muted, sx - size.Width / 2, numbersY);
                    }
                }
                for (var depth = Math.Ceiling(v.Top); depth <= v.Bottom; depth++)
                {
                    var sy = toScreen(0, depth).Y;
                    if (depth != 0) g.DrawLine(grid, area.Left, sy, area.Right, sy);
                    if (depth > 0 && (int)depth % 2 == 0) g.DrawString($"{depth:0} m", font, muted, area.Left + 2, sy - 12);
                }
                g.DrawLine(edge, area.Left, edgeY, area.Right, edgeY);
                g.DrawRectangle(border, area);

                void centered(string text, Font f, float x, float y)
                {
                    var size = g.MeasureString(text, f);
                    g.DrawString(text, f, muted, x - size.Width / 2, y);
                }
                centered("FOND DE SCÈNE", bold, (area.Left + area.Right) / 2f, area.Top + 2);
                g.DrawString("bord de scène", font, muted, area.Right - 72, edgeY + 2);
                centered("PUBLIC · CONSOLE", bold, (area.Left + area.Right) / 2f, area.Bottom - 14);
                g.DrawString("◀ gauche", font, muted, area.Left + 2, area.Bottom - 14);
                var right = "droite ▶";
                g.DrawString(right, font, muted, area.Right - g.MeasureString(right, font).Width - 2, area.Bottom - 14);
            }

            // Faisceaux vers le point visé
            var target = toScreen(_targetX, _targetDepth);
            if (_showTarget)
            {
                foreach (var lyre in _lyres)
                {
                    using (var beam = new Pen(Color.FromArgb(110, lyre.Color), 1.5f) { DashStyle = DashStyle.Dash })
                    {
                        g.DrawLine(beam, toScreen(lyre.X, lyre.Depth), target);
                    }
                }
            }

            // Lyres : pleines si leur place est indiquée, creuses sinon (place supposée)
            using (var font = new Font("Segoe UI", 8F, FontStyle.Bold))
            {
                for (int i = 0; i < _lyres.Count; i++)
                {
                    var lyre = _lyres[i];
                    var p = toScreen(lyre.X, lyre.Depth);
                    var rect = new RectangleF(p.X - 7, p.Y - 7, 14, 14);
                    if (i == _selected)
                    {
                        using (var ring = new Pen(ThemeManager.Accent, 2.5f)) g.DrawEllipse(ring, p.X - 11, p.Y - 11, 22, 22);
                    }
                    if (lyre.Known)
                    {
                        using (var fill = new SolidBrush(lyre.Color)) g.FillEllipse(fill, rect);
                        using (var outline = new Pen(palette.Text, 1.5f)) g.DrawEllipse(outline, rect);
                    }
                    else
                    {
                        using (var outline = new Pen(lyre.Color, 2) { DashStyle = DashStyle.Dash }) g.DrawEllipse(outline, rect);
                    }
                    var label = lyre.Known ? lyre.Name : lyre.Name + " ?";
                    var size = g.MeasureString(label, font);
                    // Nom au-dessus : les lyres sont souvent juste derrière le bord de scène
                    using (var brush = new SolidBrush(lyre.Color)) g.DrawString(label, font, brush, p.X - size.Width / 2, p.Y - 12 - size.Height);
                }
            }

            // Point visé
            if (_showTarget)
            {
                using (var path = starPath(target, 10, 4.5f))
                using (var fill = new SolidBrush(ThemeManager.Accent))
                using (var outline = new Pen(palette.Text, 1.2f))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(outline, path);
                }
            }
        }

        private static GraphicsPath starPath(PointF center, float outer, float inner)
        {
            var points = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                var r = i % 2 == 0 ? outer : inner;
                var a = (-90 + 36 * i) * Math.PI / 180;
                points[i] = new PointF((float)(center.X + r * Math.Cos(a)), (float)(center.Y + r * Math.Sin(a)));
            }
            var path = new GraphicsPath();
            path.AddPolygon(points);
            return path;
        }
    }
}
