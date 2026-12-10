using HLight.Enums;
using HLight.Models;
using HLight.Models.Show;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Repositories
{
    /// <summary>
    /// Conversions entre le document de show (fichier) et les modèles utilisés par l'interface.
    /// Les repositories renvoient toujours des copies : l'interface peut modifier les valeurs
    /// en direct (faders, scènes) sans toucher au show enregistré, comme avec l'ancienne base.
    /// </summary>
    internal static class ShowMapping
    {
        public static ChannelType ParseChannelType(string value)
        {
            return Enum.TryParse(value, out ChannelType type) ? type : ChannelType.Dimmer;
        }

        public static LedType ParseLedType(string value)
        {
            return Enum.TryParse(value, out LedType type) ? type : LedType.LPC007H;
        }

        public static StoreLed ToStoreLed(FixtureData fixture, bool withChannels)
        {
            return new StoreLed
            {
                Id = fixture.Id,
                Name = fixture.Name,
                NumberChannel = fixture.ChannelCount,
                Type = ParseLedType(fixture.Type),
                Channels = withChannels
                    ? fixture.Channels.Select(x => new StoreLedChannel
                    {
                        Id = x.Id,
                        ChannelNumber = x.Number,
                        Type = ParseChannelType(x.Type),
                        StoreLedId = fixture.Id
                    }).ToList()
                    : new List<StoreLedChannel>()
            };
        }

        public static List<LedChannel> ToLedChannels(IEnumerable<ChannelValueData> channels, int ledId)
        {
            return channels.Select(x => new LedChannel
            {
                Id = x.Id,
                ChannelNumber = x.Number,
                Type = ParseChannelType(x.Type),
                Value = x.Value,
                LedId = ledId
            }).ToList();
        }

        public static List<ChannelValueData> ToChannelData(IEnumerable<LedChannel> channels)
        {
            return (channels ?? Enumerable.Empty<LedChannel>()).Select(x => new ChannelValueData
            {
                Id = x.Id,
                Number = x.ChannelNumber,
                Type = x.Type.ToString(),
                Value = x.Value
            }).ToList();
        }

        public static Scene ToScene(ShowDocument document, SceneData scene, int scenePageId)
        {
            var result = new Scene
            {
                Id = scene.Id,
                Key = scene.Key,
                Name = scene.Name,
                Order = scene.Order,
                ScenePageId = scenePageId,
                Leds = new List<Led>()
            };
            foreach (var sceneLed in scene.Leds)
            {
                // LED supprimée depuis : elle n'apparaît plus dans la scène
                var led = document.Leds.FirstOrDefault(x => x.Key == sceneLed.LedKey);
                if (led == null) continue;
                result.Leds.Add(new Led
                {
                    Id = led.Id,
                    Key = led.Key,
                    Name = led.Name,
                    Channels = ToLedChannels(sceneLed.Channels, led.Id)
                });
            }
            return result;
        }

        public static GroupData FindGroup(ShowDocument document, int groupId)
        {
            return document.Groups.FirstOrDefault(x => x.Id == groupId);
        }

        public static GroupData FindGroup(ShowDocument document, Guid groupKey)
        {
            return document.Groups.FirstOrDefault(x => x.Key == groupKey);
        }

        /// <summary>Page de scènes et son groupe, par id de page.</summary>
        public static ScenePageData FindScenePage(ShowDocument document, int scenePageId, out GroupData group)
        {
            foreach (var candidate in document.Groups)
            {
                var page = candidate.ScenePages.FirstOrDefault(x => x.Id == scenePageId);
                if (page != null)
                {
                    group = candidate;
                    return page;
                }
            }
            group = null;
            return null;
        }

        public static ScenePageData FindScenePage(ShowDocument document, Guid scenePageKey)
        {
            return document.Groups.SelectMany(x => x.ScenePages).FirstOrDefault(x => x.Key == scenePageKey);
        }
    }
}
