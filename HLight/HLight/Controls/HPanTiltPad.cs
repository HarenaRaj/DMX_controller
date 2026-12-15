using HLight.Services;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Position et zoom d'une lyre. À gauche, le pavé Pan / Tilt : Pan en horizontal, Tilt en
    /// vertical (0 en haut à gauche, comme sur les consoles) ; le point montre où pointe la tête
    /// et sa tache de lumière montre l'ouverture du zoom (0 = large, 255 = serré). À droite, le faisceau vu de côté.
    /// Glisser sur le pavé règle Pan / Tilt avec leurs canaux fins (<see cref="PositionPicked"/>,
    /// levé pendant le glisser) ; double-clic : retour au centre.
    /// </summary>
    public class HPanTiltPad : Control, IThemeable
    {
        private const int TitleHeight = 24;
        private const int PadSize = 200;
        // Marge du pavé : le point reste entièrement visible aux extrémités
        private const int PadInset = 8;
        private const int ConeGap = 12;
        private const int ConeWidth = 80;
        // Ouverture dessinée du faisceau (zoom 0 → large, 255 → serré, comme sur la lyre) : illustration, pas une mesure
        private const double NarrowAngle = 6;
        private const double WideAngle = 60;

        private double _pan = 0.5;   // 0..1 (valeur 16 bits : canal + canal fin)
        private double _tilt = 0.5;
        private int _zoom;
        private Color _beam = Color.White;
        private bool _dragging;

        /// <summary>Position choisie : Pan et Tilt sur 16 bits (octet haut = canal, octet bas = canal fin).</summary>
        public event Action<int, int> PositionPicked;

        public HPanTiltPad()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            // Même hauteur que la roue de couleur
            Size = new Size(PadSize + ConeGap + ConeWidth, TitleHeight + PadSize);
            Cursor = Cursors.Hand;
        }

        /// <summary>Valeurs affichées (celles des LED sélectionnées). Ne lève pas <see cref="PositionPicked"/>.</summary>
        public void SetValues(int pan, int panFine, int tilt, int tiltFine, int zoom, Color beam)
        {
            var newPan = (clampDmx(pan) * 256 + clampDmx(panFine)) / 65535.0;
            var newTilt = (clampDmx(tilt) * 256 + clampDmx(tiltFine)) / 65535.0;
            var newZoom = clampDmx(zoom);
            var newBeam = Color.FromArgb(beam.R, beam.G, beam.B);
            if (newPan == _pan && newTilt == _tilt && newZoom == _zoom && newBeam == _beam) return;
            _pan = newPan;
            _tilt = newTilt;
            _zoom = newZoom;
            _beam = newBeam;
            Invalidate();
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        // ---------------------------------------------------------------- Géométrie

        private static Rectangle PadBounds => new Rectangle(0, TitleHeight, PadSize, PadSize);

        private static Rectangle ConeBounds => new Rectangle(PadSize + ConeGap, TitleHeight, ConeWidth, PadSize);

        private static PointF pointOf(double pan, double tilt)
        {
            var span = PadSize - 2 * PadInset;
            return new PointF((float)(PadBounds.X + PadInset + pan * span), (float)(PadBounds.Y + PadInset + tilt * span));
        }

        /// <summary>Ouverture du faisceau en degrés.</summary>
        private double beamAngle => NarrowAngle + (WideAngle - NarrowAngle) * (255 - _zoom) / 255.0;

        // ---------------------------------------------------------------- Souris

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !PadBounds.Contains(e.Location)) return;
            _dragging = true;
            Capture = true;
            pickAt(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                pickAt(e.Location);
                return;
            }
            Cursor = PadBounds.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
            Capture = false;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || !PadBounds.Contains(e.Location)) return;
            // Centre : 128 sur le canal, 0 sur le canal fin
            pick(128 * 256, 128 * 256);
        }

        private void pickAt(Point point)
        {
            var span = (double)(PadSize - 2 * PadInset);
            // Hors du pavé pendant le glisser : on reste sur le bord
            var pan = Math.Max(0, Math.Min(1, (point.X - PadBounds.X - PadInset) / span));
            var tilt = Math.Max(0, Math.Min(1, (point.Y - PadBounds.Y - PadInset) / span));
            pick((int)Math.Round(pan * 65535), (int)Math.Round(tilt * 65535));
        }

        private void pick(int pan16, int tilt16)
        {
            _pan = pan16 / 65535.0;
            _tilt = tilt16 / 65535.0;
            Invalidate();
            PositionPicked?.Invoke(pan16, tilt16);
        }

        // ---------------------------------------------------------------- Dessin

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var palette = ThemeManager.Palette;
            g.Clear(palette.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var title = new SolidBrush(palette.Text))
            using (var muted = new SolidBrush(palette.MutedText))
            using (var bold = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var font = new Font("Segoe UI", 8.5f))
            {
                g.DrawString("Position", bold, title, 0, 2);
                var values = $"Pan {(int)Math.Round(_pan * 65535) >> 8} · Tilt {(int)Math.Round(_tilt * 65535) >> 8}";
                var size = g.MeasureString(values, font);
                g.DrawString(values, font, muted, PadSize - size.Width, 3);
                g.DrawString($"Zoom {_zoom}", font, muted, ConeBounds.X, 3);
            }

            paintPad(g, palette);
            paintCone(g, palette);
        }

        private void paintPad(Graphics g, ThemePalette palette)
        {
            var pad = PadBounds;
            using (var background = new SolidBrush(palette.Canvas)) g.FillRectangle(background, pad);

            // Quadrillage : quarts de course, centre marqué
            using (var grid = new Pen(palette.Border))
            using (var axis = new Pen(palette.MutedText) { DashStyle = DashStyle.Dash })
            {
                for (int i = 1; i < 4; i++)
                {
                    var pen = i == 2 ? axis : grid;
                    var p = pointOf(i / 4.0, i / 4.0);
                    g.DrawLine(pen, p.X, pad.Top, p.X, pad.Bottom - 1);
                    g.DrawLine(pen, pad.Left, p.Y, pad.Right - 1, p.Y);
                }
            }
            using (var border = new Pen(palette.Border)) g.DrawRectangle(border, pad.X, pad.Y, pad.Width - 1, pad.Height - 1);

            // Tache de lumière : plus large quand le zoom s'ouvre
            var center = pointOf(_pan, _tilt);
            var radius = (float)(6 + 34 * (beamAngle - NarrowAngle) / (WideAngle - NarrowAngle));
            var spot = new RectangleF(center.X - radius, center.Y - radius, radius * 2, radius * 2);
            var clip = g.Clip;
            g.SetClip(pad);
            if (isLit(_beam))
            {
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(spot);
                    using (var brush = new PathGradientBrush(path))
                    {
                        brush.CenterColor = Color.FromArgb(200, _beam);
                        brush.SurroundColors = new[] { Color.FromArgb(0, _beam) };
                        g.FillPath(brush, path);
                    }
                }
            }
            else
            {
                // Éteinte : seulement le contour du faisceau
                using (var pen = new Pen(palette.MutedText) { DashStyle = DashStyle.Dot }) g.DrawEllipse(pen, spot);
            }
            g.Clip = clip;

            var marker = new RectangleF(center.X - 6, center.Y - 6, 12, 12);
            using (var outer = new Pen(Color.Black, 3)) g.DrawEllipse(outer, marker);
            using (var inner = new Pen(Color.White, 1.5f)) g.DrawEllipse(inner, marker);
        }

        /// <summary>Faisceau vu de côté : le cône s'ouvre avec le zoom.</summary>
        private void paintCone(Graphics g, ThemePalette palette)
        {
            var area = ConeBounds;
            using (var background = new SolidBrush(palette.Canvas)) g.FillRectangle(background, area);
            using (var border = new Pen(palette.Border)) g.DrawRectangle(border, area.X, area.Y, area.Width - 1, area.Height - 1);

            // Tête de la lyre en bas, faisceau vers le haut
            var origin = new PointF(area.X + area.Width / 2f, area.Bottom - 18);
            var length = area.Height - 30f;
            var half = beamAngle / 2 * Math.PI / 180;
            var spread = (float)(Math.Tan(half) * length);
            var left = new PointF(origin.X - spread, origin.Y - length);
            var right = new PointF(origin.X + spread, origin.Y - length);

            var clip = g.Clip;
            g.SetClip(Rectangle.Inflate(area, -1, -1));
            using (var path = new GraphicsPath())
            {
                path.AddPolygon(new[] { origin, left, right });
                if (isLit(_beam))
                {
                    using (var brush = new LinearGradientBrush(new PointF(origin.X, origin.Y + 1), new PointF(origin.X, origin.Y - length),
                        Color.FromArgb(220, _beam), Color.FromArgb(20, _beam)))
                    {
                        g.FillPath(brush, path);
                    }
                }
                using (var pen = new Pen(palette.MutedText)) g.DrawPath(pen, path);
            }
            g.Clip = clip;

            // Tête (lentille) du projecteur
            var head = new RectangleF(origin.X - 14, origin.Y, 28, 10);
            using (var brush = new SolidBrush(Color.FromArgb(40, 40, 40))) g.FillRectangle(brush, head);
            using (var pen = new Pen(palette.MutedText)) g.DrawRectangle(pen, head.X, head.Y, head.Width, head.Height);
        }

        private static bool isLit(Color color)
        {
            return color.R + color.G + color.B > 0;
        }

        private static int clampDmx(int value)
        {
            return value < 0 ? 0 : value > 255 ? 255 : value;
        }
    }
}
