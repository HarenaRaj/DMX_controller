using HLight.Enums;
using HLight.Models;
using HLight.Models.Show;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// Mouvements générés des lyres : cercle, 8, spirale, ballyhoo, vague, balayages, pendule, triangle, carré,
    /// étoile, autour d'un centre,
    /// avec une amplitude en Pan et en Tilt. Un tour est découpé en pas (16 par défaut) que l'animation
    /// joue comme ses scènes ; chaque pas glisse en continu vers le suivant (fondu égal au pas), si bien
    /// que la tête trace la forme sans s'arrêter. Avec plusieurs lyres, chacune a son rang (de gauche à
    /// droite sur l'écran) : ensemble, en miroir, décalées sur le tour ou alternées.
    /// </summary>
    public static class MovementGenerator
    {
        public const int MinPoints = 4;
        public const int MaxPoints = 64;
        public static readonly int[] PointChoices = { 8, 12, 16, 24, 32 };
        public static readonly string[] Shapes =
        {
            MovementData.Circle, MovementData.Eight, MovementData.Spiral, MovementData.Ballyhoo, MovementData.Wave, MovementData.Pendulum,
            MovementData.SweepPan, MovementData.SweepTilt, MovementData.Triangle, MovementData.Square, MovementData.Star,
            MovementData.Fan, MovementData.Cross
        };

        /// <summary>Formes à plusieurs lyres : chacune a sa place de gauche à droite (la répartition ne s'applique pas).</summary>
        public static bool IsGroupShape(string shape) => shape == MovementData.Fan || shape == MovementData.Cross;
        public static readonly string[] Spreads = { MovementData.Together, MovementData.Mirror, MovementData.Staggered, MovementData.Alternate };

        /// <summary>Le fondu de chaque pas dépasse un peu le pas : la tête ne marque pas d'arrêt (minuterie pas tout à fait régulière).</summary>
        public const int ContinuousFadeExtraMs = 40;

        public static string ShapeName(string shape)
        {
            switch (shape)
            {
                case MovementData.Eight: return "Huit";
                case MovementData.SweepPan: return "Balayage horizontal";
                case MovementData.SweepTilt: return "Balayage vertical";
                case MovementData.Pendulum: return "Pendule";
                case MovementData.Wave: return "Vague";
                case MovementData.Spiral: return "Spirale";
                case MovementData.Ballyhoo: return "Ballyhoo";
                case MovementData.Triangle: return "Triangle";
                case MovementData.Square: return "Carré";
                case MovementData.Star: return "Étoile";
                case MovementData.Fan: return "Éventail";
                case MovementData.Cross: return "Croisement";
                default: return "Cercle";
            }
        }

        /// <summary>Nom court du bouton d'animation : un symbole de la forme.</summary>
        public static string ShapeSymbol(string shape)
        {
            switch (shape)
            {
                case MovementData.Eight: return "∞";
                case MovementData.SweepPan: return "↔";
                case MovementData.SweepTilt: return "↕";
                case MovementData.Pendulum: return "∪";
                case MovementData.Wave: return "≈";
                case MovementData.Spiral: return "◎";
                case MovementData.Ballyhoo: return "✶";
                case MovementData.Triangle: return "△";
                case MovementData.Square: return "□";
                case MovementData.Star: return "☆";
                case MovementData.Fan: return "∨";
                case MovementData.Cross: return "×";
                default: return "○";
            }
        }

        public static string SpreadName(string spread)
        {
            switch (spread)
            {
                case MovementData.Mirror: return "En miroir";
                case MovementData.Staggered: return "Décalées sur le tour";
                case MovementData.Alternate: return "Alternées";
                default: return "Ensemble";
            }
        }

        public static string SpreadDescription(string spread)
        {
            switch (spread)
            {
                case MovementData.Mirror: return "les lyres de droite tournent en sens inverse de celles de gauche (symétrie)";
                case MovementData.Staggered: return "chaque lyre part un peu plus loin sur le tour : une vague";
                case MovementData.Alternate: return "une lyre sur deux à l'opposé du tour";
                default: return "toutes les lyres font le même mouvement en même temps";
            }
        }

        /// <summary>Plus grand écart autour de la direction visée (au-delà, la forme se déforme trop).</summary>
        public const double MaxAmplitude = 80;

        /// <summary>Points calculés entre deux pas : la tête suit le tracé sans changer de côté en route.</summary>
        private const int SubSteps = 8;

        /// <summary>Description d'une forme (info-bulle de son bouton).</summary>
        public static string ShapeDescription(string shape)
        {
            switch (shape)
            {
                case MovementData.Eight: return "Huit couché : deux boucles côte à côte";
                case MovementData.SweepPan: return "Balayage horizontal : de gauche à droite et retour";
                case MovementData.SweepTilt: return "Balayage vertical : de bas en haut et retour";
                case MovementData.Pendulum: return "Pendule : un arc qui remonte aux extrémités, la tête ralentit aux bouts comme un balancier (Amplitude ↕ : profondeur de l'arc)";
                case MovementData.Wave: return "Vague : balayage de gauche à droite avec un Tilt qui ondule ; « Décalées sur le tour » : une houle";
                case MovementData.Spiral: return "Spirale : un cercle qui grandit puis rétrécit ; autour de la verticale, une tornade";
                case MovementData.Ballyhoo: return "Ballyhoo : grands mouvements amples qui ne se répètent pas (toujours les mêmes, pour pouvoir le rejouer) ; « Décalées sur le tour » : chaque lyre ailleurs";
                case MovementData.Triangle: return "Triangle : la tête marque un arrêt d'un pas à chaque coin (pas par tour : multiple de 3)";
                case MovementData.Square: return "Carré : la tête marque un arrêt d'un pas à chaque coin (pas par tour : multiple de 4)";
                case MovementData.Star: return "Étoile à 5 branches : la tête marque un arrêt d'un pas à chaque pointe (pas par tour : multiple de 5)";
                case MovementData.Fan: return "Éventail : les lyres partent ensemble puis s'ouvrent en éventail, de gauche à droite, et se referment (Amplitude ↔ : ouverture des lyres du bord ; au moins 2 lyres)";
                case MovementData.Cross: return "Croisement : les faisceaux s'écartent, se croisent au centre puis s'écartent de nouveau (Amplitude ↔ : écart des lyres du bord ; au moins 2 lyres)";
                default: return "Cercle";
            }
        }

        /// <summary>Nombre de coins d'un polygone (0 : pas un polygone).</summary>
        public static int Corners(string shape)
        {
            switch (shape)
            {
                case MovementData.Triangle: return 3;
                case MovementData.Square: return 4;
                case MovementData.Star: return 5;
                default: return 0;
            }
        }

        /// <summary>Tours de la spirale pour aller du centre au bord (elle revient par le même chemin).</summary>
        private const double SpiralTurns = 1.25;

        /// <summary>Réglages lus d'un fichier ou d'une fenêtre : ramenés dans leurs limites.</summary>
        public static MovementData Normalize(MovementData movement)
        {
            var m = movement?.Clone() ?? new MovementData();
            if (!Shapes.Contains(m.Shape)) m.Shape = MovementData.Circle;
            if (!Spreads.Contains(m.Spread)) m.Spread = MovementData.Together;
            m.Azimuth = wrap180(m.Azimuth);
            m.Elevation = clamp(m.Elevation, -90, 90);
            m.Width = clamp(m.Width, 0, MaxAmplitude);
            m.Height = clamp(m.Height, 0, MaxAmplitude);
            m.Points = Math.Max(MinPoints, Math.Min(MaxPoints, m.Points <= 0 ? 16 : m.Points));
            // Polygone : autant de pas sur chaque côté (un coin tombe toujours sur un pas), au moins 2
            var corners = Corners(m.Shape);
            if (corners > 0)
            {
                var sides = (int)Math.Ceiling(m.Points / (double)corners);
                if (sides * corners > MaxPoints) sides = MaxPoints / corners;
                m.Points = Math.Max(2, sides) * corners;
            }
            m.TargetX = clamp(m.TargetX, -50, 50);
            m.TargetDepth = clamp(m.TargetDepth, -50, 50);
            m.TargetHeight = clamp(m.TargetHeight, -10, 30);
            if (m.Zoom != null) m.Zoom = Math.Max(0, Math.Min(255, m.Zoom.Value));
            m.ZoomTo = m.Zoom == null || m.ZoomTo == null || m.ZoomTo.Value == m.Zoom.Value ? (int?)null : Math.Max(0, Math.Min(255, m.ZoomTo.Value));
            return m;
        }

        /// <summary>Lyre de droite en miroir : direction visée et forme symétriques (axe devant / derrière).</summary>
        private static bool isMirrored(MovementData m, int rank, int count)
        {
            return count > 1 && m.Spread == MovementData.Mirror && rank >= (count + 1) / 2 && !IsGroupShape(m.Shape);
        }

        /// <summary>Place de la lyre de gauche (-1) à droite (+1), 0 au milieu (ou seule).</summary>
        private static double placeOf(int rank, int count) => count > 1 ? (rank - (count - 1) / 2.0) / ((count - 1) / 2.0) : 0;

        /// <summary>Écart supposé entre deux lyres qui n'ont pas de position sur scène (« Point commun »).</summary>
        public const double DefaultLyreSpacing = 3;

        /// <summary>
        /// Position de la lyre sur scène en mètres (à droite, vers le fond, hauteur) : celle de sa calibration,
        /// sinon supposée (au sol au bord de scène, <see cref="DefaultLyreSpacing"/> m d'écart, de gauche à droite).
        /// </summary>
        public static void StagePosition(LyreCalibrationData lyre, int rank, int count, out double x, out double depth, out double height)
        {
            if (lyre != null && lyre.Placed)
            {
                x = lyre.StageX;
                depth = lyre.StageDepth;
                height = lyre.StageHeight;
                return;
            }
            x = (rank - (count - 1) / 2.0) * DefaultLyreSpacing;
            depth = 0.5;
            height = 0.3;
        }

        /// <summary>
        /// Direction visée par la lyre de rang <paramref name="rank"/> (centre de sa forme), en degrés. Point commun :
        /// la direction du point de la scène vu depuis la lyre (<paramref name="lyre"/> : sa position).
        /// </summary>
        public static void AimOf(MovementData m, int rank, int count, out double azimuth, out double elevation, LyreCalibrationData lyre = null)
        {
            if (m.Focus)
            {
                StagePosition(lyre, rank, count, out var x, out var depth, out var height);
                // Repère des lyres : x devant (vers le public), y à gauche, z en haut
                var d = new Vec3(depth - m.TargetDepth, x - m.TargetX, m.TargetHeight - height);
                if (Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z) < 1e-6)
                {
                    azimuth = 0;
                    elevation = 90;
                    return;
                }
                LyreKinematics.Angles(d, out azimuth, out elevation);
                return;
            }
            azimuth = isMirrored(m, rank, count) ? wrap180(-m.Azimuth) : m.Azimuth;
            elevation = m.Elevation;
        }

        /// <summary>
        /// Inverse de <see cref="AimOf"/> : règle la direction visée du mouvement pour que la lyre de rang
        /// <paramref name="rank"/> vise <paramref name="azimuth"/> / <paramref name="elevation"/> (lyre en miroir : symétrique).
        /// </summary>
        public static void SetAimFor(MovementData m, int rank, int count, double azimuth, double elevation)
        {
            m.Azimuth = Math.Round(isMirrored(m, rank, count) ? wrap180(-azimuth) : wrap180(azimuth), 1);
            m.Elevation = Math.Round(clamp(elevation, -90, 90), 1);
        }

        /// <summary>
        /// Direction du faisceau de la lyre de rang <paramref name="rank"/> sur <paramref name="count"/>, à l'avancement
        /// <paramref name="progress"/> du tour (0 à 1). La forme est tracée autour de la direction visée, comme vue
        /// depuis la lyre : un cercle reste un cercle où qu'il vise.
        /// </summary>
        public static Vec3 DirectionAt(MovementData m, double progress, int rank, int count, LyreCalibrationData lyre = null)
        {
            var phase = progress * (m.Reverse ? -1 : 1);
            if (count > 1 && !IsGroupShape(m.Shape))
            {
                var offset = 0.0;
                if (m.Spread == MovementData.Staggered) offset = rank / (double)count;
                else if (m.Spread == MovementData.Alternate) offset = (rank % 2) * 0.5;
                // Polygone : décalage d'un nombre entier de côtés, les coins restent sur des pas
                var corners = Corners(m.Shape);
                if (corners > 0) offset = Math.Round(offset * corners) / corners;
                phase += offset;
            }
            var angle = 2 * Math.PI * phase;
            double x, y;
            switch (m.Shape)
            {
                case MovementData.Fan:
                    // Ensemble au départ, ouvertes en éventail à mi-tour (les lyres du bord le plus), refermées à la fin
                    x = placeOf(rank, count) * (1 - Math.Cos(angle)) / 2;
                    y = 0;
                    break;
                case MovementData.Cross:
                    // Écartées au départ, parallèles, croisées à mi-tour (la lyre de gauche vise à droite), puis de nouveau écartées
                    x = placeOf(rank, count) * Math.Cos(angle);
                    y = 0;
                    break;
                case MovementData.Pendulum:
                    // Arc : en bas au milieu, remonte aux extrémités où la tête ralentit
                    x = Math.Sin(angle);
                    y = 2 * x * x - 1;
                    break;
                case MovementData.Wave:
                    // Balayage dont le Tilt ondule (1,5 vague d'un bord à l'autre, régulière dans le temps) ;
                    // le retour repasse sur la même vague
                    x = Math.Sin(angle);
                    y = Math.Sin(3 * angle);
                    break;
                case MovementData.Spiral:
                {
                    // Du centre au bord en tournant, puis retour par le même chemin
                    var radius = 1 - Math.Abs(2 * frac(phase) - 1);
                    var turn = 2 * Math.PI * SpiralTurns * radius * (m.Reverse ? -1 : 1);
                    x = radius * Math.Cos(turn);
                    y = radius * Math.Sin(turn);
                    break;
                }
                case MovementData.Ballyhoo:
                    Ballyhoo.At(frac(phase), out x, out y);
                    break;
                case MovementData.Triangle:
                case MovementData.Square:
                case MovementData.Star:
                    polygonAt(m, phase, out x, out y);
                    break;
                case MovementData.Eight:
                    // ∞ couché : deux boucles côte à côte
                    x = Math.Sin(angle);
                    y = Math.Sin(2 * angle);
                    break;
                case MovementData.SweepPan:
                    x = Math.Sin(angle);
                    y = 0;
                    break;
                case MovementData.SweepTilt:
                    x = 0;
                    y = Math.Sin(angle);
                    break;
                default:
                    x = Math.Cos(angle);
                    y = Math.Sin(angle);
                    break;
            }
            // Au-delà, la projection se retournerait (tangente d'un angle de plus de 90°)
            x = clamp(x, -1, 1);
            y = clamp(y, -1, 1);
            if (isMirrored(m, rank, count)) x = -x;
            AimOf(m, rank, count, out var azimuth, out var elevation, lyre);

            // Repère autour de la direction visée : droite (horizontale) et haut (perpendiculaire)
            var aim = LyreKinematics.Direction(azimuth, elevation);
            var right = LyreKinematics.Direction(azimuth + 90, 0);
            var up = LyreKinematics.Direction(azimuth, elevation + 90);
            var rad = Math.PI / 180;
            return (aim + right * Math.Tan(x * m.Width * rad) + up * Math.Tan(y * m.Height * rad)).Normalized();
        }

        /// <summary>
        /// Le tracé fait le tour de la verticale (le centre du demi-ballon) : la tête doit alors faire un tour complet
        /// de Pan à chaque tour, et sa course s'arrête (540°). Plutôt que de revenir d'un tour à l'envers à la fin
        /// de chaque tour, ces mouvements se jouent en aller-retour : un tour dans un sens, puis dans l'autre.
        /// </summary>
        public static bool GoesAroundVertical(MovementData movement, int rank = 0, int count = 1, LyreCalibrationData lyre = null)
        {
            var m = Normalize(movement);
            const int samples = 72;
            double total = 0, previous = 0;
            for (int i = 0; i <= samples; i++)
            {
                LyreKinematics.Angles(DirectionAt(m, i / (double)samples, rank, count, lyre), out var azimuth, out _);
                if (i > 0) total += wrap180(azimuth - previous);
                previous = azimuth;
            }
            return Math.Abs(total) > 180;
        }

        /// <summary>Avancement sur le tour (0 à 1) après <paramref name="elapsedMs"/> : en aller-retour, il revient en arrière un tour sur deux.</summary>
        public static double ProgressAt(MovementData movement, bool roundTrip, double elapsedMs, int cycleMs)
        {
            cycleMs = Math.Max(1, cycleMs);
            if (!roundTrip) return (elapsedMs % cycleMs) / cycleMs;
            var t = (elapsedMs % (2.0 * cycleMs)) / cycleMs;
            return t <= 1 ? t : 2 - t;
        }

        private static double frac(double value) => value - Math.Floor(value);

        /// <summary>
        /// Polygone parcouru coin après coin, en ligne droite : la tête reste un pas sur chaque coin
        /// (arrêt marqué, calé sur le tempo), puis glisse vers le suivant. Étoile : pentagone parcouru un coin sur deux.
        /// </summary>
        private static void polygonAt(MovementData m, double phase, out double x, out double y)
        {
            var corners = Corners(m.Shape);
            var u = frac(phase) * corners;
            var side = (int)Math.Floor(u);
            var t = u - side;
            var stepsPerSide = Math.Max(2, m.Points / corners);
            var hold = 1.0 / stepsPerSide;
            t = t <= hold + 1e-9 ? 0 : (t - hold) / (1 - hold);
            corner(m.Shape, side, out var x0, out var y0);
            corner(m.Shape, side + 1, out var x1, out var y1);
            x = x0 + (x1 - x0) * t;
            y = y0 + (y1 - y0) * t;
        }

        /// <summary>Coin <paramref name="index"/> d'un polygone (premier en haut, puis dans le sens des aiguilles d'une montre).</summary>
        private static void corner(string shape, int index, out double x, out double y)
        {
            switch (shape)
            {
                case MovementData.Square:
                {
                    var k = ((index % 4) + 4) % 4;
                    x = k == 0 || k == 3 ? -1 : 1;
                    y = k < 2 ? 1 : -1;
                    return;
                }
                case MovementData.Star:
                {
                    var k = ((2 * index) % 5 + 5) % 5;
                    var a = (90 - 72 * k) * Math.PI / 180;
                    x = Math.Cos(a);
                    y = Math.Sin(a);
                    return;
                }
                default:
                {
                    var k = ((index % 3) + 3) % 3;
                    var a = (90 - 120 * k) * Math.PI / 180;
                    x = Math.Cos(a);
                    y = Math.Sin(a);
                    return;
                }
            }
        }

        /// <summary>
        /// Tracé du ballyhoo : des points tirés au hasard, une fois pour toutes (le même à chaque lecture), chacun à l'opposé
        /// ou presque du précédent pour des mouvements amples, reliés par une courbe sans à-coup qui se referme.
        /// </summary>
        private static class Ballyhoo
        {
            private const int Count = 7;
            private static readonly double[] Xs = new double[Count];
            private static readonly double[] Ys = new double[Count];

            static Ballyhoo()
            {
                // Générateur fixe (et non System.Random) : le tracé ne change jamais
                uint seed = 20261216;
                double next()
                {
                    seed = seed * 1664525 + 1013904223;
                    return (seed >> 8) / (double)(1 << 24);
                }
                var angle = next() * 2 * Math.PI;
                for (int i = 0; i < Count; i++)
                {
                    angle += Math.PI + (next() - 0.5) * Math.PI * 0.9;
                    var radius = 0.55 + 0.45 * next();
                    Xs[i] = radius * Math.Cos(angle);
                    Ys[i] = radius * Math.Sin(angle);
                }
            }

            /// <summary>Point du tracé à l'avancement <paramref name="t"/> (0 à 1) : courbe de Catmull-Rom fermée.</summary>
            public static void At(double t, out double x, out double y)
            {
                var u = t * Count;
                var i = (int)Math.Floor(u);
                var s = u - i;
                int at(int k) => ((k % Count) + Count) % Count;
                x = catmullRom(Xs[at(i - 1)], Xs[at(i)], Xs[at(i + 1)], Xs[at(i + 2)], s);
                y = catmullRom(Ys[at(i - 1)], Ys[at(i)], Ys[at(i + 1)], Ys[at(i + 2)], s);
            }

            private static double catmullRom(double p0, double p1, double p2, double p3, double s)
            {
                return 0.5 * (2 * p1 + (-p0 + p2) * s + (2 * p0 - 5 * p1 + 4 * p2 - p3) * s * s + (-p0 + 3 * p1 - 3 * p2 + p3) * s * s * s);
            }
        }

        /// <summary>Lyres d'une liste et leur rang parmi toutes les lyres du groupe (de gauche à droite).</summary>
        public sealed class LyreRank
        {
            public Guid LedKey;
            public int LedId;
            public string Name;
            public int Rank;
            public LyreCalibrationData Calibration;
        }

        /// <summary>
        /// Lyres de la partie <paramref name="part"/> (liste Lyres d'un groupe) avec leur rang parmi toutes celles
        /// du groupe : une seule lyre par adresse (LED liées), rangées de gauche à droite puis de haut en bas.
        /// </summary>
        public static List<LyreRank> Lyres(ShowDocument document, GroupData part, out int count)
        {
            var owner = part.Parent != null ? document.Groups.FirstOrDefault(x => x.Key == part.Parent.Value) ?? part : part;
            var leds = document.Leds.ToDictionary(x => x.Key);
            Func<Guid, LedData> find = key => leds.TryGetValue(key, out var led) ? led : null;
            var lyres = owner.LedKeys.Select(find).Where(x => x != null && isLyre(x)).ToList();
            var positions = lyres
                .GroupBy(x => $"{x.FixtureId}:{x.UniverseId}:{x.Address}")
                .OrderBy(g => g.Min(x => x.PositionX)).ThenBy(g => g.Min(x => x.PositionY)).ThenBy(g => g.Key)
                .Select((g, index) => new { Keys = g.Select(x => x.Key).ToList(), Index = index })
                .ToList();
            count = positions.Count;
            var rankOf = positions.SelectMany(p => p.Keys.Select(k => new { Key = k, p.Index })).ToDictionary(x => x.Key, x => x.Index);
            return part.LedKeys.Select(find)
                .Where(x => x != null && rankOf.ContainsKey(x.Key))
                .Select(x => new LyreRank { LedKey = x.Key, LedId = x.Id, Name = x.Name, Rank = rankOf[x.Key], Calibration = LyreKinematics.Of(x) })
                .ToList();
        }

        /// <summary>
        /// Pas d'un tour pour les lyres de la partie : Pan, Tilt (et leurs canaux fins), moteurs à pleine vitesse.
        /// Ces scènes ne sont dans aucune page : elles sont refaites à chaque chargement.
        /// </summary>
        public static List<Scene> BuildScenes(ShowDocument document, GroupData part, MovementData movement)
        {
            var m = Normalize(movement);
            var lyres = Lyres(document, part, out var count);
            // Autour de la verticale : aller-retour (le tour complet en arrivée compris), sinon un tour qui boucle
            var roundTrip = lyres.Any(lyre => GoesAroundVertical(m, lyre.Rank, count, lyre.Calibration));
            // Chaque lyre suit le tracé finement (sans changer de côté en route), puis on garde les pas
            var samples = m.Points * SubSteps;
            var poses = lyres.Select(lyre =>
            {
                var directions = Enumerable.Range(0, roundTrip ? samples + 1 : samples)
                    .Select(s => DirectionAt(m, s / (double)samples, lyre.Rank, count, lyre.Calibration)).ToList();
                return LyreKinematics.Track(lyre.Calibration, directions);
            }).ToList();
            // Aller : pas 0 à N (un tour complet) ; retour : N-1 à 1, puis on reboucle sur 0
            var order = roundTrip
                ? Enumerable.Range(0, m.Points + 1).Concat(Enumerable.Range(1, m.Points - 1).Reverse()).ToList()
                : Enumerable.Range(0, m.Points).ToList();
            var scenes = new List<Scene>();
            for (int s = 0; s < order.Count; s++)
            {
                var i = order[s];
                var scene = new Scene
                {
                    Key = stepKey(m.Link, part.Key, s),
                    Name = (s + 1).ToString(),
                    Order = s + 1,
                    Leds = new List<Led>()
                };
                for (int l = 0; l < lyres.Count; l++)
                {
                    var lyre = lyres[l];
                    var pose = poses[l][i * SubSteps];
                    var pan = LyreKinematics.PanDmx16(lyre.Calibration, pose.Pan);
                    var tilt = LyreKinematics.TiltDmx16(lyre.Calibration, pose.Tilt);
                    var channels = new List<LedChannel>
                    {
                        channel(ChannelType.Pan, pan >> 8, lyre.LedId),
                        channel(ChannelType.PanFine, pan & 0xFF, lyre.LedId),
                        channel(ChannelType.Tilt, tilt >> 8, lyre.LedId),
                        channel(ChannelType.TiltFine, tilt & 0xFF, lyre.LedId),
                        // 0 = moteurs les plus rapides : la tête suit les pas sans retard
                        channel(ChannelType.PanTiltSpeed, 0, lyre.LedId)
                    };
                    if (m.Zoom != null) channels.Add(channel(ChannelType.Zoom, ZoomAt(m, i / (double)m.Points), lyre.LedId));
                    scene.Leds.Add(new Led
                    {
                        Id = lyre.LedId,
                        Key = lyre.LedKey,
                        Name = lyre.Name,
                        Channels = channels
                    });
                }
                scenes.Add(scene);
            }
            return scenes;
        }

        /// <summary>
        /// Zoom à l'instant <paramref name="t"/> du tour (0 à 1) : fixe, ou qui va de Zoom (début) à ZoomTo (mi-tour) et revient.
        /// </summary>
        public static int ZoomAt(MovementData m, double t)
        {
            if (m.Zoom == null) return 0;
            if (m.ZoomTo == null) return m.Zoom.Value;
            var phase = 1 - Math.Abs(1 - 2 * (t - Math.Floor(t)));
            return (int)Math.Round(m.Zoom.Value + (m.ZoomTo.Value - m.Zoom.Value) * phase);
        }

        /// <summary>Ouverture du faisceau pour un zoom : « serré », « large », « ouvert à 40 % ».</summary>
        public static string ZoomText(int zoom)
        {
            var open = (int)Math.Round((255 - zoom) * 100 / 255.0);
            return open <= 0 ? "serré" : open >= 100 ? "large" : $"ouvert à {open} %";
        }

        /// <summary>« Cercle 20° × 20° · vise devant, 30° vers le haut · 16 pas par tour · en miroir ».</summary>
        public static string Describe(MovementData movement, bool withSpread)
        {
            var m = Normalize(movement);
            var size = m.Shape == MovementData.SweepPan ? $"{m.Width * 2:0}° de large"
                : m.Shape == MovementData.SweepTilt ? $"{m.Height * 2:0}° de haut"
                : IsGroupShape(m.Shape) ? $"{m.Width:0}° d'écart"
                : $"{m.Width * 2:0}° × {m.Height * 2:0}°";
            var aim = m.Focus ? $"le point {TargetText(m)}" : AimText(m.Azimuth, m.Elevation);
            var text = $"{ShapeName(m.Shape)} {size} · vise {aim} · {m.Points} pas par tour";
            if (m.Reverse) text += " · sens inverse";
            if (!m.Focus && GoesAroundVertical(m)) text += " · aller-retour (tour de la verticale)";
            if (withSpread && m.Spread != MovementData.Together && !IsGroupShape(m.Shape)) text += " · " + SpreadName(m.Spread).ToLowerInvariant();
            if (m.Zoom != null)
            {
                text += m.ZoomTo == null ? $" · zoom {ZoomText(m.Zoom.Value)}"
                    : $" · zoom qui respire ({ZoomText(m.Zoom.Value)} → {ZoomText(m.ZoomTo.Value)})";
            }
            return text;
        }

        /// <summary>« 3 m à gauche du milieu, à 0,5 m du bord de scène », « au milieu, 2 m devant la scène »...</summary>
        public static string PlaceText(double x, double depth)
        {
            x = Math.Round(x, 2);
            depth = Math.Round(depth, 2);
            var side = x == 0 ? "au milieu" : x > 0 ? $"{x:0.##} m à droite du milieu" : $"{-x:0.##} m à gauche du milieu";
            var edge = depth == 0 ? "sur le bord de scène" : depth > 0 ? $"à {depth:0.##} m du bord de scène" : $"{-depth:0.##} m devant la scène";
            return $"{side}, {edge}";
        }

        /// <summary>« au centre, à 2 m du bord, à 1,5 m du sol », « 1,5 m à droite, à 3 m du bord… ».</summary>
        public static string TargetText(MovementData m)
        {
            var x = Math.Round(m.TargetX, 1);
            var side = x == 0 ? "au centre" : x > 0 ? $"{x:0.#} m à droite" : $"{-x:0.#} m à gauche";
            var depth = Math.Round(m.TargetDepth, 1);
            var edge = depth >= 0 ? $"à {depth:0.#} m du bord" : $"{-depth:0.#} m devant la scène";
            return $"{side}, {edge}, à {Math.Round(m.TargetHeight, 1):0.#} m du sol";
        }

        /// <summary>« devant, 30° vers le haut », « 45° à droite, à l'horizontale »...</summary>
        public static string AimText(double azimuth, double elevation)
        {
            var a = Math.Round(wrap180(azimuth));
            var side = a == 0 ? "devant" : Math.Abs(a) == 180 ? "derrière"
                : a > 0 ? $"{a:0}° à droite" : $"{-a:0}° à gauche";
            var e = Math.Round(elevation);
            var height = e == 0 ? "à l'horizontale" : e >= 90 ? "vers le haut (vertical)"
                : e > 0 ? $"{e:0}° vers le haut" : $"{-e:0}° vers le bas";
            return $"{side}, {height}";
        }

        public static double wrap180(double degrees)
        {
            if (double.IsNaN(degrees)) return 0;
            degrees %= 360;
            if (degrees > 180) degrees -= 360;
            if (degrees < -180) degrees += 360;
            return degrees;
        }

        private static bool isLyre(LedData led)
        {
            // Types écrits en texte dans le fichier
            return led.Channels != null && led.Channels.Any(c => c.Type == nameof(ChannelType.Pan) || c.Type == nameof(ChannelType.Tilt));
        }

        private static LedChannel channel(ChannelType type, int value, int ledId)
        {
            return new LedChannel { Type = type, Value = value, LedId = ledId };
        }

        private static int to16(double fraction) => (int)Math.Round(clamp(fraction, 0, 1) * 65535);

        private static double clamp(double value, double min, double max)
        {
            if (double.IsNaN(value)) return min;
            return Math.Max(min, Math.Min(max, value));
        }

        /// <summary>Clé stable d'un pas (même mouvement, même partie, même pas : même clé), pour l'éditeur.</summary>
        private static Guid stepKey(Guid link, Guid part, int index)
        {
            var bytes = part.ToByteArray();
            var linkBytes = link.ToByteArray();
            for (int i = 0; i < 16; i++) bytes[i] ^= linkBytes[i];
            bytes[0] ^= (byte)index;
            bytes[1] ^= (byte)(index >> 8);
            bytes[15] ^= 0x5A;
            return new Guid(bytes);
        }
    }
}
