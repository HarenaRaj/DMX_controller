using HLight.Models;
using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Repositories
{
    /// <summary>Animations : suite de scènes choisies (toutes pages du groupe), avec vitesse et fondu par défaut.</summary>
    public sealed class AnimationRepository
    {
        private static AnimationRepository _instance;

        public static AnimationRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new AnimationRepository();
            }
            return _instance;
        }

        private static ShowDocument Document => ShowStore.Current.Document;

        public List<Animation> GetAnimationsByGroupId(int groupId)
        {
            var document = Document;
            var group = ShowMapping.FindGroup(document, groupId);
            if (group == null) return new List<Animation>();

            var animations = new List<Animation>();
            foreach (var data in group.Animations.OrderBy(x => x.Order).ThenBy(x => x.Id))
            {
                var animation = new Animation
                {
                    Id = data.Id,
                    Key = data.Key,
                    Name = data.Name,
                    Order = data.Order,
                    Speed = data.Speed,
                    Fader = data.Fader,
                    GroupId = group.Id,
                    Scenes = new List<Scene>()
                };
                if (data.Movement != null)
                {
                    // Mouvement généré : ses pas sont calculés (lyres du groupe à ce moment-là)
                    animation.Movement = MovementGenerator.Normalize(data.Movement);
                    animation.Scenes = MovementGenerator.BuildScenes(document, group, animation.Movement);
                    animations.Add(animation);
                    continue;
                }
                foreach (var sceneKey in data.SceneKeys)
                {
                    foreach (var page in group.ScenePages)
                    {
                        var scene = page.Scenes.FirstOrDefault(x => x.Key == sceneKey);
                        if (scene != null)
                        {
                            animation.Scenes.Add(ShowMapping.ToScene(document, scene, page.Id));
                            break;
                        }
                    }
                }
                animations.Add(animation);
            }
            return animations;
        }

        public void InsertAnimation(Animation animation)
        {
            var document = Document;
            var group = ShowMapping.FindGroup(document, animation.GroupId);
            if (group == null) return;

            var data = new AnimationData
            {
                Id = document.NewId(),
                Key = animation.Key,
                Name = animation.Name,
                Order = animation.Order,
                Speed = animation.Speed,
                Fader = animation.Fader,
                // Liens par clé : valables même pour les scènes créées dans la session
                SceneKeys = animation.Movement != null ? new List<Guid>() : (animation.Scenes ?? new List<Scene>()).Select(x => x.Key).ToList(),
                Movement = animation.Movement?.Clone()
            };
            group.Animations.Add(data);
            animation.Id = data.Id;

            ShowStore.Current.MarkChanged($"Ajouter l'animation {animation.Name} à « {group.Name} »");
        }

        /// <summary>Enregistre les pas (ordre, répétitions) et les valeurs par défaut de l'animation.</summary>
        public void UpdateAnimation(Animation animation, string description)
        {
            foreach (var group in Document.Groups)
            {
                var data = group.Animations.FirstOrDefault(x => x.Key == animation.Key);
                if (data == null) continue;
                data.Name = animation.Name;
                data.Speed = animation.Speed;
                data.Fader = animation.Fader;
                data.SceneKeys = animation.Movement != null ? new List<Guid>() : (animation.Scenes ?? new List<Scene>()).Select(x => x.Key).ToList();
                data.Movement = animation.Movement?.Clone();
                ShowStore.Current.MarkChanged(description ?? $"Modifier l'animation {animation.Name} de « {group.Name} »");
                return;
            }
        }

        /// <summary>Pas d'un mouvement généré pour les lyres actuelles de ce groupe (après un réglage).</summary>
        public List<Scene> BuildMovementScenes(int groupId, MovementData movement)
        {
            var document = Document;
            var group = ShowMapping.FindGroup(document, groupId);
            return group == null ? new List<Scene>() : MovementGenerator.BuildScenes(document, group, movement);
        }

        public void DeleteAnimation(Guid key)
        {
            foreach (var group in Document.Groups)
            {
                var animation = group.Animations.FirstOrDefault(x => x.Key == key);
                if (animation == null) continue;
                group.Animations.Remove(animation);
                ShowStore.Current.MarkChanged($"Supprimer l'animation {animation.Name} de « {group.Name} »");
                return;
            }
        }
    }
}
