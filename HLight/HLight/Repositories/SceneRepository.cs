using HLight.Models;
using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Repositories
{
    /// <summary>Scènes : valeurs enregistrées des LED d'un groupe, rangées par page.</summary>
    public sealed class SceneRepository
    {
        private static SceneRepository _instance;

        public static SceneRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new SceneRepository();
            }
            return _instance;
        }

        private static ShowDocument Document => ShowStore.Current.Document;

        public List<Scene> GetScenesByScenePageKey(Guid scenePageKey)
        {
            var page = ShowMapping.FindScenePage(Document, scenePageKey);
            if (page == null) return new List<Scene>();

            return page.Scenes
                .OrderBy(x => x.Order).ThenBy(x => x.Id)
                .Select(x => ShowMapping.ToScene(Document, x, page.Id))
                .ToList();
        }

        public void InsertScene(Scene scene)
        {
            var document = Document;
            var page = ShowMapping.FindScenePage(document, scene.ScenePageId, out var group);
            if (page == null) return;

            var data = new SceneData
            {
                Id = document.NewId(),
                Key = scene.Key,
                Name = scene.Name,
                Order = scene.Order,
                Leds = (scene.Leds ?? new List<Led>()).Select(led => new SceneLedData
                {
                    LedKey = led.Key,
                    Channels = ShowMapping.ToChannelData(led.Channels)
                }).ToList()
            };
            page.Scenes.Add(data);
            scene.Id = data.Id;

            ShowStore.Current.MarkChanged($"Ajouter la scène {scene.Name} à « {group.Name} »");
        }

        /// <summary>Supprime la scène, et la retire des animations qui l'utilisaient.</summary>
        public void DeleteScene(Guid key)
        {
            foreach (var group in Document.Groups)
            {
                foreach (var page in group.ScenePages)
                {
                    var scene = page.Scenes.FirstOrDefault(x => x.Key == key);
                    if (scene == null) continue;

                    page.Scenes.Remove(scene);
                    foreach (var animation in group.Animations)
                    {
                        animation.SceneKeys.RemoveAll(x => x == key);
                    }
                    ShowStore.Current.MarkChanged($"Supprimer la scène {scene.Name} de « {group.Name} »");
                    return;
                }
            }
        }
    }
}
