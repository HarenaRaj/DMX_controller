using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// LED du même modèle patchées à la même adresse DMX : ce sont les mêmes canaux, donc
    /// les projecteurs font forcément la même chose. Appelé à chaque tour de la boucle de sortie :
    ///  - valeurs : si l'une change (fader, pavé, scène, animation...), les autres prennent ses valeurs ;
    ///    une LED qui arrive sur l'adresse prend celles des LED qui y étaient déjà ;
    ///  - sortie : une seule écrit dans l'univers DMX, les autres affichent sa sortie
    ///    (<see cref="HLedControl.MirrorSource"/>) ; c'est celle qui a un flash, la lumière principale
    ///    ou un effet en cours, pour qu'un effet posé sur l'une se voie aussi sur l'autre.
    /// </summary>
    public sealed class LinkedLeds
    {
        // Valeurs communes de chaque adresse liée, au tour précédent (clé : modèle + adresse)
        private readonly Dictionary<string, int[]> _values = new Dictionary<string, int[]>();
        // Adresse de chaque LED au tour précédent : distingue les LED déjà liées de celles qui arrivent
        private Dictionary<Guid, string> _lastLinks = new Dictionary<Guid, string>();

        public void Apply(IList<HLedControl> ledControls)
        {
            var links = new Dictionary<Guid, string>();
            var seen = new HashSet<string>();

            var sets = ledControls
                .Where(x => x.Led?.StoreLed != null && x.Led.Channels != null)
                .GroupBy(x => $"{x.Led.StoreLed.Id}:{x.Led.ChannelBegin}");
            foreach (var set in sets)
            {
                var members = set.ToList();
                if (members.Count < 2)
                {
                    members[0].MirrorSource = null;
                    continue;
                }

                seen.Add(set.Key);
                foreach (var member in members) links[member.Led.Key] = set.Key;

                var reference = referenceValues(set.Key, members);
                foreach (var member in members) setValues(member, reference);
                _values[set.Key] = reference;

                // Une seule sortie pour l'adresse : la LED avec un flash, la lumière principale ou un effet
                var leader = members.FirstOrDefault(x => x.HasFlash)
                    ?? members.FirstOrDefault(x => x.IsMainLight)
                    ?? members.FirstOrDefault(x => x.HasEffect)
                    ?? members[0];
                foreach (var member in members)
                {
                    member.MirrorSource = member == leader ? null : leader;
                }
            }

            foreach (var key in _values.Keys.Where(x => !seen.Contains(x)).ToList())
            {
                _values.Remove(key);
            }
            _lastLinks = links;
        }

        /// <summary>
        /// Valeurs à donner à toutes les LED de l'adresse : celles d'une LED déjà liée qui vient
        /// de changer, sinon les valeurs communes du tour précédent. Les LED qui arrivent sur
        /// l'adresse ne comptent pas : elles prennent les valeurs de celles qui y étaient.
        /// </summary>
        private int[] referenceValues(string key, List<HLedControl> members)
        {
            var residents = members
                .Where(x => _lastLinks.TryGetValue(x.Led.Key, out var last) && last == key)
                .ToList();

            if (_values.TryGetValue(key, out var previous) && residents.Count > 0)
            {
                var changed = residents.LastOrDefault(x => !sameValues(x, previous));
                return changed == null ? previous : valuesOf(changed);
            }
            // Nouvelle adresse liée : une LED qui y était seule, sinon la première
            return valuesOf(residents.Count > 0 ? residents[0] : members[0]);
        }

        private static int[] valuesOf(HLedControl ledControl)
        {
            return ledControl.Led.Channels.Select(x => x.Value).ToArray();
        }

        private static bool sameValues(HLedControl ledControl, int[] values)
        {
            var channels = ledControl.Led.Channels;
            if (channels.Count != values.Length) return false;
            for (int i = 0; i < values.Length; i++)
            {
                if (channels[i].Value != values[i]) return false;
            }
            return true;
        }

        private static void setValues(HLedControl ledControl, int[] values)
        {
            var channels = ledControl.Led.Channels;
            for (int i = 0; i < channels.Count && i < values.Length; i++)
            {
                if (channels[i].Value != values[i]) channels[i].Value = values[i];
            }
        }
    }
}
