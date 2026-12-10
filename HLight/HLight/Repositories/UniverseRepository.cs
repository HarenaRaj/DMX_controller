using HLight.Models;
using HLight.Services;
using System.Linq;

namespace HLight.Repositories
{
    public sealed class UniverseRepository
    {
        private static UniverseRepository _instance;

        public static UniverseRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new UniverseRepository();
            }
            return _instance;
        }

        /// <summary>Univers demandé, ou le premier du show s'il n'existe pas (un seul univers géré pour l'instant).</summary>
        public Universe GetUniverseById(int id)
        {
            var universes = ShowStore.Current.Document.Universes;
            var universe = universes.FirstOrDefault(x => x.Id == id) ?? universes.FirstOrDefault();
            return universe == null
                ? new Universe { Id = id, Name = "Univers 1" }
                : new Universe { Id = universe.Id, Name = universe.Name };
        }
    }
}
