using HLight.Models.Show;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Services
{
    /// <summary>Direction dans la salle : x = devant (vers le public), y = gauche, z = haut.</summary>
    public struct Vec3
    {
        public double X, Y, Z;

        public Vec3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator *(Vec3 a, double k) => new Vec3(a.X * k, a.Y * k, a.Z * k);

        public Vec3 Normalized()
        {
            var length = Math.Sqrt(X * X + Y * Y + Z * Z);
            return length < 1e-12 ? new Vec3(1, 0, 0) : new Vec3(X / length, Y / length, Z / length);
        }
    }

    /// <summary>
    /// Pan / Tilt d'une lyre ↔ direction réelle du faisceau, selon sa calibration
    /// (<see cref="LyreCalibrationData"/>). Angles de la lyre : Pan depuis « devant » (+ = à droite),
    /// Tilt depuis l'axe de la base (+ = vers l'avant de la tête). Une même direction s'obtient de plusieurs
    /// façons (Pan + 360°, ou Pan + 180° avec le Tilt de l'autre côté) : le suivi d'un tracé garde la
    /// façon la plus proche du point d'avant, pour que la tête ne fasse pas de demi-tour en plein mouvement.
    /// </summary>
    public static class LyreKinematics
    {
        private const double Rad = Math.PI / 180;

        public static LyreCalibrationData Of(LedData led) => Normalize(led?.Calibration);

        public static LyreCalibrationData Normalize(LyreCalibrationData calibration)
        {
            var c = calibration?.Clone() ?? new LyreCalibrationData();
            c.PanRange = clamp(c.PanRange <= 0 ? 540 : c.PanRange, 90, 720);
            c.TiltRange = clamp(c.TiltRange <= 0 ? 180 : c.TiltRange, 45, 360);
            c.PanFront = clamp(c.PanFront, 0, 255);
            c.TiltVertical = clamp(c.TiltVertical, 0, 255);
            return c;
        }

        /// <summary>Direction d'un azimut (0 = devant, + = à droite) et d'une hauteur (+ = vers le haut), en degrés.</summary>
        public static Vec3 Direction(double azimuth, double elevation)
        {
            var a = azimuth * Rad;
            var e = elevation * Rad;
            return new Vec3(Math.Cos(e) * Math.Cos(a), -Math.Cos(e) * Math.Sin(a), Math.Sin(e));
        }

        /// <summary>Azimut et hauteur (degrés) d'une direction.</summary>
        public static void Angles(Vec3 d, out double azimuth, out double elevation)
        {
            d = d.Normalized();
            elevation = Math.Asin(clamp(d.Z, -1, 1)) / Rad;
            azimuth = Math.Atan2(-d.Y, d.X) / Rad;
        }

        /// <summary>Plus basse hauteur atteinte (lyre posée ; suspendue : la plus haute, en négatif du sol).</summary>
        public static double LowestElevation(LyreCalibrationData calibration)
        {
            var c = Normalize(calibration);
            // Suspendue : elle vise plutôt vers le bas, la limite est en haut (pas de zone grisée)
            if (c.Hanging) return -90;
            return Math.Max(-90, 90 - c.TiltRange / 2);
        }

        /// <summary>Angles de la lyre de valeur DMX (0 à 255) au plus bas / au plus haut.</summary>
        private static void panLimits(LyreCalibrationData c, out double min, out double max)
        {
            var sign = panSign(c);
            var a = sign * (0 - c.PanFront) / 255 * c.PanRange;
            var b = sign * (255 - c.PanFront) / 255 * c.PanRange;
            min = Math.Min(a, b);
            max = Math.Max(a, b);
        }

        /// <summary>
        /// Sens du Pan : par défaut la valeur DMX monte quand la tête tourne vers la gauche (vu de la console) ;
        /// « Pan inversé » : vers la droite.
        /// </summary>
        private static int panSign(LyreCalibrationData c) => c.PanReverse ? 1 : -1;

        /// <summary>
        /// Sens du Tilt : par défaut la valeur DMX descend quand la tête bascule vers son « devant »
        /// (Pan 0 et Tilt 0 : le faisceau vise devant, à fond) ; « Tilt inversé » : elle monte.
        /// </summary>
        private static int tiltSign(LyreCalibrationData c) => c.TiltReverse ? 1 : -1;

        private static void tiltLimits(LyreCalibrationData c, out double min, out double max)
        {
            var sign = tiltSign(c);
            var a = sign * (0 - c.TiltVertical) / 255 * c.TiltRange;
            var b = sign * (255 - c.TiltVertical) / 255 * c.TiltRange;
            min = Math.Min(a, b);
            max = Math.Max(a, b);
        }

        /// <summary>Valeur DMX 16 bits (canal × 256 + canal fin) du Pan de la lyre (degrés depuis « devant »).</summary>
        public static int PanDmx16(LyreCalibrationData c, double panDegrees)
        {
            var value = c.PanFront + panSign(c) * panDegrees / c.PanRange * 255;
            return to16(value);
        }

        public static int TiltDmx16(LyreCalibrationData c, double tiltDegrees)
        {
            var value = c.TiltVertical + tiltSign(c) * tiltDegrees / c.TiltRange * 255;
            return to16(value);
        }

        /// <summary>Valeur DMX d'un tour complet de Pan (360°) : le pavé de position n'utilise que ce premier tour.</summary>
        public static double PanTurnDmx(LyreCalibrationData calibration)
        {
            var c = Normalize(calibration);
            return Math.Min(255, 360 / c.PanRange * 255);
        }

        /// <summary>
        /// Pavé de position (vu du dessus de la lyre) : Pan en degrés depuis « devant », vers la droite (0 à 360°),
        /// Tilt en degrés depuis la verticale, vers ce Pan. Le Pan reste dans le premier tour de la course
        /// (360° : DMX 0 à 170 pour une course de 540°), le Tilt du côté où il bascule vers ce Pan.
        /// </summary>
        public static void PadDmx(LyreCalibrationData calibration, double panDegrees, double tiltDegrees, out int pan16, out int tilt16)
        {
            var c = Normalize(calibration);
            var turn = PanTurnDmx(c);
            var value = c.PanFront + panSign(c) * panDegrees / c.PanRange * 255;
            if (c.PanRange >= 360)
            {
                value %= turn;
                if (value < 0) value += turn;
            }
            pan16 = to16(value);
            tilt16 = TiltDmx16(c, clamp(tiltDegrees, 0, c.TiltRange / 2));
        }

        /// <summary>
        /// Comme <see cref="PadDmx"/>, mais au plus près de la position actuelle de la lyre (glisser sur le pavé) :
        /// le Pan continue au-delà d'un tour tant que sa course le permet (pas de retour à 0° en repassant « devant »,
        /// qui ferait faire un tour complet à l'envers), et en passant par la verticale le Tilt bascule de l'autre
        /// côté au lieu de faire tourner le Pan d'un demi-tour.
        /// </summary>
        public static void PadDmxFrom(LyreCalibrationData calibration, double panDegrees, double tiltDegrees,
            int fromPan16, int fromTilt16, out int pan16, out int tilt16)
        {
            var c = Normalize(calibration);
            tiltDegrees = clamp(tiltDegrees, 0, c.TiltRange / 2);
            var fromPan = panSign(c) * (fromPan16 / 65535.0 * 255 - c.PanFront) / 255 * c.PanRange;
            var fromTilt = tiltSign(c) * (fromTilt16 / 65535.0 * 255 - c.TiltVertical) / 255 * c.TiltRange;
            panLimits(c, out var panMin, out var panMax);
            tiltLimits(c, out var tiltMin, out var tiltMax);

            var reachable = new List<(Pose Pose, double Cost)>();
            foreach (var side in new[] { 1, -1 })
            {
                var t = side * tiltDegrees;
                if (t < tiltMin - 1e-6 || t > tiltMax + 1e-6) continue;
                var p0 = side == 1 ? panDegrees : panDegrees + 180;
                var kMin = (int)Math.Floor((panMin - p0) / 360);
                var kMax = (int)Math.Ceiling((panMax - p0) / 360);
                for (int k = kMin; k <= kMax; k++)
                {
                    var p = p0 + 360 * k;
                    if (p < panMin - 1e-6 || p > panMax + 1e-6) continue;
                    reachable.Add((new Pose { Pan = p, Tilt = t, Reachable = true }, Math.Abs(p - fromPan) + Math.Abs(t - fromTilt)));
                }
            }
            if (reachable.Count == 0)
            {
                PadDmx(c, panDegrees, tiltDegrees, out pan16, out tilt16);
                return;
            }
            var best = reachable.OrderBy(x => x.Cost).First();
            // Butée de Pan : un saut est inévitable ; on repart du plus loin des butées pour ne sauter qu'une fois
            if (best.Cost > 45)
            {
                best = reachable.OrderByDescending(x => Math.Min(x.Pose.Pan - panMin, panMax - x.Pose.Pan)).ThenBy(x => x.Cost).First();
            }
            pan16 = PanDmx16(c, best.Pose.Pan);
            tilt16 = TiltDmx16(c, best.Pose.Tilt);
        }

        /// <summary>Inverse de <see cref="PadDmx"/> : où se trouve une position DMX sur le pavé (Pan 0 à 360°, Tilt ≥ 0).</summary>
        public static void PadAngles(LyreCalibrationData calibration, int pan16, int tilt16, out double panDegrees, out double tiltDegrees)
        {
            var c = Normalize(calibration);
            var pan = pan16 / 65535.0 * 255;
            var tilt = tilt16 / 65535.0 * 255;
            panDegrees = panSign(c) * (pan - c.PanFront) / 255 * c.PanRange;
            tiltDegrees = tiltSign(c) * (tilt - c.TiltVertical) / 255 * c.TiltRange;
            // Basculée de l'autre côté : même direction que le Pan opposé basculé de ce côté-ci
            if (tiltDegrees < 0)
            {
                tiltDegrees = -tiltDegrees;
                panDegrees += 180;
            }
            panDegrees = (panDegrees % 360 + 360) % 360;
        }

        /// <summary>
        /// Direction de la scène (azimut, hauteur en degrés) d'un point du pavé (Pan 0 à 360°, Tilt depuis la verticale) :
        /// le pavé est vu depuis la lyre, une lyre suspendue est retournée.
        /// </summary>
        public static void PadAim(LyreCalibrationData calibration, double panDegrees, double tiltDegrees, out double azimuth, out double elevation)
        {
            var c = Normalize(calibration);
            var d = Direction(panDegrees, 90 - tiltDegrees);
            if (c.Hanging) d = new Vec3(d.X, -d.Y, -d.Z);
            Angles(d, out azimuth, out elevation);
            // Faisceau dans l'axe : l'azimut ne veut rien dire, on garde celui du pavé
            if (tiltDegrees < 0.5) azimuth = c.Hanging ? -panDegrees : panDegrees;
            azimuth = (azimuth % 360 + 540) % 360 - 180;
        }

        /// <summary>Inverse de <see cref="PadAim"/> : point du pavé (Pan 0 à 360°, Tilt depuis la verticale) d'une direction.</summary>
        public static void AimPad(LyreCalibrationData calibration, double azimuth, double elevation, out double panDegrees, out double tiltDegrees)
        {
            var c = Normalize(calibration);
            var d = Direction(azimuth, elevation);
            if (c.Hanging) d = new Vec3(d.X, -d.Y, -d.Z);
            tiltDegrees = Math.Acos(clamp(d.Z, -1, 1)) / Rad;
            var horizontal = Math.Sqrt(d.X * d.X + d.Y * d.Y);
            panDegrees = horizontal < 1e-6 ? (c.Hanging ? -azimuth : azimuth) : Math.Atan2(-d.Y, d.X) / Rad;
            panDegrees = (panDegrees % 360 + 360) % 360;
        }

        /// <summary>Pan / Tilt (DMX 16 bits) d'une seule direction : position de test de la calibration.</summary>
        public static void PoseDmx(LyreCalibrationData calibration, double azimuth, double elevation, out int pan16, out int tilt16)
        {
            var c = Normalize(calibration);
            var poses = Track(c, new[] { Direction(azimuth, elevation) });
            pan16 = PanDmx16(c, poses[0].Pan);
            tilt16 = TiltDmx16(c, poses[0].Tilt);
        }

        public struct Pose
        {
            public double Pan, Tilt;
            public bool Reachable;
        }

        /// <summary>
        /// Angles de la lyre (degrés) pour chaque direction d'un tracé fermé, sans saut : parmi les façons
        /// d'atteindre la première direction, celle qui garde le tracé dans les courses (et le plus loin des butées).
        /// </summary>
        public static List<Pose> Track(LyreCalibrationData calibration, IList<Vec3> directions)
        {
            var c = Normalize(calibration);
            var result = new List<Pose>();
            if (directions.Count == 0) return result;
            panLimits(c, out var panMin, out var panMax);
            var panMiddle = (panMin + panMax) / 2;

            List<Pose> best = null;
            var bestScore = double.MaxValue;
            foreach (var start in candidates(c, directions[0], double.NaN))
            {
                var path = follow(c, directions, start, out var outside);
                // Sauts en route : la tête change de côté (butée de Pan atteinte) et la forme se casse
                double jumps = 0;
                for (int i = 1; i < path.Count; i++)
                {
                    jumps += Math.Max(0, Math.Abs(path[i].Pan - path[i - 1].Pan) + Math.Abs(path[i].Tilt - path[i - 1].Tilt) - 45);
                }
                var pathMiddle = (path.Min(x => x.Pan) + path.Max(x => x.Pan)) / 2;
                // Hors des courses d'abord, puis sans saut, puis le plus de marge des deux côtés, puis Tilt vers l'avant
                var score = outside * 100000 + jumps * 100 + Math.Abs(pathMiddle - panMiddle) + (start.Tilt < 0 ? 0.5 : 0);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = path;
                }
            }
            return best ?? result;
        }

        private static List<Pose> follow(LyreCalibrationData c, IList<Vec3> directions, Pose start, out int outside)
        {
            var path = new List<Pose>(directions.Count) { limit(c, start) };
            outside = start.Reachable ? 0 : 1;
            var previous = start;
            for (int i = 1; i < directions.Count; i++)
            {
                var next = closest(c, directions[i], previous);
                if (!next.Reachable) outside++;
                path.Add(limit(c, next));
                previous = next;
            }
            return path;
        }

        /// <summary>Façon d'atteindre la direction la plus proche de la position d'avant (dans les courses si possible).</summary>
        private static Pose closest(LyreCalibrationData c, Vec3 direction, Pose previous)
        {
            Pose best = default(Pose);
            var bestCost = double.MaxValue;
            foreach (var candidate in candidates(c, direction, previous.Pan))
            {
                var cost = Math.Abs(candidate.Pan - previous.Pan) + Math.Abs(candidate.Tilt - previous.Tilt) + (candidate.Reachable ? 0 : 100000);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = candidate;
                }
            }
            return best;
        }

        /// <summary>
        /// Toutes les façons d'atteindre une direction : Tilt d'un côté (Pan = azimut) ou de l'autre
        /// (Pan + 180°), à chaque tour de Pan. Faisceau dans l'axe de la base : Pan gardé (<paramref name="keepPan"/>).
        /// </summary>
        private static IEnumerable<Pose> candidates(LyreCalibrationData c, Vec3 direction, double keepPan)
        {
            var d = direction.Normalized();
            // Lyre suspendue : retournée autour de l'axe devant / derrière
            if (c.Hanging) d = new Vec3(d.X, -d.Y, -d.Z);
            var tilt = Math.Acos(clamp(d.Z, -1, 1)) / Rad;
            var horizontal = Math.Sqrt(d.X * d.X + d.Y * d.Y);
            var pan = horizontal < 1e-6 && !double.IsNaN(keepPan) ? keepPan : Math.Atan2(-d.Y, d.X) / Rad;
            panLimits(c, out var panMin, out var panMax);
            tiltLimits(c, out var tiltMin, out var tiltMax);
            foreach (var side in new[] { 1, -1 })
            {
                var t = side * tilt;
                var p0 = side == 1 ? pan : pan + 180;
                // Tours de Pan qui tombent dans la course (et un de chaque côté pour les directions hors course)
                var kMin = (int)Math.Floor((panMin - p0) / 360) - 1;
                var kMax = (int)Math.Ceiling((panMax - p0) / 360) + 1;
                for (int k = kMin; k <= kMax; k++)
                {
                    var p = p0 + 360 * k;
                    yield return new Pose
                    {
                        Pan = p,
                        Tilt = t,
                        Reachable = p >= panMin - 1e-6 && p <= panMax + 1e-6 && t >= tiltMin - 1e-6 && t <= tiltMax + 1e-6
                    };
                }
            }
        }

        /// <summary>Position ramenée dans les courses (direction hors d'atteinte : au plus près).</summary>
        private static Pose limit(LyreCalibrationData c, Pose pose)
        {
            panLimits(c, out var panMin, out var panMax);
            tiltLimits(c, out var tiltMin, out var tiltMax);
            return new Pose { Pan = clamp(pose.Pan, panMin, panMax), Tilt = clamp(pose.Tilt, tiltMin, tiltMax), Reachable = pose.Reachable };
        }

        private static int to16(double dmx) => (int)Math.Round(clamp(dmx, 0, 255) / 255 * 65535);

        private static double clamp(double value, double min, double max)
        {
            if (double.IsNaN(value)) return min;
            return Math.Max(min, Math.Min(max, value));
        }
    }
}
