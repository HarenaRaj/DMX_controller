using HLight.Enums;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Services
{
    /// <summary>Canal de l'univers occupé par une LED : quelle LED, quel modèle, quelle fonction.</summary>
    public sealed class DmxPatchChannel
    {
        public Guid LedKey { get; set; }

        public string LedName { get; set; }

        /// <summary>Adresse de la LED (premier canal de son modèle).</summary>
        public int Address { get; set; }

        public int? FixtureId { get; set; }

        /// <summary>Modèle de projecteur (nom du magasin de LED).</summary>
        public string FixtureName { get; set; }

        public LedType? FixtureType { get; set; }

        public ChannelType Type { get; set; }

        public string TypeName => ChanneTypeString.GetString(Type);

        /// <summary>Rang de la LED dans l'ordre des adresses (couleur du liseré dans le moniteur DMX).</summary>
        public int LedOrder { get; set; }

        /// <summary>Premier et dernier canal DMX (1 à 512) de la LED.</summary>
        public int FirstChannel { get; set; }
        public int LastChannel { get; set; }
    }

    /// <summary>
    /// Patch du show : quelle LED écrit sur quel canal de l'univers DMX (même calcul que
    /// <see cref="HLedControl.WriteDmx"/>). Sert au moniteur et au journal DMX.
    /// </summary>
    public static class DmxPatch
    {
        /// <summary>
        /// Pour chaque index 0-based de l'univers (canal DMX - 1) : les canaux de LED qui y écrivent
        /// (null : canal libre ; plusieurs : LED à la même adresse).
        /// </summary>
        public static List<DmxPatchChannel>[] Build(IEnumerable<HLedControl> ledControls)
        {
            var patch = new List<DmxPatchChannel>[DmxSender.UniverseSize];
            var order = 0;
            foreach (var ledControl in ledControls.Where(x => !x.IsDisposed && x.Led != null && x.OutputLed?.Channels != null)
                .OrderBy(x => x.Led.ChannelBegin))
            {
                var led = ledControl.Led;
                var channels = ledControl.OutputLed.Channels;
                var used = new List<KeyValuePair<int, ChannelType>>();
                for (int i = 0; i < channels.Count; i++)
                {
                    var number = channels[i].ChannelNumber > 0 ? channels[i].ChannelNumber : i + 1;
                    var index = led.ChannelBegin + number - 2;
                    if (index < 0 || index >= DmxSender.UniverseSize) continue;
                    used.Add(new KeyValuePair<int, ChannelType>(index, channels[i].Type));
                }
                if (used.Count == 0) continue;

                var first = used.Min(x => x.Key) + 1;
                var last = used.Max(x => x.Key) + 1;
                var fixture = led.StoreLed ?? ledControl.OutputLed.StoreLed;
                foreach (var entry in used)
                {
                    if (patch[entry.Key] == null) patch[entry.Key] = new List<DmxPatchChannel>();
                    patch[entry.Key].Add(new DmxPatchChannel
                    {
                        LedKey = led.Key,
                        LedName = led.Name,
                        Address = led.ChannelBegin,
                        FixtureId = fixture?.Id,
                        FixtureName = fixture?.Name,
                        FixtureType = fixture?.Type,
                        Type = entry.Value,
                        LedOrder = order,
                        FirstChannel = first,
                        LastChannel = last
                    });
                }
                order++;
            }
            return patch;
        }

        /// <summary>Plusieurs LED sur ce canal.</summary>
        public static bool IsShared(IReadOnlyList<DmxPatchChannel> owners)
        {
            return owners != null && owners.Select(x => x.LedName).Distinct().Count() > 1;
        }

        /// <summary>
        /// LED dont les canaux se chevauchent (autre modèle ou autre adresse) : seule la dernière modifiée sort.
        /// Deux projecteurs du même modèle à la même adresse sont liés (même sortie), pas en conflit.
        /// </summary>
        public static bool IsConflict(IReadOnlyList<DmxPatchChannel> owners)
        {
            if (!IsShared(owners)) return false;
            return owners.Any(x => x.FixtureId == null)
                || owners.Select(x => $"{x.FixtureId}:{x.Address}").Distinct().Count() > 1;
        }
    }
}
