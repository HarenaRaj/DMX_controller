using HLight.Enums;
using HLight.Models.Show;
using HLight.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// Parties Lyres d'un groupe : des groupes cachés du show, liés à leur groupe (parent), qui
    /// contiennent ses lyres (LED avec Pan / Tilt). Chacune a ses propres scènes, animations,
    /// vitesse et fondu par défaut, et ne pilote que Pan, Tilt, vitesse moteurs, Zoom, Reset et
    /// Fonctions ; le groupe lui-même ne pilote plus que les couleurs.
    ///  - par défaut, une seule partie pour toutes les lyres du groupe (elles bougent ensemble) ;
    ///  - option du groupe « Une liste par lyre » (<see cref="GroupData.SplitMovers"/>) : une partie
    ///    par lyre. Des lyres du même modèle à la même adresse font forcément la même chose :
    ///    elles comptent pour une seule lyre.
    /// </summary>
    public static class MovementGroups
    {
        public static string NameOf(string parentName) => $"{parentName} · Mouvements";

        private static string nameOf(ShowDocument document, GroupData parent, List<Guid> lyre)
        {
            if (!parent.SplitMovers) return NameOf(parent.Name);
            var names = lyre.Select(key => document.Leds.FirstOrDefault(x => x.Key == key)?.Name)
                .Where(x => !string.IsNullOrEmpty(x)).Distinct();
            return $"{parent.Name} · {string.Join(" / ", names)}";
        }

        /// <summary>Parties Lyres du groupe, dans l'ordre de leurs lyres dans le groupe.</summary>
        public static List<GroupData> Parts(ShowDocument document, Guid parentKey)
        {
            var parent = document.Groups.FirstOrDefault(x => x.Key == parentKey);
            var order = parent?.LedKeys ?? new List<Guid>();
            return document.Groups.Where(x => x.Parent == parentKey)
                .Select((part, i) => new { part, i })
                .OrderBy(x =>
                {
                    var first = x.part.LedKeys.Select(k => order.IndexOf(k)).Where(k => k >= 0).DefaultIfEmpty(int.MaxValue).Min();
                    return first;
                })
                .ThenBy(x => x.i)
                .Select(x => x.part)
                .ToList();
        }

        public static bool HasMovement(LedData led)
        {
            return led?.Channels != null && led.Channels.Any(x =>
            {
                var type = ShowMapping.ParseChannelType(x.Type);
                return type == ChannelType.Pan || type == ChannelType.Tilt;
            });
        }

        /// <summary>
        /// Lyres du groupe, dans son ordre : les LED du même modèle à la même adresse (même sortie)
        /// forment une seule lyre.
        /// </summary>
        public static List<List<Guid>> Lyres(ShowDocument document, GroupData parent)
        {
            var lyres = new List<List<Guid>>();
            var byAddress = new Dictionary<string, List<Guid>>();
            foreach (var key in parent.LedKeys)
            {
                var led = document.Leds.FirstOrDefault(x => x.Key == key);
                if (!HasMovement(led)) continue;
                var address = $"{led.FixtureId}:{led.UniverseId}:{led.Address}";
                if (!byAddress.TryGetValue(address, out var lyre))
                {
                    byAddress[address] = lyre = new List<Guid>();
                    lyres.Add(lyre);
                }
                lyre.Add(key);
            }
            return lyres;
        }

        /// <summary>
        /// Met les parties Lyres du groupe à jour : une partie pour toutes ses lyres (ou une par lyre
        /// avec l'option), son nom suit celui du groupe. Une partie garde ses scènes tant que sa lyre
        /// est dans le groupe ; sans aucune lyre, la première partie est gardée (vide) pour les retrouver
        /// si une lyre revient. Renvoie vrai si le show a changé.
        /// </summary>
        public static bool Sync(ShowDocument document, GroupData parent)
        {
            if (parent == null || parent.Parent != null) return false;
            var lyres = Lyres(document, parent);
            var wanted = parent.SplitMovers
                ? lyres
                : lyres.Count > 0 ? new List<List<Guid>> { lyres.SelectMany(x => x).ToList() } : new List<List<Guid>>();

            var changed = false;
            var existing = document.Groups.Where(x => x.Parent == parent.Key).ToList();
            var claimed = new HashSet<GroupData>();
            foreach (var lyre in wanted)
            {
                // La partie qui pilotait déjà une de ces lyres, sinon une partie restée vide, sinon une nouvelle
                var part = existing.FirstOrDefault(x => !claimed.Contains(x) && x.LedKeys.Intersect(lyre).Any())
                    ?? existing.FirstOrDefault(x => !claimed.Contains(x) && x.LedKeys.Count == 0);
                if (part == null)
                {
                    part = new GroupData
                    {
                        Id = document.NewId(),
                        Key = Guid.NewGuid(),
                        Parent = parent.Key
                    };
                    document.Groups.Add(part);
                    existing.Add(part);
                    changed = true;
                }
                claimed.Add(part);
                if (!part.LedKeys.SequenceEqual(lyre))
                {
                    part.LedKeys = lyre.ToList();
                    changed = true;
                }
                var name = nameOf(document, parent, lyre);
                if (part.Name != name)
                {
                    part.Name = name;
                    changed = true;
                }
            }

            var unclaimed = existing.Where(x => !claimed.Contains(x)).ToList();
            if (wanted.Count == 0 && unclaimed.Count > 0)
            {
                // Plus de lyre : la première partie reste (vide) avec ses scènes
                var kept = unclaimed[0];
                unclaimed.RemoveAt(0);
                if (kept.LedKeys.Count > 0)
                {
                    kept.LedKeys = new List<Guid>();
                    changed = true;
                }
                if (kept.Name != NameOf(parent.Name))
                {
                    kept.Name = NameOf(parent.Name);
                    changed = true;
                }
            }
            foreach (var part in unclaimed)
            {
                document.Groups.Remove(part);
                changed = true;
            }
            return changed;
        }

        /// <summary>
        /// Option « Une liste par lyre ». Activée : la partie existante reste à la première lyre et
        /// chaque autre lyre reçoit une copie de ses scènes et animations (rien n'est perdu, chacune
        /// peut ensuite évoluer seule). Désactivée : la première partie pilote toutes les lyres,
        /// les autres sont supprimées avec leurs scènes et animations.
        /// </summary>
        public static bool SetSplit(ShowDocument document, GroupData parent, bool split)
        {
            if (parent == null || parent.Parent != null || parent.SplitMovers == split) return false;
            var source = Parts(document, parent.Key).FirstOrDefault();
            var before = new HashSet<Guid>(document.Groups.Where(x => x.Parent == parent.Key).Select(x => x.Key));
            parent.SplitMovers = split;
            Sync(document, parent);
            if (split && source != null)
            {
                foreach (var part in document.Groups.Where(x => x.Parent == parent.Key && !before.Contains(x.Key)).ToList())
                {
                    copyContent(document, source, part);
                }
            }
            return true;
        }

        /// <summary>Copie les pages de scènes et les animations (nouvelles clés, pas renumérotés).</summary>
        private static void copyContent(ShowDocument document, GroupData source, GroupData target)
        {
            var sceneKeys = new Dictionary<Guid, Guid>();
            target.ScenePages = source.ScenePages.Select(page => new ScenePageData
            {
                Id = document.NewId(),
                Key = Guid.NewGuid(),
                Name = page.Name,
                Scenes = page.Scenes.Select(scene =>
                {
                    var key = Guid.NewGuid();
                    sceneKeys[scene.Key] = key;
                    return new SceneData
                    {
                        Id = document.NewId(),
                        Key = key,
                        Name = scene.Name,
                        Order = scene.Order,
                        Leds = scene.Leds.Select(led => new SceneLedData
                        {
                            LedKey = led.LedKey,
                            Channels = led.Channels.Select(channel => new ChannelValueData
                            {
                                Id = document.NewId(),
                                Number = channel.Number,
                                Type = channel.Type,
                                Value = channel.Value
                            }).ToList()
                        }).ToList()
                    };
                }).ToList()
            }).ToList();
            target.Animations = source.Animations.Select(animation => new AnimationData
            {
                Id = document.NewId(),
                Key = Guid.NewGuid(),
                Name = animation.Name,
                Order = animation.Order,
                Speed = animation.Speed,
                Fader = animation.Fader,
                SceneKeys = animation.SceneKeys.Where(sceneKeys.ContainsKey).Select(x => sceneKeys[x]).ToList(),
                // Mouvement généré : même clé de lien, la copie joue avec l'original (rang de sa lyre)
                Movement = animation.Movement?.Clone()
            }).ToList();
        }

        /// <summary>Au chargement (et après Annuler) : parties à jour, parties orphelines retirées.</summary>
        public static void SyncAll(ShowDocument document)
        {
            var parents = document.Groups.Where(x => x.Parent == null).ToList();
            var keys = new HashSet<Guid>(parents.Select(x => x.Key));
            document.Groups.RemoveAll(x => x.Parent != null && !keys.Contains(x.Parent.Value));
            foreach (var parent in parents)
            {
                Sync(document, parent);
            }
        }
    }
}
