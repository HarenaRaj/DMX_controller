using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Aperçu d'un mouvement généré, en vraies directions : le demi-ballon que balaie le faisceau, vu du dessus,
    /// comme le pavé de position. Centre = vertical, bord = plus basse hauteur atteinte (l'horizon pour un Tilt
    /// de 180°) ; autour du centre la direction (en haut devant, à droite la droite). Le tracé de chaque lyre,
    /// ses pas, et un point qui le parcourt à la vitesse réglée. Glisser : choisir la direction visée ; double-clic : devant.
    /// </summary>
    public class HMovementPreview : Control, IThemeable
    {
        // Marges autour du dôme : libellés Devant / Derrière en haut et en bas, Gauche / Droite sur les côtés
        private const int MarginY = 14;
        private const int MarginX = 44;
        private const int LegendHeight = 18;
        private const int PathSamples = 360;

        private readonly Timer _timer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private MovementData _movement = new MovementData();
        private int _cycleMs = 4000;
        private IReadOnlyList<string> _lyres = new[] { "Lyre" };
        private IReadOnlyList<LyreCalibrationData> _calibrations = new LyreCalibrationData[0];
        private double _lowestElevation = -45;
        private bool _roundTrip;

        /// <summary>Où en sont les lyres (en tours depuis le premier pas) : l'aperçu se cale dessus ; null : sa propre horloge.</summary>
        public Func<double?> TimelineSource { get; set; }
        private bool _dragging;

        /// <summary>Direction visée choisie à la souris : azimut (0 = devant, + = droite) et hauteur, en degrés.</summary>
        public event Action<double, double> AimPicked;

        public HMovementPreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(340, 200);
            Cursor = Cursors.Hand;
            _timer = new Timer { Interval = 30 };
            _timer.Tick += (s, e) => Invalidate();
        }

        /// <summary>Réglages affichés, durée d'un tour, lyres (de gauche à droite) et plus basse hauteur atteinte.</summary>
        public void SetMovement(MovementData movement, int cycleMs, IReadOnlyList<string> lyres, double lowestElevation,
            IReadOnlyList<LyreCalibrationData> calibrations = null)
        {
            _movement = MovementGenerator.Normalize(movement);
            _cycleMs = Math.Max(100, cycleMs);
            _lyres = lyres != null && lyres.Count > 0 ? lyres : new[] { "Lyre" };
            _lowestElevation = lowestElevation;
            _calibrations = calibrations ?? new LyreCalibrationData[0];
            var count = _lyres.Count;
            _roundTrip = Enumerable.Range(0, count).Any(rank => MovementGenerator.GoesAroundVertical(_movement, rank, count, calibrationOf(rank)));
            Invalidate();
        }

        private LyreCalibrationData calibrationOf(int rank) => rank < _calibrations.Count ? _calibrations[rank] : null;

        public void ApplyTheme() => Invalidate();

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) _timer.Start();
            else _timer.Stop();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Visible) _timer.Start();
        }

        private PointF center => new PointF(Width / 2f, MarginY + radius);

        private float radius => Math.Max(10, Math.Min(Width / 2f - MarginX, (Height - LegendHeight - 2 * MarginY) / 2f));

        /// <summary>Hauteur au bord du dôme : l'horizon, ou plus bas si les lyres y descendent.</summary>
        private double edgeElevation => Math.Min(0, _lowestElevation);

        private PointF toScreen(double azimuth, double elevation)
        {
            var r = Math.Max(0, Math.Min(1, (90 - elevation) / (90 - edgeElevation))) * radius;
            var a = azimuth * Math.PI / 180;
            return new PointF((float)(center.X + r * Math.Sin(a)), (float)(center.Y - r * Math.Cos(a)));
        }

        /// <summary>Cercle d'une hauteur (même rayon dans toutes les directions).</summary>
        private RectangleF ringOf(double elevation)
        {
            var r = center.Y - toScreen(0, elevation).Y;
            return new RectangleF(center.X - r, center.Y - r, r * 2, r * 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = ThemeManager.Palette;
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? palette.Canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var c = center;
            var dome = ringOf(edgeElevation);

            using (var fill = new SolidBrush(palette.Surface))
            using (var unreachable = new HatchBrush(HatchStyle.BackwardDiagonal, Color.FromArgb(70, palette.MutedText), Color.Transparent))
            using (var border = new Pen(palette.Border))
            using (var grid = new Pen(Color.FromArgb(70, palette.MutedText)) { DashStyle = DashStyle.Dot })
            using (var horizon = new Pen(Color.FromArgb(140, palette.MutedText)) { DashStyle = DashStyle.Dash })
            using (var font = new Font("Segoe UI", 7.5F))
            using (var muted = new SolidBrush(palette.MutedText))
            {
                g.FillEllipse(fill, dome);
                // Hors d'atteinte : l'anneau sous la plus basse hauteur (course de Tilt de moins de 180°)
                if (_lowestElevation > edgeElevation + 0.5)
                {
                    using (var ring = new GraphicsPath())
                    {
                        ring.AddEllipse(dome);
                        ring.AddEllipse(ringOf(_lowestElevation));
                        g.FillPath(unreachable, ring);
                    }
                }
                // Hauteurs tous les 45° ; l'horizon marqué s'il n'est pas le bord
                for (double elevation = 45; elevation > edgeElevation + 1; elevation -= 45)
                {
                    g.DrawEllipse(elevation == 0 ? horizon : grid, ringOf(elevation));
                }
                // Directions tous les 45°
                for (int azimuth = 0; azimuth < 360; azimuth += 45)
                {
                    g.DrawLine(grid, c, toScreen(azimuth, edgeElevation));
                }
                g.DrawEllipse(border, dome);

                void label(string text, float x, float y)
                {
                    var size = g.MeasureString(text, font);
                    g.DrawString(text, font, muted, x - size.Width / 2, y - size.Height / 2);
                }
                label("Devant", c.X, dome.Top - MarginY / 2f);
                label("Derrière", c.X, dome.Bottom + MarginY / 2f);
                label("Gauche", dome.Left - MarginX / 2f, c.Y);
                label("Droite", dome.Right + MarginX / 2f, c.Y);
                g.DrawString(edgeElevation < 0 ? "bord : sous l'horizon" : "bord : horizon", font, muted, 0, dome.Bottom - 12);
                g.DrawString("centre : vertical", font, muted, 0, dome.Top);
            }

            var count = _lyres.Count;
            var timeline = TimelineSource?.Invoke();
            var elapsedMs = timeline.HasValue ? timeline.Value * _cycleMs : _clock.ElapsedMilliseconds;
            var progress = MovementGenerator.ProgressAt(_movement, _roundTrip, elapsedMs, _cycleMs);
            for (int rank = 0; rank < count; rank++)
            {
                var color = HDmxMonitorGrid.LedColor(rank);
                using (var pen = new Pen(Color.FromArgb(160, color), 2f))
                {
                    var points = new PointF[PathSamples + 1];
                    for (int i = 0; i <= PathSamples; i++)
                    {
                        points[i] = screenOf(MovementGenerator.DirectionAt(_movement, i / (double)PathSamples, rank, count, calibrationOf(rank)));
                    }
                    g.DrawLines(pen, points);
                }
                using (var step = new SolidBrush(Color.FromArgb(210, color)))
                {
                    for (int i = 0; i < _movement.Points; i++)
                    {
                        var p = screenOf(MovementGenerator.DirectionAt(_movement, i / (double)_movement.Points, rank, count, calibrationOf(rank)));
                        g.FillEllipse(step, p.X - 2, p.Y - 2, 4, 4);
                    }
                }
                // Direction visée par cette lyre
                MovementGenerator.AimOf(_movement, rank, count, out var aimAzimuth, out var aimElevation, calibrationOf(rank));
                var aim = toScreen(aimAzimuth, aimElevation);
                using (var cross = new Pen(color, 1.5f))
                {
                    g.DrawLine(cross, aim.X - 6, aim.Y, aim.X + 6, aim.Y);
                    g.DrawLine(cross, aim.X, aim.Y - 6, aim.X, aim.Y + 6);
                }
                var head = screenOf(MovementGenerator.DirectionAt(_movement, progress, rank, count, calibrationOf(rank)));
                using (var halo = new SolidBrush(Color.FromArgb(80, color)))
                using (var dot = new SolidBrush(color))
                using (var outline = new Pen(palette.Text, 1.5f))
                {
                    g.FillEllipse(halo, head.X - 9, head.Y - 9, 18, 18);
                    g.FillEllipse(dot, head.X - 5, head.Y - 5, 10, 10);
                    g.DrawEllipse(outline, head.X - 5, head.Y - 5, 10, 10);
                }
            }

            // Lyres (de gauche à droite) : leur couleur, sous le dôme
            using (var font = new Font("Segoe UI", 8F))
            {
                var x = 0f;
                var y = Height - LegendHeight + 2;
                for (int rank = 0; rank < count && x < Width - 30; rank++)
                {
                    using (var brush = new SolidBrush(HDmxMonitorGrid.LedColor(rank)))
                    {
                        g.FillEllipse(brush, x, y + 3, 8, 8);
                        g.DrawString(_lyres[rank], font, brush, x + 10, y);
                        x += 18 + g.MeasureString(_lyres[rank], font).Width;
                    }
                }
            }
        }

        private PointF screenOf(Vec3 direction)
        {
            LyreKinematics.Angles(direction, out var azimuth, out var elevation);
            return toScreen(azimuth, elevation);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _movement.Focus) return;
            _dragging = true;
            pickAim(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) pickAim(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            if (_movement.Focus) return;
            AimPicked?.Invoke(0, MovementData.DefaultElevation);
        }

        private void pickAim(Point location)
        {
            var dx = location.X - center.X;
            var dy = location.Y - center.Y;
            var r = Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / radius);
            var azimuth = Math.Atan2(dx, -dy) * 180 / Math.PI;
            var elevation = 90 - r * (90 - edgeElevation);
            // Arrondi à 5° : on retombe facilement sur « devant » ou « à l'horizontale »
            AimPicked?.Invoke(Math.Round(azimuth / 5) * 5, Math.Round(elevation / 5) * 5);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
