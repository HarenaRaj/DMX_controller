using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Repositories
{
    /// <summary>
    /// LED « lumière principale » du show. Chaque changement passe par
    /// <see cref="ShowStore.MarkChanged"/> : il est enregistré avec le show et annulable (Ctrl+Z).
    /// </summary>
    public sealed class MainLightRepository
    {
        private static MainLightRepository _instance;

        public static MainLightRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new MainLightRepository();
            }
            return _instance;
        }

        private static ShowStore Store => ShowStore.Current;

        private static MainLightsData Data
        {
            get
            {
                var document = ShowStore.Current.Document;
                if (document.MainLights == null) document.Normalize();
                return document.MainLights;
            }
        }

        public HashSet<Guid> GetLedKeys()
        {
            return new HashSet<Guid>(Data.LedKeys);
        }

        public bool Contains(Guid ledKey)
        {
            return Data.LedKeys.Contains(ledKey);
        }

        /// <summary>Ajoute des LED (celles déjà principales sont ignorées). Renvoie le nombre ajouté.</summary>
        public int Add(IEnumerable<Guid> ledKeys)
        {
            var data = Data;
            var existing = new HashSet<Guid>(ShowStore.Current.Document.Leds.Select(x => x.Key));
            var added = ledKeys.Distinct().Where(x => existing.Contains(x) && !data.LedKeys.Contains(x)).ToList();
            if (added.Count == 0) return 0;

            data.LedKeys.AddRange(added);
            Store.MarkChanged(added.Count == 1 ? "Ajouter une LED à la lumière principale" : $"Ajouter {added.Count} LED à la lumière principale");
            return added.Count;
        }

        /// <summary>Retire des LED de la lumière principale. Renvoie le nombre retiré.</summary>
        public int Remove(IEnumerable<Guid> ledKeys)
        {
            var data = Data;
            var keys = new HashSet<Guid>(ledKeys);
            var removed = data.LedKeys.RemoveAll(keys.Contains);
            if (removed == 0) return 0;

            Store.MarkChanged(removed == 1 ? "Retirer une LED de la lumière principale" : $"Retirer {removed} LED de la lumière principale");
            return removed;
        }

        public RgbData GetCool() => Data.Cool;
        public RgbData GetWarm() => Data.Warm;
    }
}
