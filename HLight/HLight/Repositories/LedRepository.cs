using HLight.Enums;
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

        /// <summary>
        /// Change le modèle de la LED (mode DMX d'une lyre : standard ↔ HSI). Ses valeurs et celles
        /// de ses scènes sont converties : canaux communs repris, couleur R/V/B (+ Blanc) ↔ Teinte / Saturation.
        /// Faux si rien n'a changé. L'interface doit recréer le contrôle de la LED (nouveaux canaux).
        /// </summary>
        public bool ChangeFixture(Guid key, int fixtureId, string description)
        {
            var document = Document;
            var led = find(key);
            var fixture = document.Fixtures.FirstOrDefault(x => x.Id == fixtureId);
            if (led == null || fixture == null || led.FixtureId == fixtureId) return false;

            led.FixtureId = fixtureId;
            led.Channels = convertChannels(document, led.Channels, fixture);
            foreach (var sceneLed in document.Groups.SelectMany(x => x.ScenePages).SelectMany(x => x.Scenes)
                .SelectMany(x => x.Leds).Where(x => x.LedKey == key))
            {
                sceneLed.Channels = convertChannels(document, sceneLed.Channels, fixture, keepMissing: false);
            }
            Store.MarkChanged(description);
            return true;
        }

        /// <param name="keepMissing">Faux pour une scène : un canal qu'elle n'avait pas n'est pas ajouté
        /// (scène Couleurs ou Mouvements seulement)</param>
        private static List<ChannelValueData> convertChannels(ShowDocument document, List<ChannelValueData> old, FixtureData fixture,
            bool keepMissing = true)
        {
            int? valueOf(string type) => old.FirstOrDefault(x => x.Type == type)?.Value;
            var color = LedColors.BaseColor(ShowMapping.ToLedChannels(old, 0));
            var hue = 0;
            var saturation = 0;
            if (color.HasValue) LedColors.ToHueSaturation(color.Value, out hue, out saturation);

            var result = new List<ChannelValueData>();
            foreach (var channel in fixture.Channels.OrderBy(x => x.Number))
            {
                var type = ShowMapping.ParseChannelType(channel.Type);
                var value = valueOf(channel.Type);
                if (value == null && color.HasValue)
                {
                    switch (type)
                    {
                        case ChannelType.Hue: value = hue; break;
                        case ChannelType.Saturation: value = saturation; break;
                        case ChannelType.Red: value = color.Value.R; break;
                        case ChannelType.Green: value = color.Value.G; break;
                        case ChannelType.Blue: value = color.Value.B; break;
                    }
                }
                if (value == null && !keepMissing) continue;
                result.Add(new ChannelValueData
                {
                    Id = document.NewId(),
                    Number = channel.Number,
                    Type = channel.Type,
                    Value = value ?? 0
                });
            }
            return result;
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
