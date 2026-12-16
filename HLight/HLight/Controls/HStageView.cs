using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Scène vue en 3D (perspective) : plancher, mur du fond, projecteurs, faisceaux dans la fumée et taches
    /// de lumière là où ils touchent. Repère en mètres : X à droite du centre (vu du public), profondeur depuis
    /// le bord de scène vers le fond, hauteur au-dessus du sol. Glisser : tourner autour de la scène ;
    /// molette : zoom ; double-clic : vue du public. Clic sur un projecteur : il est sélectionné ; avec
    /// <see cref="Editable"/>, le glisser le déplace (Maj : en hauteur) ; avec <see cref="Picking"/>, un clic
    /// sur le sol ou le mur donne un point visé. Les projecteurs sont donnés à chaque image
    /// (<see cref="SetFixtures"/>) : la vue ne connaît ni le DMX ni le show.
    /// </summary>
    public sealed class HStageView : Control, IThemeable
    {
        /// <summary>Un projecteur tel qu'il éclaire en ce moment.</summary>
        public sealed class Fixture
        {
            public string Name;
            /// <summary>Position en mètres (à droite, vers le fond, hauteur de la lentille).</summary>
            public double X, Depth, Height;
            /// <summary>Direction du faisceau (à droite, vers le fond, vers le haut) ; normalisée par la vue.</summary>
            public double DirX, DirDepth, DirUp;
            /// <summary>Ouverture totale du faisceau, en degrés.</summary>
            public double BeamAngle = 25;
            public Color Color = Color.White;
            /// <summary>0 = éteint, 1 = plein feu.</summary>
            public double Intensity;
            public bool IsLyre;
            /// <summary>Lyre accrochée tête en bas (socle au-dessus de la tête).</summary>
            public bool Hanging;
        }

        public enum Preset { Audience, Top, Side }

        private const double MaxBeamLength = 25;
        private const int EdgeRays = 28;
        private static readonly Color Background = Color.FromArgb(10, 10, 14);

        private IList<Fixture> _fixtures = new List<Fixture>();
        private double _stageWidth = 10, _stageDepth = 6, _wallHeight = 5;

        // Caméra en orbite autour d'un point de la scène
        private double _yaw, _pitch, _distance;
        private Point _dragStart;
        private double _dragYaw, _dragPitch;

        // Glisser : tourner la vue, déplacer un projecteur sur son plan horizontal, ou le monter / descendre
        private enum DragKind { None, Orbit, Move, Lift }
        private DragKind _drag;
        private int _dragIndex;
        private V3 _dragGrab, _dragFrom;
        private bool _dragMoved;

        // Lentille de chaque projecteur à l'écran (dernière image), pour le clic
        private PointF?[] _lenses = new PointF?[0];
        private float[] _lensRadius = new float[0];

        /// <summary>Hauteur maximale d'un projecteur, en mètres.</summary>
        public const double MaxHeight = 15;
        public const double MaxSide = 30, MinDepth = -10, MaxDepth = 30;

        /// <summary>Projecteur cliqué (sélectionné).</summary>
        public event Action<int> FixtureClicked;

        /// <summary>Projecteur en cours de déplacement : sa nouvelle place (à droite, vers le fond, hauteur).</summary>
        public event Action<int, double, double, double> FixtureDragged;

        /// <summary>Déplacement terminé (bouton relâché).</summary>
        public event Action<int> FixtureDropped;

        /// <summary>Point de la scène cliqué en mode <see cref="Picking"/> (à droite, vers le fond, hauteur).</summary>
        public event Action<double, double, double> PointPicked;

        /// <summary>Les projecteurs se déplacent à la souris.</summary>
        public bool Editable { get; set; }

        /// <summary>Le prochain clic sur le sol ou le mur donne un point (<see cref="PointPicked"/>).</summary>
        public bool Picking
        {
            get => _picking;
            set
            {
                _picking = value;
                Cursor = value ? Cursors.Cross : Cursors.SizeAll;
                Invalidate();
            }
        }
        private bool _picking;

        /// <summary>Projecteur sélectionné (cerclé), −1 : aucun.</summary>
        public int SelectedIndex
        {
            get => _selectedIndex;
            set
            {
                if (_selectedIndex == value) return;
                _selectedIndex = value;
                Invalidate();
            }
        }
        private int _selectedIndex = -1;

        public HStageView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.SizeAll;
            SetView(Preset.Audience);
        }

        /// <summary>Fumée : 0 = faisceaux invisibles dans l'air (seulement les taches), 1 = fumée épaisse.</summary>
        public double Haze { get; set; } = 0.55;

        public bool ShowNames { get; set; } = true;

        /// <summary>Taille de la scène en mètres (largeur, profondeur) et hauteur du mur du fond.</summary>
        public void SetStage(double width, double depth, double wallHeight)
        {
            _stageWidth = Math.Max(2, width);
            _stageDepth = Math.Max(2, depth);
            _wallHeight = Math.Max(2, wallHeight);
        }

        public void SetFixtures(IList<Fixture> fixtures)
        {
            _fixtures = fixtures ?? new List<Fixture>();
            Invalidate();
        }

        public void SetView(Preset preset)
        {
            switch (preset)
            {
                case Preset.Top:
                    _yaw = 0;
                    _pitch = 88;
                    _distance = 16;
                    break;
                case Preset.Side:
                    _yaw = 70;
                    _pitch = 18;
                    _distance = 15;
                    break;
                default:
                    _yaw = 0;
                    _pitch = 16;
                    _distance = 14;
                    break;
            }
            Invalidate();
        }

        public void ApplyTheme() => Invalidate();

        // ---------------------------------------------------------------- Souris

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Width < 20 || Height < 20) return;
            setupCamera();
            if (e.Button == MouseButtons.Right && _picking)
            {
                PointPicked?.Invoke(double.NaN, double.NaN, double.NaN);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            _dragStart = e.Location;
            _dragMoved = false;

            if (_picking)
            {
                if (pickPoint(e.Location, out var point)) PointPicked?.Invoke(point.X, point.Y, point.Z);
                return;
            }

            // Les champs de saisie ailleurs dans la fenêtre valident leur valeur
            if (!Focused) Focus();
            var index = fixtureAt(e.Location);
            if (index >= 0)
            {
                // Le clic peut ouvrir le panneau de placement (la vue change de taille) : on ne glisse qu'ensuite
                var editable = Editable;
                SelectedIndex = index;
                FixtureClicked?.Invoke(index);
                if (editable)
                {
                    var f = _fixtures[index];
                    _dragIndex = index;
                    _dragFrom = new V3(f.X, f.Depth, f.Height);
                    // Maj : en hauteur ; plan horizontal vu par la tranche (vue de côté rasante) : en hauteur aussi
                    _drag = (ModifierKeys & Keys.Shift) != 0 || !planeHit(e.Location, f.Height, out _dragGrab) ? DragKind.Lift : DragKind.Move;
                    Capture = true;
                    return;
                }
            }
            _drag = DragKind.Orbit;
            _dragYaw = _yaw;
            _dragPitch = _pitch;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            switch (_drag)
            {
                case DragKind.Orbit:
                    _yaw = clamp(_dragYaw + (e.X - _dragStart.X) * 0.35, -85, 85);
                    _pitch = clamp(_dragPitch + (e.Y - _dragStart.Y) * 0.3, 3, 89);
                    Invalidate();
                    break;
                case DragKind.Move:
                    if (Math.Abs(e.X - _dragStart.X) + Math.Abs(e.Y - _dragStart.Y) < 3 && !_dragMoved) break;
                    setupCamera();
                    if (planeHit(e.Location, _dragFrom.Z, out var point))
                    {
                        var to = _dragFrom + (point - _dragGrab);
                        _dragMoved = true;
                        FixtureDragged?.Invoke(_dragIndex, round(clamp(to.X, -MaxSide, MaxSide)), round(clamp(to.Y, MinDepth, MaxDepth)), _dragFrom.Z);
                    }
                    break;
                case DragKind.Lift:
                    if (Math.Abs(e.Y - _dragStart.Y) < 3 && !_dragMoved) break;
                    setupCamera();
                    // Un pixel vers le haut = la hauteur d'un pixel à la distance du projecteur
                    var distance = Math.Max(1, (_dragFrom - _eye).Dot(_forward));
                    var height = _dragFrom.Z + (_dragStart.Y - e.Y) * distance / _focal;
                    _dragMoved = true;
                    FixtureDragged?.Invoke(_dragIndex, _dragFrom.X, _dragFrom.Y, round(clamp(height, 0, MaxHeight)));
                    break;
                default:
                    if (!_picking) Cursor = Editable && fixtureAt(e.Location) >= 0 ? Cursors.Hand : Cursors.SizeAll;
                    break;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var dropped = (_drag == DragKind.Move || _drag == DragKind.Lift) && _dragMoved;
            _drag = DragKind.None;
            Capture = false;
            if (dropped) FixtureDropped?.Invoke(_dragIndex);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture || _drag == DragKind.None) return;
            var dropped = (_drag == DragKind.Move || _drag == DragKind.Lift) && _dragMoved;
            _drag = DragKind.None;
            if (dropped) FixtureDropped?.Invoke(_dragIndex);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _distance = clamp(_distance * (e.Delta > 0 ? 0.9 : 1.1), 5, 40);
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (_picking || (Editable && fixtureAt(e.Location) >= 0)) return;
            SetView(Preset.Audience);
        }

        /// <summary>Projecteur sous la souris (le plus proche de la caméra s'ils se chevauchent), ou −1.</summary>
        private int fixtureAt(Point point)
        {
            var best = -1;
            var bestDistance = double.MaxValue;
            for (int i = 0; i < _lenses.Length && i < _fixtures.Count; i++)
            {
                if (_lenses[i] == null) continue;
                var p = _lenses[i].Value;
                var d = Math.Sqrt((p.X - point.X) * (p.X - point.X) + (p.Y - point.Y) * (p.Y - point.Y));
                if (d > Math.Max(9, _lensRadius[i] + 3)) continue;
                var f = _fixtures[i];
                var fromEye = (new V3(f.X, f.Depth, f.Height) - _eye).Length;
                if (fromEye < bestDistance)
                {
                    bestDistance = fromEye;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Rayon de la caméra passant par un point de l'écran.</summary>
        private V3 rayThrough(Point point)
        {
            return (_forward * _focal + _right * (point.X - _center.X) + _up * (_center.Y - point.Y)).Normalized();
        }

        /// <summary>Point du plan horizontal à <paramref name="height"/> m sous la souris.</summary>
        private bool planeHit(Point point, double height, out V3 hit)
        {
            hit = default(V3);
            var dir = rayThrough(point);
            if (Math.Abs(dir.Z) < 0.03) return false;
            var t = (height - _eye.Z) / dir.Z;
            if (t <= 0 || t > 200) return false;
            hit = _eye + dir * t;
            return true;
        }

        /// <summary>Point du sol (scène ou salle) ou du mur du fond sous la souris.</summary>
        private bool pickPoint(Point point, out V3 hit)
        {
            hit = default(V3);
            var dir = rayThrough(point);
            var best = double.MaxValue;
            if (dir.Z < -1e-6)
            {
                var t = -_eye.Z / dir.Z;
                if (t > 0 && t < best)
                {
                    best = t;
                    hit = _eye + dir * t;
                }
            }
            if (dir.Y > 1e-6)
            {
                var t = (_stageDepth - _eye.Y) / dir.Y;
                var p = _eye + dir * t;
                if (t > 0 && t < best && p.Z >= 0 && p.Z <= _wallHeight && Math.Abs(p.X) <= wallHalfWidth)
                {
                    best = t;
                    hit = p;
                }
            }
            if (best == double.MaxValue) return false;
            // Un point derrière le mur ou loin dans la salle : on le ramène sur le sol devant le mur
            hit = new V3(round(clamp(hit.X, -MaxSide, MaxSide)), round(clamp(hit.Y, MinDepth, _stageDepth)), round(clamp(hit.Z, 0, _wallHeight)));
            return true;
        }

        private static double round(double meters) => Math.Round(meters * 20) / 20;   // 5 cm

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            // La molette arrive à la vue sans voler le focus d'un champ de saisie ailleurs
            if (FindForm()?.ActiveControl == null) Focus();
        }

        // ---------------------------------------------------------------- Géométrie

        private struct V3
        {
            public double X, Y, Z;   // Y = profondeur (vers le fond)
            public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
            public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static V3 operator *(V3 a, double k) => new V3(a.X * k, a.Y * k, a.Z * k);
            public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
            public V3 Cross(V3 b) => new V3(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
            public double Length => Math.Sqrt(Dot(this));
            public V3 Normalized() { var l = Length; return l < 1e-9 ? new V3(0, 0, 1) : this * (1 / l); }
        }

        // Caméra de l'image en cours
        private V3 _eye, _right, _up, _forward;
        private double _focal;
        private PointF _center;

        private void setupCamera()
        {
            var target = new V3(0, _stageDepth * 0.45, 1.3);
            var yaw = _yaw * Math.PI / 180;
            var pitch = _pitch * Math.PI / 180;
            _eye = target + new V3(Math.Sin(yaw) * Math.Cos(pitch), -Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(pitch)) * _distance;
            _forward = (target - _eye).Normalized();
            var worldUp = Math.Abs(_forward.Z) > 0.99 ? new V3(0, 1, 0) : new V3(0, 0, 1);
            _right = _forward.Cross(worldUp).Normalized();
            _up = _right.Cross(_forward).Normalized();
            _focal = Math.Min(Width, Height * 1.4) / (2 * Math.Tan(25 * Math.PI / 180));
            _center = new PointF(Width / 2f, Height / 2f);
        }

        /// <summary>Point de l'écran d'un point de la scène ; false derrière la caméra.</summary>
        private bool project(V3 p, out PointF screen)
        {
            var d = p - _eye;
            var z = d.Dot(_forward);
            if (z < 0.15)
            {
                screen = PointF.Empty;
                return false;
            }
            screen = new PointF((float)(_center.X + _focal * d.Dot(_right) / z), (float)(_center.Y - _focal * d.Dot(_up) / z));
            return true;
        }

        private bool projectAll(IEnumerable<V3> points, out PointF[] screen)
        {
            var list = new List<PointF>();
            foreach (var p in points)
            {
                if (!project(p, out var s))
                {
                    screen = null;
                    return false;
                }
                list.Add(s);
            }
            screen = list.ToArray();
            return true;
        }

        // Surfaces touchées par les faisceaux
        private enum Surface { None, Floor, Wall }

        private double wallHalfWidth => _stageWidth / 2 + 2;

        /// <summary>Premier obstacle d'un rayon : plancher (scène et salle) ou mur du fond.</summary>
        private Surface hit(V3 origin, V3 dir, out double t)
        {
            t = MaxBeamLength;
            var surface = Surface.None;
            if (dir.Z < -1e-6)
            {
                var tf = -origin.Z / dir.Z;
                if (tf > 0 && tf < t)
                {
                    t = tf;
                    surface = Surface.Floor;
                }
            }
            if (dir.Y > 1e-6)
            {
                var tw = (_stageDepth - origin.Y) / dir.Y;
                if (tw > 0 && tw < t)
                {
                    var p = origin + dir * tw;
                    if (p.Z >= 0 && p.Z <= _wallHeight && Math.Abs(p.X) <= wallHalfWidth)
                    {
                        t = tw;
                        surface = Surface.Wall;
                    }
                }
            }
            return surface;
        }

        /// <summary>Distance d'un rayon jusqu'au plan de la surface (sans limite de bord), ou −1.</summary>
        private double toPlane(Surface surface, V3 origin, V3 dir)
        {
            if (surface == Surface.Floor) return dir.Z < -1e-6 ? -origin.Z / dir.Z : -1;
            if (surface == Surface.Wall) return dir.Y > 1e-6 ? (_stageDepth - origin.Y) / dir.Y : -1;
            return -1;
        }

        // ---------------------------------------------------------------- Dessin

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Background);
            if (Width < 20 || Height < 20) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            setupCamera();

            paintRoom(g);

            _lenses = new PointF?[_fixtures.Count];
            _lensRadius = new float[_fixtures.Count];
            var beams = _fixtures.Select((f, i) => new Beam(this, f, i)).ToList();
            foreach (var beam in beams.Where(x => x.Lit)) paintPool(g, beam);
            paintLabels(g);
            // Du plus loin au plus proche : les faisceaux proches passent devant
            foreach (var beam in beams.Where(x => x.Lit).OrderByDescending(x => (x.Origin - _eye).Length)) paintBeam(g, beam);
            foreach (var beam in beams.OrderByDescending(x => (x.Origin - _eye).Length)) paintFixture(g, beam);

            using (var font = new Font("Segoe UI", 8.5f))
            using (var brush = new SolidBrush(Color.FromArgb(150, 150, 160)))
            {
                var help = _picking
                    ? "Cliquez sur le sol ou le mur : le projecteur vise ce point · clic droit : annuler"
                    : Editable
                        ? "Glisser un projecteur : le déplacer · Maj + glisser : le monter / descendre · glisser ailleurs : tourner · molette : zoom"
                        : "Glisser : tourner · molette : zoom · double-clic : vue du public";
                g.DrawString(help, font, brush, 8, Height - 20);
                if (_fixtures.Count == 0) g.DrawString("Aucun projecteur dans l'univers", font, brush, 8, 8);
            }
        }

        private void paintRoom(Graphics g)
        {
            var w = _stageWidth / 2;
            var wall = wallHalfWidth;
            // Mur du fond, salle (sol devant la scène), plancher de scène
            fillQuad(g, Color.FromArgb(28, 28, 34), new V3(-wall, _stageDepth, 0), new V3(wall, _stageDepth, 0),
                new V3(wall, _stageDepth, _wallHeight), new V3(-wall, _stageDepth, _wallHeight));
            fillQuad(g, Color.FromArgb(18, 18, 22), new V3(-wall, -7, 0), new V3(wall, -7, 0), new V3(wall, 0, 0), new V3(-wall, 0, 0));
            fillQuad(g, Color.FromArgb(44, 40, 36), new V3(-w, 0, 0), new V3(w, 0, 0), new V3(w, _stageDepth, 0), new V3(-w, _stageDepth, 0));

            using (var grid = new Pen(Color.FromArgb(56, 52, 48)))
            {
                for (double x = Math.Ceiling(-w); x <= w; x += 1) line(g, grid, new V3(x, 0, 0), new V3(x, _stageDepth, 0));
                for (double y = 1; y < _stageDepth; y += 1) line(g, grid, new V3(-w, y, 0), new V3(w, y, 0));
            }
            using (var edge = new Pen(Color.FromArgb(120, 110, 95), 2f)) line(g, edge, new V3(-w, 0, 0), new V3(w, 0, 0));
        }

        /// <summary>« PUBLIC » et « FOND DE SCÈNE », par-dessus les taches de lumière.</summary>
        private void paintLabels(Graphics g)
        {
            using (var font = new Font("Segoe UI", 8f, FontStyle.Bold))
            using (var brush = new SolidBrush(Color.FromArgb(90, 90, 100)))
            {
                if (project(new V3(0, -2.5, 0), out var audience))
                {
                    var size = g.MeasureString("PUBLIC", font);
                    g.DrawString("PUBLIC", font, brush, audience.X - size.Width / 2, audience.Y - size.Height / 2);
                }
                if (project(new V3(0, _stageDepth, _wallHeight - 0.4), out var back))
                {
                    var size = g.MeasureString("FOND DE SCÈNE", font);
                    g.DrawString("FOND DE SCÈNE", font, brush, back.X - size.Width / 2, back.Y - size.Height / 2);
                }
            }
        }

        private void fillQuad(Graphics g, Color color, params V3[] corners)
        {
            if (!projectAll(corners, out var points)) return;
            using (var brush = new SolidBrush(color)) g.FillPolygon(brush, points);
        }

        private void line(Graphics g, Pen pen, V3 a, V3 b)
        {
            if (project(a, out var pa) && project(b, out var pb)) g.DrawLine(pen, pa, pb);
        }

        /// <summary>Faisceau d'un projecteur : rayon central, bord du cône et surface touchée.</summary>
        private sealed class Beam
        {
            public readonly Fixture Fixture;
            public readonly int Index;
            public readonly V3 Origin, Direction;
            public readonly bool Lit;
            public readonly Surface Surface;
            public readonly double Length;
            public readonly V3[] Ends;        // bout de chaque rayon du bord du cône
            public readonly bool[] OnSurface; // ce rayon touche la surface (tache)

            public Beam(HStageView view, Fixture fixture, int index)
            {
                Fixture = fixture;
                Index = index;
                Origin = new V3(fixture.X, fixture.Depth, fixture.Height);
                Direction = new V3(fixture.DirX, fixture.DirDepth, fixture.DirUp).Normalized();
                Lit = fixture.Intensity > 0.01 && fixture.Color.R + fixture.Color.G + fixture.Color.B > 8;
                Surface = view.hit(Origin, Direction, out Length);
                if (!Lit) return;

                // Base orthonormée autour du rayon central
                var helper = Math.Abs(Direction.Z) < 0.9 ? new V3(0, 0, 1) : new V3(1, 0, 0);
                var u = Direction.Cross(helper).Normalized();
                var v = Direction.Cross(u).Normalized();
                var half = Math.Max(1, fixture.BeamAngle) / 2 * Math.PI / 180;
                Ends = new V3[EdgeRays];
                OnSurface = new bool[EdgeRays];
                for (int k = 0; k < EdgeRays; k++)
                {
                    var a = 2 * Math.PI * k / EdgeRays;
                    var edge = (Direction * Math.Cos(half) + (u * Math.Cos(a) + v * Math.Sin(a)) * Math.Sin(half)).Normalized();
                    var t = view.toPlane(Surface, Origin, edge);
                    OnSurface[k] = t > 0 && t < MaxBeamLength;
                    Ends[k] = Origin + edge * (OnSurface[k] ? t : Length);
                }
            }
        }

        /// <summary>Tache de lumière sur la surface touchée (découpée au plancher ou au mur).</summary>
        private void paintPool(Graphics g, Beam beam)
        {
            if (beam.Surface == Surface.None || beam.OnSurface.Count(x => x) < EdgeRays / 2) return;
            if (!projectAll(beam.Ends.Where((p, k) => beam.OnSurface[k]), out var points) || points.Length < 3) return;
            if (!project(beam.Origin + beam.Direction * beam.Length, out var center)) return;

            var clip = g.Clip;
            using (var surface = new GraphicsPath())
            {
                var w = beam.Surface == Surface.Wall ? wallHalfWidth : wallHalfWidth;
                var corners = beam.Surface == Surface.Wall
                    ? new[] { new V3(-w, _stageDepth, 0), new V3(w, _stageDepth, 0), new V3(w, _stageDepth, _wallHeight), new V3(-w, _stageDepth, _wallHeight) }
                    : new[] { new V3(-w, -7, 0), new V3(w, -7, 0), new V3(w, _stageDepth, 0), new V3(-w, _stageDepth, 0) };
                if (projectAll(corners, out var area))
                {
                    surface.AddPolygon(area);
                    g.SetClip(surface, CombineMode.Intersect);
                }
                using (var path = new GraphicsPath())
                {
                    path.AddPolygon(points);
                    var level = beam.Fixture.Intensity;
                    var color = beam.Fixture.Color;
                    using (var brush = new PathGradientBrush(path))
                    {
                        brush.CenterPoint = center;
                        brush.CenterColor = Color.FromArgb(clampByte(235 * level), color);
                        brush.SurroundColors = new[] { Color.FromArgb(clampByte(70 * level), color) };
                        g.FillPath(brush, path);
                    }
                }
            }
            g.Clip = clip;
        }

        /// <summary>Faisceau dans la fumée : le cône, plus dense près du projecteur.</summary>
        private void paintBeam(Graphics g, Beam beam)
        {
            if (Haze <= 0.01) return;
            if (!project(beam.Origin, out var origin)) return;
            if (!projectAll(beam.Ends, out var ends)) return;
            if (!project(beam.Origin + beam.Direction * beam.Length, out var tip)) return;
            var hull = convexHull(ends.Concat(new[] { origin }).ToList());
            if (hull.Length < 3) return;

            var level = beam.Fixture.Intensity * Haze;
            var color = beam.Fixture.Color;
            var start = origin;
            var end = tip;
            if (Math.Abs(end.X - start.X) + Math.Abs(end.Y - start.Y) < 1) end = new PointF(start.X + 1, start.Y + 1);
            using (var brush = new LinearGradientBrush(start, end, Color.FromArgb(clampByte(150 * level), color), Color.FromArgb(clampByte(25 * level), color)))
            {
                brush.WrapMode = WrapMode.TileFlipXY;
                g.FillPolygon(brush, hull);
            }
        }

        /// <summary>Corps du projecteur et sa lentille (allumée de sa couleur), avec son nom.</summary>
        private void paintFixture(Graphics g, Beam beam)
        {
            var f = beam.Fixture;
            if (!project(beam.Origin, out var lens)) return;
            var scale = (float)Math.Max(3, Math.Min(14, _focal * 0.22 / Math.Max(1, (beam.Origin - _eye).Length)));
            _lenses[beam.Index] = lens;
            _lensRadius[beam.Index] = scale;
            var bottom = lens.Y;

            // En hauteur : un trait jusqu'au sol et une ombre, pour voir où il est sur scène
            if (f.Height > 0.6 && project(new V3(f.X, f.Depth, 0), out var ground))
            {
                using (var drop = new Pen(Color.FromArgb(90, 150, 150, 160)) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLine(drop, ground, lens);
                }
                using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                {
                    g.FillEllipse(shadow, ground.X - scale, ground.Y - scale * 0.35f, scale * 2, scale * 0.7f);
                }
            }

            using (var body = new SolidBrush(Color.FromArgb(55, 55, 62)))
            using (var outline = new Pen(Color.FromArgb(110, 110, 120)))
            {
                if (f.IsLyre)
                {
                    // Socle sous la tête (posée) ou au-dessus (suspendue), relié par la lyre
                    var socleHeight = f.Hanging ? f.Height + 0.3 : Math.Max(0, f.Height - 0.3);
                    if (project(new V3(f.X, f.Depth, socleHeight), out var foot))
                    {
                        var socle = new RectangleF(foot.X - scale * 1.3f, foot.Y - scale * 0.4f, scale * 2.6f, scale * 0.8f);
                        g.FillRectangle(body, socle);
                        g.DrawRectangle(outline, socle.X, socle.Y, socle.Width, socle.Height);
                        g.DrawLine(outline, foot, lens);
                        bottom = Math.Max(bottom, socle.Bottom - scale);
                    }
                }
                g.FillEllipse(body, lens.X - scale, lens.Y - scale, scale * 2, scale * 2);
                g.DrawEllipse(outline, lens.X - scale, lens.Y - scale, scale * 2, scale * 2);
            }
            if (beam.Lit)
            {
                var r = scale * 0.7f;
                using (var glow = new SolidBrush(Color.FromArgb(clampByte(80 + 175 * f.Intensity), f.Color)))
                {
                    g.FillEllipse(glow, lens.X - r, lens.Y - r, r * 2, r * 2);
                }
            }
            if (beam.Index == _selectedIndex)
            {
                var r = scale + 5;
                using (var ring = new Pen(ThemeManager.Accent, 2.5f)) g.DrawEllipse(ring, lens.X - r, lens.Y - r, r * 2, r * 2);
            }
            if (ShowNames && !string.IsNullOrEmpty(f.Name))
            {
                using (var font = new Font("Segoe UI", 7.5f, beam.Index == _selectedIndex ? FontStyle.Bold : FontStyle.Regular))
                using (var brush = new SolidBrush(beam.Index == _selectedIndex ? Color.White : Color.FromArgb(200, 200, 210)))
                {
                    var size = g.MeasureString(f.Name, font);
                    g.DrawString(f.Name, font, brush, lens.X - size.Width / 2, bottom + scale + 1);
                }
            }
        }

        /// <summary>Enveloppe convexe (chaîne monotone).</summary>
        private static PointF[] convexHull(List<PointF> points)
        {
            var p = points.Distinct().OrderBy(x => x.X).ThenBy(x => x.Y).ToList();
            if (p.Count < 3) return p.ToArray();
            double cross(PointF o, PointF a, PointF b) => (a.X - o.X) * (double)(b.Y - o.Y) - (a.Y - o.Y) * (double)(b.X - o.X);
            var hull = new PointF[p.Count * 2];
            var k = 0;
            for (int i = 0; i < p.Count; i++)
            {
                while (k >= 2 && cross(hull[k - 2], hull[k - 1], p[i]) <= 0) k--;
                hull[k++] = p[i];
            }
            for (int i = p.Count - 2, t = k + 1; i >= 0; i--)
            {
                while (k >= t && cross(hull[k - 2], hull[k - 1], p[i]) <= 0) k--;
                hull[k++] = p[i];
            }
            return hull.Take(k - 1).ToArray();
        }

        private static int clampByte(double value) => (int)Math.Max(0, Math.Min(255, Math.Round(value)));

        private static double clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
    }
}
