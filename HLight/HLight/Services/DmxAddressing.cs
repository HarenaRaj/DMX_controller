using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Services
{
    /// <summary>Une LED du patch : son adresse et le nombre de canaux de son modèle.</summary>
    public sealed class PatchFixture
    {
        public Guid Key { get; set; }
        public string Name { get; set; }

        /// <summary>Modèle (nom du magasin de LED) et son identifiant (null : modèle inconnu).</summary>
        public string FixtureName { get; set; }
        public int? FixtureId { get; set; }

        /// <summary>Premier canal (1 à 512).</summary>
        public int Address { get; set; }

        /// <summary>Nombre de canaux occupés à partir de l'adresse.</summary>
        public int Size { get; set; }

        public int End => Address + Size - 1;

        /// <summary>Canaux hors de l'univers (avant 1 ou après 512).</summary>
        public bool OutOfUniverse => Address < 1 || End > DmxAddressing.UniverseSize;
    }

    /// <summary>
    /// Conflits d'adresses DMX (LED dont les canaux se chevauchent) et adressage automatique.
    /// Deux LED du même modèle à la même adresse sont liées (voir <see cref="LinkedLeds"/>) : même sortie
    /// voulue, pas un conflit ; l'adressage automatique les garde ensemble.
    /// </summary>
    public static class DmxAddressing
    {
        public const int UniverseSize = DmxSender.UniverseSize;

        public static List<PatchFixture> From(IEnumerable<HLedControl> ledControls)
        {
            var list = new List<PatchFixture>();
            foreach (var ledControl in ledControls.Where(x => !x.IsDisposed && x.Led != null))
            {
                var led = ledControl.Led;
                var channels = ledControl.OutputLed?.Channels ?? led.Channels;
                // Même calcul que HLedControl.WriteDmx : numéro de canal du modèle, sinon rang
                var size = 0;
                if (channels != null)
                {
                    for (int i = 0; i < channels.Count; i++)
                    {
                        size = Math.Max(size, channels[i].ChannelNumber > 0 ? channels[i].ChannelNumber : i + 1);
                    }
                }
                if (size == 0) size = Math.Max(1, led.StoreLed?.NumberChannel ?? 1);
                list.Add(new PatchFixture
                {
                    Key = led.Key,
                    Name = led.Name,
                    FixtureName = led.StoreLed?.Name,
                    FixtureId = led.StoreLed?.Id,
                    Address = led.ChannelBegin,
                    Size = size
                });
            }
            return list.OrderBy(x => x.Address).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Même modèle, même adresse : LED liées (mêmes canaux, même sortie).</summary>
        public static bool Linked(PatchFixture a, PatchFixture b)
        {
            return a.FixtureId != null && a.FixtureId == b.FixtureId && a.Address == b.Address;
        }

        /// <summary>Canaux communs sans être liées : seule la dernière modifiée sort.</summary>
        public static bool Overlap(PatchFixture a, PatchFixture b)
        {
            return a.Key != b.Key && a.Address <= b.End && b.Address <= a.End && !Linked(a, b);
        }

        /// <summary>Pour chaque LED en conflit : les LED dont les canaux chevauchent les siens.</summary>
        public static Dictionary<Guid, List<PatchFixture>> Conflicts(IList<PatchFixture> fixtures)
        {
            var result = new Dictionary<Guid, List<PatchFixture>>();
            for (int i = 0; i < fixtures.Count; i++)
            {
                for (int j = i + 1; j < fixtures.Count; j++)
                {
                    if (!Overlap(fixtures[i], fixtures[j])) continue;
                    add(result, fixtures[i].Key, fixtures[j]);
                    add(result, fixtures[j].Key, fixtures[i]);
                }
            }
            return result;
        }

        /// <summary>LED liées à celle-ci (même modèle, même adresse).</summary>
        public static List<PatchFixture> LinkedWith(PatchFixture fixture, IEnumerable<PatchFixture> fixtures)
        {
            return fixtures.Where(x => x.Key != fixture.Key && Linked(x, fixture)).ToList();
        }

        /// <summary>
        /// Adresses proposées (seulement celles qui changent : clé de la LED → nouvelle adresse).
        /// <paramref name="all"/> : toutes les LED à la suite à partir de <paramref name="start"/>, dans l'ordre des
        /// adresses actuelles ; sinon seules les LED en conflit ou hors univers bougent, vers la première place
        /// libre à partir de leur adresse (sinon depuis <paramref name="start"/>), les autres ne changent pas.
        /// <paramref name="round"/> : adresses « rondes » (1, 11, 21…), plus simples à régler sur les projecteurs.
        /// <paramref name="unplaced"/> : LED sans place libre (univers plein).
        /// </summary>
        public static Dictionary<Guid, int> Propose(IList<PatchFixture> fixtures, bool all, int start, bool round, out List<PatchFixture> unplaced)
        {
            unplaced = new List<PatchFixture>();
            start = Math.Max(1, Math.Min(UniverseSize, start));
            // Les LED liées bougent ensemble : un bloc par adresse liée
            var units = fixtures
                .GroupBy(x => x.FixtureId != null ? $"{x.FixtureId}:{x.Address}" : x.Key.ToString())
                .Select(g => new Unit(g.ToList()))
                .OrderBy(x => x.Address).ThenBy(x => x.Members[0].Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            var proposal = new Dictionary<Guid, int>();
            if (all)
            {
                var next = start;
                foreach (var unit in units)
                {
                    var address = round ? roundUp(next) : next;
                    if (address + unit.Size - 1 > UniverseSize)
                    {
                        unplaced.AddRange(unit.Members);
                        continue;
                    }
                    assign(proposal, unit, address);
                    next = address + unit.Size;
                }
                return proposal;
            }

            // Les LED bien placées gardent leur adresse (la première arrivée garde la sienne en cas de chevauchement)
            var used = new bool[UniverseSize + 1];
            var movers = new List<Unit>();
            foreach (var unit in units)
            {
                if (unit.Address >= 1 && unit.End <= UniverseSize && isFree(used, unit.Address, unit.Size))
                {
                    mark(used, unit.Address, unit.Size);
                }
                else
                {
                    movers.Add(unit);
                }
            }
            foreach (var unit in movers)
            {
                var address = findPlace(used, unit.Size, Math.Max(start, unit.Address), round);
                if (address < 0) address = findPlace(used, unit.Size, start, round);
                if (address < 0)
                {
                    unplaced.AddRange(unit.Members);
                    continue;
                }
                mark(used, address, unit.Size);
                assign(proposal, unit, address);
            }
            return proposal;
        }

        /// <summary>Adresse « ronde » suivante : 1, 11, 21…</summary>
        private static int roundUp(int address)
        {
            return (address + 8) / 10 * 10 + 1;
        }

        private static int findPlace(bool[] used, int size, int from, bool round)
        {
            var address = round ? roundUp(from) : from;
            while (address + size - 1 <= UniverseSize)
            {
                if (isFree(used, address, size)) return address;
                address += round ? 10 : 1;
            }
            return -1;
        }

        private static bool isFree(bool[] used, int address, int size)
        {
            for (int channel = address; channel < address + size; channel++)
            {
                if (channel > UniverseSize || used[channel]) return false;
            }
            return true;
        }

        private static void mark(bool[] used, int address, int size)
        {
            for (int channel = address; channel < address + size && channel <= UniverseSize; channel++) used[channel] = true;
        }

        private static void assign(Dictionary<Guid, int> proposal, Unit unit, int address)
        {
            foreach (var member in unit.Members)
            {
                if (member.Address != address) proposal[member.Key] = address;
            }
        }

        private static void add(Dictionary<Guid, List<PatchFixture>> result, Guid key, PatchFixture other)
        {
            if (!result.TryGetValue(key, out var list)) result[key] = list = new List<PatchFixture>();
            list.Add(other);
        }

        private sealed class Unit
        {
            public Unit(List<PatchFixture> members)
            {
                Members = members;
                Address = members[0].Address;
                Size = members.Max(x => x.Size);
            }

            public List<PatchFixture> Members { get; }
            public int Address { get; }
            public int Size { get; }
            public int End => Address + Size - 1;
        }
    }
}
