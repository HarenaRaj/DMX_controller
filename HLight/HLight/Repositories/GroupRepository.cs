using HLight.Models;
using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Repositories
{
    /// <summary>Groupes du show et LED qu'ils contiennent.</summary>
    public sealed class GroupRepository
    {
        private static GroupRepository _instance;

        public static GroupRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new GroupRepository();
            }
            return _instance;
        }

        private static ShowStore Store => ShowStore.Current;
        private static ShowDocument Document => ShowStore.Current.Document;

        /// <summary>Groupes avec leurs pages de scènes (sans les scènes, chargées par SceneRepository).</summary>
        public List<Group> GetGroups()
        {
            return Document.Groups.OrderBy(x => x.Id).Select(group => new Group
            {
                Id = group.Id,
                Key = group.Key,
                Name = group.Name,
                Leds = new List<Led>(),
                ScenePages = group.ScenePages.OrderBy(x => x.Id).Select(page => new ScenePage
                {
                    Id = page.Id,
                    Key = page.Key,
                    Name = page.Name,
                    GroupId = group.Id,
                    Scenes = new List<Scene>()
                }).ToList()
            }).ToList();
        }

        public Group GetGroupByKey(Guid key)
        {
            var group = ShowMapping.FindGroup(Document, key);
            return group == null
                ? new Group()
                : new Group
                {
                    Id = group.Id,
                    Key = group.Key,
                    Name = group.Name,
                    Leds = new List<Led>(),
                    ScenePages = new List<ScenePage>()
                };
        }

        public int InsertGroup(Group group)
        {
            var data = new GroupData
            {
                Id = Document.NewId(),
                Key = group.Key,
                Name = group.Name
            };
            Document.Groups.Add(data);
            Store.MarkChanged($"Ajouter le groupe « {group.Name} »");
            return data.Id;
        }

        public void UpdateName(Guid key, string name)
        {
            var group = ShowMapping.FindGroup(Document, key);
            if (group == null || group.Name == name) return;
            group.Name = name;
            Store.MarkChanged("Renommer un groupe");
        }

        public void DeleteGroup(Guid key)
        {
            var group = ShowMapping.FindGroup(Document, key);
            if (group == null) return;
            Document.Groups.Remove(group);
            Store.MarkChanged($"Supprimer le groupe « {group.Name} »");
        }

        public void AddLed(Guid groupKey, Guid ledKey)
        {
            var group = ShowMapping.FindGroup(Document, groupKey);
            if (group == null || group.LedKeys.Contains(ledKey)) return;
            if (!Document.Leds.Any(x => x.Key == ledKey)) return;
            group.LedKeys.Add(ledKey);
            Store.MarkChanged($"Ajouter une LED au groupe « {group.Name} »");
        }

        public List<Led> GetLedInGroup(Guid groupKey)
        {
            var group = ShowMapping.FindGroup(Document, groupKey);
            if (group == null) return new List<Led>();

            var leds = new List<Led>();
            foreach (var ledKey in group.LedKeys)
            {
                var led = Document.Leds.FirstOrDefault(x => x.Key == ledKey);
                if (led != null)
                {
                    leds.Add(new Led { Id = led.Id, Key = led.Key, Name = led.Name });
                }
            }
            return leds;
        }

        public void RemoveLedInGroup(int ledId, int groupId)
        {
            var group = ShowMapping.FindGroup(Document, groupId);
            var led = Document.Leds.FirstOrDefault(x => x.Id == ledId);
            if (group == null || led == null || !group.LedKeys.Remove(led.Key)) return;
            Store.MarkChanged($"Retirer « {led.Name} » du groupe « {group.Name} »");
        }
    }
}
