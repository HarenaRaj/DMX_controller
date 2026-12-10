using HLight.Models;
using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Repositories
{
    /// <summary>LED patchées dans le show.</summary>
    public sealed class LedRepository
    {
        private static LedRepository _instance;

        public static LedRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new LedRepository();
            }
            return _instance;
        }

        private static ShowStore Store => ShowStore.Current;
        private static ShowDocument Document => ShowStore.Current.Document;

        /// <summary>
        /// LED du show. Comme l'ancienne requête, toutes les LED sont renvoyées :
        /// l'application ne gère qu'un univers pour l'instant.
        /// </summary>
        public List<Led> GetLedsByUniverseId(int universeId)
        {
            return Document.Leds.Select(toLed).ToList();
        }

        public void InsertLed(Led led)
        {
            var document = Document;
            var data = new LedData
            {
                Id = document.NewId(),
                Key = led.Key,
                Name = led.Name,
                FixtureId = led.StoreLedId,
                UniverseId = led.UniverseId,
                Address = led.ChannelBegin,
                PositionX = led.PositionX,
                PositionY = led.PositionY,
                Channels = ShowMapping.ToChannelData(led.Channels)
            };
            foreach (var channel in data.Channels)
            {
                channel.Id = document.NewId();
            }
            document.Leds.Add(data);

            // L'id est renseigné sur l'objet de l'interface (l'ancienne version le laissait à 0)
            led.Id = data.Id;
            for (int i = 0; i < led.Channels.Count && i < data.Channels.Count; i++)
            {
                led.Channels[i].Id = data.Channels[i].Id;
                led.Channels[i].LedId = data.Id;
            }

            Store.MarkChanged($"Ajouter la LED « {led.Name} »");
        }

        public void UpdatePosition(Guid key, int x, int y)
        {
            var led = find(key);
            if (led == null || (led.PositionX == x && led.PositionY == y)) return;
            led.PositionX = x;
            led.PositionY = y;
            Store.MarkChanged($"Déplacer la LED « {led.Name} »");
        }

        public void UpdateChannelNumber(Guid key, int channelNumber)
        {
            var led = find(key);
            if (led == null || led.Address == channelNumber) return;
            led.Address = channelNumber;
            Store.MarkChanged($"Changer l'adresse de « {led.Name} »");
        }

        public void UpdateName(Guid key, string name)
        {
            var led = find(key);
            if (led == null || led.Name == name) return;
            led.Name = name;
            Store.MarkChanged("Renommer une LED");
        }

        /// <summary>Supprime la LED, et la retire des groupes et des scènes.</summary>
        public void DeleteLed(Guid key)
        {
            var document = Document;
            var led = find(key);
            if (led == null) return;

            document.Leds.Remove(led);
            document.MainLights?.LedKeys?.RemoveAll(x => x == key);
            foreach (var group in document.Groups)
            {
                group.LedKeys.RemoveAll(x => x == key);
                foreach (var scene in group.ScenePages.SelectMany(x => x.Scenes))
                {
                    scene.Leds.RemoveAll(x => x.LedKey == key);
                }
            }
            Store.MarkChanged($"Supprimer la LED « {led.Name} »");
        }

        public Led GetLedWithoutChannelByKey(Guid key)
        {
            var led = find(key);
            if (led == null) return new Led();
            var result = toLed(led);
            result.StoreLed = new StoreLed();
            result.Channels = new List<LedChannel>();
            return result;
        }

        private static LedData find(Guid key)
        {
            return Document.Leds.FirstOrDefault(x => x.Key == key);
        }

        private static Led toLed(LedData data)
        {
            var fixture = Document.Fixtures.FirstOrDefault(x => x.Id == data.FixtureId);
            return new Led
            {
                Id = data.Id,
                Key = data.Key,
                Name = data.Name,
                ChannelBegin = data.Address,
                StoreLedId = data.FixtureId,
                UniverseId = data.UniverseId,
                PositionX = data.PositionX,
                PositionY = data.PositionY,
                StoreLed = fixture == null
                    ? new StoreLed { Id = data.FixtureId, Name = "", NumberChannel = data.Channels.Count, Channels = new List<StoreLedChannel>() }
                    : ShowMapping.ToStoreLed(fixture, withChannels: false),
                Channels = ShowMapping.ToLedChannels(data.Channels, data.Id)
            };
        }
    }
}
