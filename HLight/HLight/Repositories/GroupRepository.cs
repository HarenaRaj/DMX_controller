using HLight.Enums;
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

        /// <summary>
        /// Groupes affichés avec leurs pages de scènes (sans les scènes, chargées par SceneRepository).
        /// Les parties Lyres n'y sont pas : voir <see cref="GetMovementGroups"/>.
        /// </summary>
        public List<Group> GetGroups()
        {
            return Document.Groups.Where(x => x.Parent == null).OrderBy(x => x.Id).Select(toGroup).ToList();
        }

        /// <summary>Parties Lyres du groupe (leurs lyres, scènes et animations), dans l'ordre des lyres.</summary>
        public List<Group> GetMovementGroups(Guid parentKey)
        {
            return MovementGroups.Parts(Document, parentKey).Select(toGroup).ToList();
        }

        /// <summary>Option « Une liste par lyre » du groupe (voir <see cref="MovementGroups.SetSplit"/>).</summary>
        public void SetSplitMovers(Guid key, bool split)
        {
            var group = ShowMapping.FindGroup(Document, key);
            if (!MovementGroups.SetSplit(Document, group, split)) return;
            Store.MarkChanged(split
                ? $"Une liste par lyre dans « {group.Name} »"
                : $"Une seule liste pour les lyres de « {group.Name} »");
        }

        /// <summary>Lecture des animations des lyres du groupe (option « Une liste par lyre »).</summary>
        public void SetLyreMode(Guid key, LyreAnimationMode mode)
        {
            var group = ShowMapping.FindGroup(Document, key);
            var value = mode == LyreAnimationMode.Independent ? null : mode.ToString();
            if (group == null || group.LyreMode == value) return;
            group.LyreMode = value;
            Store.MarkChanged($"Animations des lyres de « {group.Name} » : {mode.Name().ToLowerInvariant()}");
        }

        /// <summary>Nom actuel d'un groupe (les parties Lyres suivent le nom de leur groupe).</summary>
        public string GetName(Guid key)
        {
            return ShowMapping.FindGroup(Document, key)?.Name;
        }

        private static Group toGroup(GroupData group)
        {
            return new Group
            {
                Id = group.Id,
                Key = group.Key,
                Name = group.Name,
                Width = group.Width,
                Height = group.Height,
                ParentKey = group.Parent,
                SplitMovers = group.SplitMovers,
                LyreMode = LyreAnimationModes.Parse(group.LyreMode),
                Leds = new List<Led>(),
                ScenePages = group.ScenePages.OrderBy(x => x.Id).Select(page => new ScenePage
                {
                    Id = page.Id,
                    Key = page.Key,
                    Name = page.Name,
                    GroupId = group.Id,
                    Scenes = new List<Scene>()
                }).ToList()
            };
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
                    Width = group.Width,
                    Height = group.Height,
                    ParentKey = group.Parent,
                    SplitMovers = group.SplitMovers,
                    LyreMode = LyreAnimationModes.Parse(group.LyreMode),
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
            MovementGroups.Sync(Document, group);
            Store.MarkChanged("Renommer un groupe");
        }

        /// <summary>Taille du groupe à l'écran (0, 0 : taille par défaut).</summary>
        public void UpdateSize(Guid key, int width, int height)
        {
            var group = ShowMapping.FindGroup(Document, key);
            if (group == null || (group.Width == width && group.Height == height)) return;
            group.Width = width;
            group.Height = height;
            Store.MarkChanged($"Redimensionner le groupe « {group.Name} »");
        }

        public void DeleteGroup(Guid key)
        {
            var group = ShowMapping.FindGroup(Document, key);
            if (group == null) return;
            Document.Groups.Remove(group);
            // Sa partie Mouvements (scènes et animations des lyres) part avec lui
            Document.Groups.RemoveAll(x => x.Parent == key);
            Store.MarkChanged($"Supprimer le groupe « {group.Name} »");
        }

        public void AddLed(Guid groupKey, Guid ledKey)
        {
            var group = ShowMapping.FindGroup(Document, groupKey);
            if (group == null || group.LedKeys.Contains(ledKey)) return;
            if (!Document.Leds.Any(x => x.Key == ledKey)) return;
            group.LedKeys.Add(ledKey);
            // Une lyre entre aussi dans la partie Mouvements du groupe (créée au besoin)
            MovementGroups.Sync(Document, group);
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
            MovementGroups.Sync(Document, group);
            Store.MarkChanged($"Retirer « {led.Name} » du groupe « {group.Name} »");
        }
    }
}
