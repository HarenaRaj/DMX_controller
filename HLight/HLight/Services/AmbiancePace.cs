using HLight.Models.Show;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace HLight.Services
{
    /// <summary>
    /// Allure d'une ambiance : lente (l'originale), moyenne ou rapide. L'allure joue sur les lyres : pas plus courts,
    /// mouvement plus ample (une copie élargie du mouvement, dans la liste de chaque lyre) et fondu d'arrivée
    /// raccourci (aucun en rapide). Les couleurs et leur tempo restent ceux de l'originale.
    /// </summary>
    public static class AmbiancePace
    {
        public const string Slow = null;
        public const string Medium = "medium";
        public const string Fast = "fast";

        /// <summary>Allures proposées, de la plus lente à la plus rapide (null : lente).</summary>
        public static readonly string[] All = { Slow, Medium, Fast };

        // Lyres : pas raccourcis (× durée), et un tour du mouvement qui ne dure pas plus de… (ms)
        private const double MediumSteps = 0.4, FastSteps = 0.2;
        private const int MediumTourMs = 4000, FastTourMs = 2000;
        // Au tempo : le BPM de la chanson reste, le pas devient une fraction du temps (× division : ½, ¼)
        private const double MediumDivision = 0.5, FastDivision = 0.25;
        // Pas le plus court : celui du fader Vitesse
        private const int MinStepMs = 100, MaxStepMs = 5000;
        // Mouvement élargi (× amplitude), et au moins tant de degrés autour de la direction visée
        private const double MediumWidth = 1.4, FastWidth = 1.9;
        private const double MediumMinAmplitude = 14, FastMinAmplitude = 22;
        private const double MaxAmplitude = 45;
        // Faisceaux élargis : pas plus bas que ça au-dessus de l'horizon (lyres derrière la chorale),
        // sauf si l'original descend déjà plus bas
        private const double MinElevation = 50;
        // Pour rester haut, un mouvement élargi peut viser jusqu'à tant de degrés plus haut (sans dépasser le zénith)
        private const double MaxRaise = 24, MaxAimElevation = 88;
        // Fondu d'arrivée de l'ambiance : au plus 1 s en moyen, aucun en rapide
        private const int MediumMaxFadeMs = 1000, FastMaxFadeMs = 0;

        /// <summary>Une version d'ambiance et les mouvements élargis qu'elle utilise (à ajouter aux listes des lyres).</summary>
        public sealed class Version
        {
            public GlobalAnimationData Ambiance;
            public List<MovementCopy> Movements = new List<MovementCopy>();
        }

        /// <summary>Mouvement élargi à mettre dans la liste <see cref="PartKey"/> (créé, ou remis à jour s'il y est).</summary>
        public sealed class MovementCopy
        {
            public Guid PartKey;
            public Guid Key;
            public string Name;
            public int Speed;
            public MovementData Movement;
        }

        public static string Normalize(string pace) => pace == Medium || pace == Fast ? pace : Slow;

        public static string Name(string pace)
        {
            switch (Normalize(pace))
            {
                case Medium: return "Moyen";
                case Fast: return "Rapide";
                default: return "Lent";
            }
        }

        /// <summary>Fin du nom des versions : « · moyen », « · rapide ».</summary>
        public static string Suffix(string pace)
        {
            switch (Normalize(pace))
            {
                case Medium: return " · moyen";
                case Fast: return " · rapide";
                default: return "";
            }
        }

        /// <summary>Fin du nom des mouvements élargis : « ○ intro ▸▸ », « ○ intro ▸▸▸ ».</summary>
        private static string movementSuffix(string pace) => pace == Fast ? " ▸▸▸" : " ▸▸";

        /// <summary>Nom sans la fin d'allure (« Bleu · Intro · rapide » → « Bleu · Intro »).</summary>
        public static string BaseName(string name)
        {
            name = name ?? "";
            foreach (var pace in new[] { Medium, Fast })
            {
                var suffix = Suffix(pace);
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return name.Substring(0, name.Length - suffix.Length);
            }
            return name;
        }

        /// <summary>
        /// Version <paramref name="pace"/> (moyenne ou rapide) de l'ambiance : nouvelle clé ; lyres plus rapides
        /// (pas plus courts, tempo Lyres en fractions de temps) sur une copie élargie de leur mouvement ;
        /// fondu d'arrivée raccourci ; couleurs, tempo Couleurs, catégorie et transition inchangés.
        /// </summary>
        public static Version MakeVersion(GlobalAnimationData source, ShowDocument document, string pace)
        {
            pace = Normalize(pace);
            if (pace == Slow) throw new ArgumentException("Allure moyenne ou rapide attendue", nameof(pace));
            var steps = pace == Fast ? FastSteps : MediumSteps;
            var tourMs = pace == Fast ? FastTourMs : MediumTourMs;
            var division = pace == Fast ? FastDivision : MediumDivision;
            var maxFade = pace == Fast ? FastMaxFadeMs : MediumMaxFadeMs;
            var groups = (document?.Groups ?? new List<GroupData>()).ToDictionary(x => x.Key);
            var result = new Version();

            // Mouvements des lyres de l'ambiance : même élargissement pour ceux d'un même lien (Beam G et Beam D)
            var lyreParts = (source.Groups ?? new List<GlobalGroupData>()).SelectMany(x => x.Parts ?? new List<GlobalPartData>())
                .Where(p => p.AnimationKey != null && groups.TryGetValue(p.PartKey, out var g) && g.Parent != null)
                .Select(p => new { Part = p, Group = groups[p.PartKey], Animation = groups[p.PartKey].Animations?.FirstOrDefault(a => a.Key == p.AnimationKey.Value) })
                .Where(x => x.Animation?.Movement != null)
                .ToList();
            var scales = new Dictionary<Guid, Tuple<double, double>>();
            foreach (var link in lyreParts.GroupBy(x => linkOf(x.Animation)))
            {
                scales[link.Key] = widthScale(document, link.Select(x => Tuple.Create(x.Group, x.Animation.Movement)).ToList(), pace);
            }

            var copies = new Dictionary<Guid, MovementCopy>();
            Func<GlobalPartData, GlobalPartData> convert = p =>
            {
                var copy = copyPart(p);
                var lyre = lyreParts.FirstOrDefault(x => x.Part == p);
                if (lyre == null)
                {
                    // Lyres sans mouvement généré : seulement plus rapides
                    if (p.AnimationKey != null && groups.TryGetValue(p.PartKey, out var g) && g.Parent != null) copy.Speed = 5100 - fasterStep(p.Speed, steps, tourMs, 0);
                    return copy;
                }
                var fit = scales[linkOf(lyre.Animation)];
                var movement = widen(lyre.Animation.Movement, fit.Item1, pace, fit.Item2);
                var ms = fasterStep(p.Speed, steps, tourMs, MovementGenerator.Normalize(movement).Points);
                copy.Speed = 5100 - ms;
                copy.Fader = 1;
                copy.AnimationKey = derived(lyre.Animation.Key, pace);
                if (!copies.ContainsKey(copy.AnimationKey.Value))
                {
                    var name = BaseName(lyre.Animation.Name);
                    foreach (var suffix in new[] { movementSuffix(Fast), movementSuffix(Medium) })
                    {
                        if (name.EndsWith(suffix)) name = name.Substring(0, name.Length - suffix.Length);
                    }
                    copies[copy.AnimationKey.Value] = new MovementCopy
                    {
                        PartKey = p.PartKey,
                        Key = copy.AnimationKey.Value,
                        Name = name + movementSuffix(pace),
                        Speed = copy.Speed,
                        Movement = movement
                    };
                }
                return copy;
            };

            result.Ambiance = new GlobalAnimationData
            {
                Key = Guid.NewGuid(),
                Name = BaseName(source.Name) + Suffix(pace),
                Category = source.Category,
                Pace = pace,
                Transition = source.Transition,
                ColorsTempo = copyTempo(source.ColorsTempo, 1),
                LyresTempo = copyTempo(source.LyresTempo, division),
                FadeMs = Math.Min(LiveTransition.FadeOf(source.FadeMs), maxFade),
                Groups = (source.Groups ?? new List<GlobalGroupData>()).Select(g => new GlobalGroupData
                {
                    GroupKey = g.GroupKey,
                    LyreMode = g.LyreMode,
                    Parts = (g.Parts ?? new List<GlobalPartData>()).Select(convert).ToList()
                }).ToList()
            };
            result.Movements = copies.Values.ToList();
            return result;
        }

        /// <summary>
        /// Met les mouvements élargis dans les listes des lyres du show (sans passer par l'écran) :
        /// mis à jour s'ils y sont déjà (même clé), sinon ajoutés à la fin. Les pas sont refaits au chargement.
        /// </summary>
        public static void AddMovements(ShowDocument document, Version version)
        {
            foreach (var copy in version.Movements)
            {
                var group = document.Groups.FirstOrDefault(x => x.Key == copy.PartKey);
                if (group == null) continue;
                var existing = group.Animations.FirstOrDefault(x => x.Key == copy.Key);
                if (existing != null)
                {
                    existing.Name = copy.Name;
                    existing.Movement = copy.Movement.Clone();
                    continue;
                }
                group.Animations.Add(new AnimationData
                {
                    Id = document.NewId(),
                    Key = copy.Key,
                    Name = copy.Name,
                    Order = group.Animations.Count == 0 ? 1 : group.Animations.Max(x => x.Order) + 1,
                    Speed = copy.Speed,
                    Fader = 1,
                    Movement = copy.Movement.Clone()
                });
            }
        }

        /// <summary>Pas des lyres plus court : × <paramref name="steps"/>, un tour en <paramref name="tourMs"/> au plus (si on connaît les pas).</summary>
        private static int fasterStep(int speed, double steps, int tourMs, int points)
        {
            // Vitesse = 5100 − pas (ms)
            var step = Math.Max(MinStepMs, Math.Min(MaxStepMs, 5100 - speed));
            var newStep = step * steps;
            if (points > 0) newStep = Math.Min(newStep, tourMs / (double)points);
            return Math.Max(MinStepMs, (int)Math.Round(newStep));
        }

        /// <summary>
        /// Élargissement d'un mouvement (le même pour toutes ses listes) : (part de l'élargissement, degrés visés en plus).
        /// Si le mouvement élargi ferait descendre un faisceau sous <see cref="MinElevation"/> (ou sous le point le plus
        /// bas de l'original), il vise un peu plus haut ; sinon il est moins élargi.
        /// </summary>
        private static Tuple<double, double> widthScale(ShowDocument document, List<Tuple<GroupData, MovementData>> uses, string pace)
        {
            var original = uses.Min(x => lowestElevation(document, x.Item1, x.Item2));
            var floor = Math.Min(MinElevation, original);
            for (int tenths = 10; tenths > 0; tenths--)
            {
                var scale = tenths / 10.0;
                for (var raise = 0.0; raise <= MaxRaise; raise += 3)
                {
                    var lowest = uses.Min(x => lowestElevation(document, x.Item1, widen(x.Item2, scale, pace, raise)));
                    if (lowest >= floor - 0.5) return Tuple.Create(scale, raise);
                }
            }
            return Tuple.Create(0.0, 0.0);
        }

        /// <summary>
        /// Copie élargie : amplitudes × celle de l'allure (au moins le minimum de l'allure), × <paramref name="scale"/>
        /// (1 = tout l'élargissement, 0 = aucun) ; lien propre à l'allure (Beam G et Beam D restent liés).
        /// </summary>
        private static MovementData widen(MovementData movement, double scale, string pace, double raise)
        {
            var m = movement.Clone();
            if (!m.Focus && raise > 0) m.Elevation = Math.Min(MaxAimElevation, Math.Max(m.Elevation, m.Elevation + raise));
            var largest = Math.Max(m.Width, m.Height);
            if (largest > 0)
            {
                var factor = pace == Fast ? FastWidth : MediumWidth;
                var minimum = pace == Fast ? FastMinAmplitude : MediumMinAmplitude;
                var full = Math.Max(factor, minimum / largest);
                // Jamais plus étroit que l'original, ni plus large que le plafond
                full = Math.Max(1, Math.Min(full, MaxAmplitude / largest));
                var applied = 1 + (full - 1) * Math.Max(0, Math.Min(1, scale));
                m.Width = Math.Round(m.Width * applied, 1);
                m.Height = Math.Round(m.Height * applied, 1);
            }
            m.Link = derived(movement.Link == Guid.Empty ? Guid.Empty : movement.Link, pace);
            return m;
        }

        /// <summary>Point le plus bas des faisceaux (degrés au-dessus de l'horizon) sur un tour, pour les lyres de la liste.</summary>
        private static double lowestElevation(ShowDocument document, GroupData part, MovementData movement)
        {
            var m = MovementGenerator.Normalize(movement);
            var lyres = MovementGenerator.Lyres(document, part, out var count);
            var lowest = 90.0;
            foreach (var lyre in lyres)
            {
                for (int k = 0; k <= 64; k++)
                {
                    var v = MovementGenerator.DirectionAt(m, k / 64.0, lyre.Rank, count, lyre.Calibration);
                    var length = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
                    if (length <= 0) continue;
                    lowest = Math.Min(lowest, Math.Asin(Math.Max(-1, Math.Min(1, v.Z / length))) * 180 / Math.PI);
                }
            }
            return lowest;
        }

        private static Guid linkOf(AnimationData animation)
        {
            return animation.Movement.Link != Guid.Empty ? animation.Movement.Link : animation.Key;
        }

        /// <summary>Clé fixe tirée d'une autre et de l'allure : refaire une version retrouve les mêmes mouvements.</summary>
        private static Guid derived(Guid key, string pace)
        {
            if (key == Guid.Empty) return Guid.Empty;
            using (var md5 = MD5.Create())
            {
                var bytes = key.ToByteArray().Concat(Encoding.UTF8.GetBytes("allure " + pace)).ToArray();
                return new Guid(md5.ComputeHash(bytes));
            }
        }

        private static GlobalPartData copyPart(GlobalPartData part)
        {
            return new GlobalPartData
            {
                PartKey = part.PartKey,
                AnimationKey = part.AnimationKey,
                Speed = part.Speed,
                Fader = part.Fader,
                FollowsTempo = part.FollowsTempo,
                Leds = part.Leds?.Select(l => new SceneLedData
                {
                    LedKey = l.LedKey,
                    Channels = l.Channels.Select(c => new ChannelValueData { Id = c.Id, Number = c.Number, Type = c.Type, Value = c.Value }).ToList()
                }).ToList()
            };
        }

        /// <summary>Même tempo (BPM de la chanson), pas = division × <paramref name="division"/> (au moins ¼ de temps).</summary>
        private static TempoData copyTempo(TempoData tempo, double division)
        {
            if (tempo == null) return null;
            var value = tempo.Division > 0 ? tempo.Division : 1;
            return new TempoData
            {
                Bpm = tempo.Bpm,
                Division = Math.Max(TempoClock.Divisions.Min(), value * division),
                Synced = tempo.Synced
            };
        }
    }
}
