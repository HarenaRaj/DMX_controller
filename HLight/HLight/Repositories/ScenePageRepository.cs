using HLight.Models;
using HLight.Models.Show;
using HLight.Services;

namespace HLight.Repositories
{
    /// <summary>Pages de scènes des groupes (onglets Bank1 à Bank8).</summary>
    public sealed class ScenePageRepository
    {
        private static ScenePageRepository _instance;

        public static ScenePageRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new ScenePageRepository();
            }
            return _instance;
        }

        public int InsertScenePage(ScenePage scenePage)
        {
            var document = ShowStore.Current.Document;
            var group = ShowMapping.FindGroup(document, scenePage.GroupId);
            if (group == null) return 0;

            var data = new ScenePageData
            {
                Id = document.NewId(),
                Key = scenePage.Key,
                Name = scenePage.Name
            };
            group.ScenePages.Add(data);
            ShowStore.Current.MarkChanged($"Ajouter une page de scènes à « {group.Name} »");
            return data.Id;
        }
    }
}
