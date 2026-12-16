using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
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
    /// Lyre qui joue un mouvement généré (<see cref="SetMovement"/>) : le pavé montre son tracé et son centre,
    /// glisser déplace ce centre (la tache suit la lyre) ; <see cref="AimReleased"/> au relâcher.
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

        // Mouvement généré joué par la lyre : nom, tracé et centre en angles du pavé (Pan, Tilt) ; null : aucun
        private string _movementName;
        private List<PointF> _movementOutline;
        private PointF? _movementCenter;
        private static readonly Color MovementColor = Color.FromArgb(255, 170, 40);

        // Plusieurs lyres sélectionnées : le nom de celle qui est réglée, les autres montrées à côté
        private string _lyreName;
        private List<OtherLyre> _others = new List<OtherLyre>();

        /// <summary>Autre lyre sélectionnée, montrée sur le pavé (angles du pavé en degrés, depuis sa calibration).</summary>
        public sealed class OtherLyre
        {
            public string Name;
            public double Pan, Tilt;
            public Color Beam;
            /// <summary>Mouvement généré qu'elle joue : tracé et centre (angles du pavé), sinon null.</summary>
            public List<PointF> Outline;
            public PointF? Center;
        }

        /// <summary>
        /// Direction choisie : Pan en degrés depuis « devant », vers la droite (0 à 360°), et Tilt en degrés
        /// depuis la verticale. Chaque lyre la convertit en DMX avec sa calibration (<see cref="LyreKinematics.PadDmx"/>).
        /// </summary>
        public event Action<double, double> AimPicked;

        /// <summary>Fin d'un glisser sur le pavé (bouton relâché).</summary>
        public event EventHandler AimReleased;

        /// <summary>Un mouvement généré est montré : glisser déplace son centre au lieu de la position de la lyre.</summary>
        public bool ShowsMovement => _movementCenter != null;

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

        /// <summary>
        /// Mouvement généré joué par la lyre affichée : son nom, son tracé et son centre (Pan, Tilt du pavé en degrés).
        /// <paramref name="name"/> null : aucun mouvement, le pavé règle la position de la lyre.
        /// </summary>
        public void SetMovement(string name, IList<PointF> outline, PointF center)
        {
            // Pendant le glisser, le centre est celui de la souris (le show le rattrape)
            if (_dragging && _movementCenter != null && name != null)
            {
                _movementOutline = outline == null ? null : new List<PointF>(outline);
                Invalidate();
                return;
            }
            if (name == null)
            {
                if (_movementCenter == null) return;
                _movementName = null;
                _movementOutline = null;
                _movementCenter = null;
                Invalidate();
                return;
            }
            _movementName = name;
            _movementOutline = outline == null ? null : new List<PointF>(outline);
            _movementCenter = center;
            Invalidate();
        }

        /// <summary>
        /// Plusieurs lyres sélectionnées : nom de la lyre réglée par le pavé (la dernière sélectionnée) et les
        /// autres, montrées avec leur tache, leur nom et leur mouvement. Une seule lyre : <paramref name="others"/> vide.
        /// </summary>
        public void SetOtherLyres(string name, IList<OtherLyre> others)
        {
            _lyreName = name;
            _others = others == null ? new List<OtherLyre>() : new List<OtherLyre>(others);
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
            endDrag();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) endDrag();
        }

        private void endDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            Capture = false;
            AimReleased?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || !PadBounds.Contains(e.Location)) return;
            // Centre : faisceau vertical, le Pan ne change pas
            currentAngles(out var pan, out _);
            if (_movementCenter != null) pan = _movementCenter.Value.X;
            pick(pan, 0);
            AimReleased?.Invoke(this, EventArgs.Empty);
        }

        private void pickAt(Point point)
        {
            var dx = point.X - DomeCenter.X;
            var dy = point.Y - DomeCenter.Y;
            // Hors du dôme pendant le glisser : on reste sur le bord
            var r = Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / DomeRadius);
            double pan;
            // Tout près du centre, l'angle ne veut rien dire : le Pan ne bouge pas
            if (r < 0.03)
            {
                if (_movementCenter != null) pan = _movementCenter.Value.X;
                else currentAngles(out pan, out _);
            }
            else pan = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
            pick(pan, r * maxTilt);
        }

        private void pick(double panDegrees, double tiltDegrees)
        {
            if (_movementCenter != null)
            {
                // Mouvement : le centre suit la souris, la lyre (la tache) suit le mouvement recalculé
                _movementCenter = new PointF((float)panDegrees, (float)Math.Min(tiltDegrees, maxTilt));
                Invalidate();
                AimPicked?.Invoke(panDegrees, tiltDegrees);
                return;
            }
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
                var values = _movementCenter != null ? $"Mouvement {_movementName}" : $"Pan {_pan16 >> 8} · Tilt {_tilt16 >> 8}";
                var room = PadSize - g.MeasureString("Position", bold).Width - 4;
                while (values.Length > 4 && g.MeasureString(values, font).Width > room) values = values.Substring(0, values.Length - 2) + "…";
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

            paintOthers(g, dome);
            paintMovement(g, dome);

            var marker = new RectangleF(center.X - 6, center.Y - 6, 12, 12);
            using (var outer = new Pen(Color.Black, 3)) g.DrawEllipse(outer, marker);
            using (var inner = new Pen(Color.White, 1.5f)) g.DrawEllipse(inner, marker);
            if (_others.Count > 0) paintName(g, _lyreName, center, bold: true);
        }

        /// <summary>Autres lyres sélectionnées : tracé de leur mouvement (plus discret), leur centre, leur tache et leur nom.</summary>
        private void paintOthers(Graphics g, RectangleF dome)
        {
            if (_others.Count == 0) return;
            var clip = g.Clip;
            using (var domePath = new GraphicsPath())
            {
                domePath.AddEllipse(RectangleF.Inflate(dome, 1, 1));
                g.SetClip(domePath);
                using (var pen = new Pen(Color.FromArgb(150, MovementColor), 1.2f) { DashStyle = DashStyle.Dot })
                {
                    foreach (var other in _others.Where(x => x.Outline != null && x.Outline.Count >= 2))
                    {
                        g.DrawLines(pen, other.Outline.ConvertAll(x => pointOf(x.X, x.Y)).ToArray());
                    }
                }
            }
            g.Clip = clip;

            foreach (var other in _others)
            {
                if (other.Center != null)
                {
                    var c = pointOf(other.Center.Value.X, other.Center.Value.Y);
                    using (var pen = new Pen(Color.FromArgb(170, MovementColor), 1.5f))
                    {
                        g.DrawLine(pen, c.X - 5, c.Y, c.X + 5, c.Y);
                        g.DrawLine(pen, c.X, c.Y - 5, c.X, c.Y + 5);
                    }
                }
                var spot = pointOf(other.Pan, other.Tilt);
                var marker = new RectangleF(spot.X - 5, spot.Y - 5, 10, 10);
                if (isLit(other.Beam))
                {
                    using (var brush = new SolidBrush(Color.FromArgb(200, other.Beam))) g.FillEllipse(brush, marker);
                }
                using (var outer = new Pen(Color.Black, 2.5f)) g.DrawEllipse(outer, marker);
                using (var inner = new Pen(Color.FromArgb(200, 200, 200), 1f)) g.DrawEllipse(inner, marker);
                paintName(g, other.Name, spot, bold: false);
            }
        }

        /// <summary>Nom d'une lyre sous sa tache (avec un contour sombre pour rester lisible).</summary>
        private static void paintName(Graphics g, string name, PointF spot, bool bold)
        {
            if (string.IsNullOrEmpty(name)) return;
            using (var font = new Font("Segoe UI", 7f, bold ? FontStyle.Bold : FontStyle.Regular))
            {
                var size = g.MeasureString(name, font);
                var x = spot.X - size.Width / 2;
                var y = spot.Y + 7;
                using (var shadow = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
                {
                    foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) }) g.DrawString(name, font, shadow, x + dx, y + dy);
                }
                using (var text = new SolidBrush(Color.White)) g.DrawString(name, font, text, x, y);
            }
        }

        /// <summary>Mouvement généré : son tracé en pointillé et son centre (croix), qu'on déplace en glissant.</summary>
        private void paintMovement(Graphics g, RectangleF dome)
        {
            if (_movementCenter == null) return;
            var clip = g.Clip;
            using (var domePath = new GraphicsPath())
            {
                domePath.AddEllipse(RectangleF.Inflate(dome, 1, 1));
                g.SetClip(domePath);
                if (_movementOutline != null && _movementOutline.Count >= 2)
                {
                    var points = _movementOutline.ConvertAll(x => pointOf(x.X, x.Y)).ToArray();
                    using (var shadow = new Pen(Color.FromArgb(120, 0, 0, 0), 3.5f)) g.DrawLines(shadow, points);
                    using (var pen = new Pen(MovementColor, 1.6f) { DashStyle = DashStyle.Dash }) g.DrawLines(pen, points);
                }
            }
            g.Clip = clip;

            var c = pointOf(_movementCenter.Value.X, _movementCenter.Value.Y);
            using (var shadow = new Pen(Color.FromArgb(160, 0, 0, 0), 4f))
            using (var pen = new Pen(MovementColor, 2f))
            {
                foreach (var p in new[] { shadow, pen })
                {
                    g.DrawLine(p, c.X - 7, c.Y, c.X + 7, c.Y);
                    g.DrawLine(p, c.X, c.Y - 7, c.X, c.Y + 7);
                }
            }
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
