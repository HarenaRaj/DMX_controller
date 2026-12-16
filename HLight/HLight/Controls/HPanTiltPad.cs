using HLight.Models.Show;
using HLight.Services;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Position et zoom d'une lyre. À gauche, le pavé de position : le demi-ballon que balaie le faisceau,
    /// vu du dessus. Centre = faisceau vertical, bord = Tilt à fond (l'horizon pour une course de 180°) ;
    /// l'angle autour du centre est le Pan (en haut : « devant », Pan 0, puis vers la droite), la distance
    /// au centre est l'angle du Tilt depuis la verticale. Le Pan n'utilise qu'un tour (360°) de sa course.
    /// Les angles suivent la calibration de la lyre (<see cref="SetCalibration"/>). La tache de lumière montre
    /// l'ouverture du zoom (0 = large, 255 = serré). À droite, le faisceau vu de côté.
    /// Glisser sur le pavé lève <see cref="AimPicked"/> (pendant le glisser) ; double-clic : faisceau vertical.
    /// </summary>
    public class HPanTiltPad : Control, IThemeable
    {
        private const int TitleHeight = 24;
        private const int PadSize = 200;
        private const int ConeGap = 12;
        private const int ConeWidth = 80;
        // Ouverture dessinée du faisceau (zoom 0 → large, 255 → serré, comme sur la lyre) : illustration, pas une mesure
        private const double NarrowAngle = 6;
        private const double WideAngle = 60;

        private int _pan16 = 128 * 256;   // valeurs 16 bits : canal × 256 + canal fin
        private int _tilt16 = 128 * 256;
        private int _zoom;
        private Color _beam = Color.White;
        private LyreCalibrationData _calibration = LyreKinematics.Normalize(null);
        private bool _dragging;

        /// <summary>
        /// Direction choisie : Pan en degrés depuis « devant », vers la droite (0 à 360°), et Tilt en degrés
        /// depuis la verticale. Chaque lyre la convertit en DMX avec sa calibration (<see cref="LyreKinematics.PadDmx"/>).
        /// </summary>
        public event Action<double, double> AimPicked;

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
            var newPan = clampDmx(pan) * 256 + clampDmx(panFine);
            var newTilt = clampDmx(tilt) * 256 + clampDmx(tiltFine);
            var newZoom = clampDmx(zoom);
            var newBeam = Color.FromArgb(beam.R, beam.G, beam.B);
            if (newPan == _pan16 && newTilt == _tilt16 && newZoom == _zoom && newBeam == _beam) return;
            _pan16 = newPan;
            _tilt16 = newTilt;
            _zoom = newZoom;
            _beam = newBeam;
            Invalidate();
        }

        /// <summary>Calibration de la lyre affichée : « devant », sens et courses de Pan / Tilt.</summary>
        public void SetCalibration(LyreCalibrationData calibration)
        {
            var c = LyreKinematics.Normalize(calibration);
            if (c.SameAs(_calibration)) return;
            _calibration = c;
            Invalidate();
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        // ---------------------------------------------------------------- Géométrie

        private static Rectangle PadBounds => new Rectangle(0, TitleHeight, PadSize, PadSize);

        private static Rectangle ConeBounds => new Rectangle(PadSize + ConeGap, TitleHeight, ConeWidth, PadSize);

        // Marge autour du dôme : libellés Devant / Derrière / G / D
        private const int DomeMargin = 14;

        private static PointF DomeCenter => new PointF(PadBounds.X + PadSize / 2f, PadBounds.Y + PadSize / 2f);

        private static float DomeRadius => PadSize / 2f - DomeMargin;

        /// <summary>Tilt (degrés depuis la verticale) au bord du dôme : la moitié de la course.</summary>
        private double maxTilt => _calibration.TiltRange / 2;

        /// <summary>Point du dôme d'une direction : angle = Pan (0 en haut, vers la droite), rayon = Tilt.</summary>
        private PointF pointOf(double panDegrees, double tiltDegrees)
        {
            var r = Math.Min(1, tiltDegrees / maxTilt) * DomeRadius;
            var a = panDegrees * Math.PI / 180;
            return new PointF((float)(DomeCenter.X + r * Math.Sin(a)), (float)(DomeCenter.Y - r * Math.Cos(a)));
        }

        private void currentAngles(out double panDegrees, out double tiltDegrees)
        {
            LyreKinematics.PadAngles(_calibration, _pan16, _tilt16, out panDegrees, out tiltDegrees);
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
            // Centre : faisceau vertical, le Pan ne change pas
            currentAngles(out var pan, out _);
            pick(pan, 0);
        }

        private void pickAt(Point point)
        {
            var dx = point.X - DomeCenter.X;
            var dy = point.Y - DomeCenter.Y;
            // Hors du dôme pendant le glisser : on reste sur le bord
            var r = Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / DomeRadius);
            double pan;
            // Tout près du centre, l'angle ne veut rien dire : le Pan ne bouge pas
            if (r < 0.03) currentAngles(out pan, out _);
            else pan = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
            pick(pan, r * maxTilt);
        }

        private void pick(double panDegrees, double tiltDegrees)
        {
            // Au plus près de la position actuelle : le Pan continue après un tour au lieu de revenir à 0°
            LyreKinematics.PadDmxFrom(_calibration, panDegrees, tiltDegrees, _pan16, _tilt16, out _pan16, out _tilt16);
            Invalidate();
            AimPicked?.Invoke(panDegrees, tiltDegrees);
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
                var values = $"Pan {_pan16 >> 8} · Tilt {_tilt16 >> 8}";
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
            var c = DomeCenter;
            var radius = DomeRadius;
            var dome = new RectangleF(c.X - radius, c.Y - radius, radius * 2, radius * 2);
            using (var background = new SolidBrush(palette.Canvas)) g.FillEllipse(background, dome);

            using (var grid = new Pen(palette.Border))
            using (var axis = new Pen(palette.MutedText) { DashStyle = DashStyle.Dash })
            using (var small = new Font("Segoe UI", 7f))
            using (var muted = new SolidBrush(palette.MutedText))
            {
                // Cercles tous les 45° de Tilt ; l'horizon (90°) en pointillé si la course va au-delà
                for (double tilt = 45; tilt < maxTilt - 1; tilt += 45)
                {
                    var r = (float)(tilt / maxTilt * radius);
                    var horizon = Math.Abs(tilt - 90) < 0.1;
                    g.DrawEllipse(horizon ? axis : grid, c.X - r, c.Y - r, r * 2, r * 2);
                    if (horizon) g.DrawString("horizon", small, muted, c.X + r * 0.71f, c.Y + r * 0.71f);
                }
                // Rayons tous les 45° de Pan : devant / derrière et gauche / droite marqués
                for (int pan = 0; pan < 360; pan += 45)
                {
                    g.DrawLine(pan % 90 == 0 ? axis : grid, c, pointOf(pan, maxTilt));
                }
                using (var border = new Pen(palette.MutedText)) g.DrawEllipse(border, dome);

                void label(string text, float x, float y)
                {
                    var size = g.MeasureString(text, small);
                    g.DrawString(text, small, muted, x - size.Width / 2, y - size.Height / 2);
                }
                label("Devant", c.X, pad.Top + DomeMargin / 2f);
                label("Derrière", c.X, pad.Bottom - DomeMargin / 2f);
                label("G", pad.Left + DomeMargin / 2f, c.Y);
                label("D", pad.Right - DomeMargin / 2f, c.Y);

                // Angles de la position, dans les coins du bas
                currentAngles(out var panDegrees, out var tiltDegrees);
                var bottom = pad.Bottom - g.MeasureString("0", small).Height;
                g.DrawString($"Pan {panDegrees:0}°", small, muted, pad.Left, bottom);
                var tiltText = $"Tilt {tiltDegrees:0}°";
                g.DrawString(tiltText, small, muted, pad.Right - g.MeasureString(tiltText, small).Width, bottom);
            }

            // Tache de lumière : plus large quand le zoom s'ouvre
            currentAngles(out var aimPan, out var aimTilt);
            var center = pointOf(aimPan, aimTilt);
            var spotRadius = (float)(5 + 26 * (beamAngle - NarrowAngle) / (WideAngle - NarrowAngle));
            var spot = new RectangleF(center.X - spotRadius, center.Y - spotRadius, spotRadius * 2, spotRadius * 2);
            var clip = g.Clip;
            using (var domePath = new GraphicsPath())
            {
                domePath.AddEllipse(dome);
                g.SetClip(domePath);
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
