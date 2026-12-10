using HLight.Models;
using HLight.Services;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Repositories
{
    /// <summary>Bibliothèque de projecteurs du show (modèles de LED avec leurs canaux).</summary>
    public sealed class StoreLedRepository
    {
        private static StoreLedRepository _instance;

        public static StoreLedRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new StoreLedRepository();
            }
            return _instance;
        }

        public List<StoreLed> GetStoreLeds()
        {
            return ShowStore.Current.Document.Fixtures
                .Select(x => ShowMapping.ToStoreLed(x, withChannels: true))
                .ToList();
        }
    }
}
