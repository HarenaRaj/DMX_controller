using HLight.Context;
using HLight.Enums;
using HLight.Models.Show;
using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// Import unique des données de l'ancienne base MySQL (hLightDb) dans un show.
    /// Lecture seule : la base n'est pas modifiée. Nécessite Database.config (voir Database.example.config).
    /// </summary>
    public static class MySqlImporter
    {
        public static bool IsAvailable => HLightContext.IsConfigured;

        public static ShowDocument Import()
        {
            var document = new ShowDocument();
            using (var context = new HLightContext())
            {
                var connection = context.Connection;
                readUniverses(connection, document);
                readFixtures(connection, document);
                readLeds(connection, document);
                readGroups(connection, document);
                readScenes(connection, document);
                readAnimations(connection, document);
            }

            // Base sans univers ni projecteurs : on reprend ceux d'un show neuf
            var defaults = ShowStore.CreateDefaultDocument();
            if (document.Universes.Count == 0) document.Universes.AddRange(defaults.Universes);
            if (document.Fixtures.Count == 0) document.Fixtures.AddRange(defaults.Fixtures);

            document.Normalize();
            return document;
        }

        private static void readUniverses(MySqlConnection connection, ShowDocument document)
        {
            using (var reader = new MySqlCommand("SELECT id, name FROM universe ORDER BY id", connection).ExecuteReader())
            {
                while (reader.Read())
                {
                    document.Universes.Add(new UniverseData { Id = reader.GetInt32("id"), Name = text(reader, "name") });
                }
            }
        }

        private static void readFixtures(MySqlConnection connection, ShowDocument document)
        {
            var command = new MySqlCommand(@"
                SELECT sl.id AS LedId, sl.name, sl.number_channel, sl.type AS LedType,
                       slc.id AS ChannelId, slc.channel_number, slc.type AS ChannelType
                FROM store_led sl
                LEFT JOIN store_led_channel slc ON sl.id = slc.store_led_id
                ORDER BY sl.id, slc.channel_number", connection);
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    var id = reader.GetInt32("LedId");
                    var fixture = document.Fixtures.FirstOrDefault(x => x.Id == id);
                    if (fixture == null)
                    {
                        fixture = new FixtureData
                        {
                            Id = id,
                            Name = text(reader, "name"),
                            ChannelCount = reader.GetInt32("number_channel"),
                            Type = ((LedType)reader.GetInt32("LedType")).ToString()
                        };
                        document.Fixtures.Add(fixture);
                    }
                    if (!isNull(reader, "ChannelId"))
                    {
                        fixture.Channels.Add(new FixtureChannelData
                        {
                            Id = reader.GetInt32("ChannelId"),
                            Number = reader.GetInt32("channel_number"),
                            Type = ((ChannelType)reader.GetInt32("ChannelType")).ToString()
                        });
                    }
                }
            }
        }

        private static void readLeds(MySqlConnection connection, ShowDocument document)
        {
            var command = new MySqlCommand(@"
                SELECT l.id AS LedId, l.key, l.name, l.channel_begin, l.store_led_id, l.universe_id, l.position_x, l.position_y,
                       lc.id AS ChannelId, lc.channel_number, lc.type AS ChannelType, lc.value
                FROM led l
                LEFT JOIN led_channel lc ON l.id = lc.led_id
                ORDER BY l.id, lc.channel_number", connection);
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    var id = reader.GetInt32("LedId");
                    var led = document.Leds.FirstOrDefault(x => x.Id == id);
                    if (led == null)
                    {
                        led = new LedData
                        {
                            Id = id,
                            Key = Guid.Parse(reader.GetString("key")),
                            Name = text(reader, "name"),
                            Address = reader.GetInt32("channel_begin"),
                            FixtureId = reader.GetInt32("store_led_id"),
                            UniverseId = reader.GetInt32("universe_id"),
                            PositionX = reader.GetInt32("position_x"),
                            PositionY = reader.GetInt32("position_y")
                        };
                        document.Leds.Add(led);
                    }
                    if (!isNull(reader, "ChannelId"))
                    {
                        led.Channels.Add(new ChannelValueData
                        {
                            Id = reader.GetInt32("ChannelId"),
                            Number = reader.GetInt32("channel_number"),
                            Type = ((ChannelType)reader.GetInt32("ChannelType")).ToString(),
                            Value = reader.GetInt32("value")
                        });
                    }
                }
            }
        }

        private static void readGroups(MySqlConnection connection, ShowDocument document)
        {
            using (var reader = new MySqlCommand("SELECT id, `key`, name FROM `group` ORDER BY id", connection).ExecuteReader())
            {
                while (reader.Read())
                {
                    document.Groups.Add(new GroupData
                    {
                        Id = reader.GetInt32("id"),
                        Key = Guid.Parse(reader.GetString("key")),
                        Name = text(reader, "name")
                    });
                }
            }

            var membership = new MySqlCommand(@"
                SELECT lg.group_id, l.key AS LedKey
                FROM led_group lg
                JOIN led l ON l.id = lg.led_id
                ORDER BY lg.group_id, l.id", connection);
            using (var reader = membership.ExecuteReader())
            {
                while (reader.Read())
                {
                    var group = document.Groups.FirstOrDefault(x => x.Id == reader.GetInt32("group_id"));
                    var ledKey = Guid.Parse(reader.GetString("LedKey"));
                    if (group != null && !group.LedKeys.Contains(ledKey)) group.LedKeys.Add(ledKey);
                }
            }

            using (var reader = new MySqlCommand("SELECT id, `key`, name, group_id FROM scene_page ORDER BY id", connection).ExecuteReader())
            {
                while (reader.Read())
                {
                    var group = document.Groups.FirstOrDefault(x => x.Id == reader.GetInt32("group_id"));
                    group?.ScenePages.Add(new ScenePageData
                    {
                        Id = reader.GetInt32("id"),
                        Key = Guid.Parse(reader.GetString("key")),
                        Name = text(reader, "name")
                    });
                }
            }
        }

        private static void readScenes(MySqlConnection connection, ShowDocument document)
        {
            var pages = document.Groups.SelectMany(x => x.ScenePages).ToDictionary(x => x.Id);
            var scenes = new Dictionary<int, SceneData>();

            var command = new MySqlCommand(@"
                SELECT s.id AS SceneId, s.name AS SceneName, s.`order` AS SceneOrder, s.scene_page_id AS ScenePageId, s.key AS SceneKey,
                       ls.id AS LedSceneId, l.key AS LedKey,
                       lsc.id AS ChannelId, lsc.type AS ChannelType, lsc.channel_number AS ChannelNumber, lsc.value AS ChannelValue
                FROM scene s
                LEFT JOIN led_scene ls ON s.id = ls.scene_id
                LEFT JOIN led l ON ls.led_id = l.id
                LEFT JOIN led_scene_channel lsc ON ls.id = lsc.led_scene_id
                ORDER BY s.`order`, s.id, ls.id, lsc.channel_number", connection);
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (!pages.TryGetValue(reader.GetInt32("ScenePageId"), out var page)) continue;

                    var sceneId = reader.GetInt32("SceneId");
                    if (!scenes.TryGetValue(sceneId, out var scene))
                    {
                        scene = new SceneData
                        {
                            Id = sceneId,
                            Key = Guid.Parse(reader.GetString("SceneKey")),
                            Name = text(reader, "SceneName"),
                            Order = isNull(reader, "SceneOrder") ? 0 : reader.GetInt32("SceneOrder")
                        };
                        scenes.Add(sceneId, scene);
                        page.Scenes.Add(scene);
                    }

                    // LED supprimée (ou mal liée par l'ancienne version) : ignorée
                    if (isNull(reader, "LedKey")) continue;
                    var ledKey = Guid.Parse(reader.GetString("LedKey"));
                    var sceneLed = scene.Leds.FirstOrDefault(x => x.LedKey == ledKey);
                    if (sceneLed == null)
                    {
                        sceneLed = new SceneLedData { LedKey = ledKey };
                        scene.Leds.Add(sceneLed);
                    }
                    if (!isNull(reader, "ChannelId"))
                    {
                        var type = ((ChannelType)reader.GetInt32("ChannelType")).ToString();
                        if (sceneLed.Channels.All(x => x.Type != type))
                        {
                            sceneLed.Channels.Add(new ChannelValueData
                            {
                                Number = reader.GetInt32("ChannelNumber"),
                                Type = type,
                                Value = reader.GetInt32("ChannelValue")
                            });
                        }
                    }
                }
            }
        }

        private static void readAnimations(MySqlConnection connection, ShowDocument document)
        {
            var animations = new Dictionary<int, AnimationData>();
            var command = new MySqlCommand("SELECT id, `key`, name, `order`, speed, fader, group_id FROM animation ORDER BY id", connection);
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    var group = document.Groups.FirstOrDefault(x => x.Id == reader.GetInt32("group_id"));
                    if (group == null) continue;
                    var animation = new AnimationData
                    {
                        Id = reader.GetInt32("id"),
                        Key = Guid.Parse(reader.GetString("key")),
                        Name = text(reader, "name"),
                        Order = isNull(reader, "order") ? 0 : reader.GetInt32("order"),
                        Speed = reader.GetInt32("speed"),
                        Fader = reader.GetInt32("fader")
                    };
                    animations.Add(animation.Id, animation);
                    group.Animations.Add(animation);
                }
            }

            var links = new MySqlCommand(@"
                SELECT sa.animation_id, s.key AS SceneKey
                FROM scene_animation sa
                JOIN scene s ON s.id = sa.scene_id
                ORDER BY sa.animation_id, s.`order`, s.id", connection);
            using (var reader = links.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (animations.TryGetValue(reader.GetInt32("animation_id"), out var animation))
                    {
                        animation.SceneKeys.Add(Guid.Parse(reader.GetString("SceneKey")));
                    }
                }
            }
        }

        private static bool isNull(MySqlDataReader reader, string column)
        {
            return reader.IsDBNull(reader.GetOrdinal(column));
        }

        private static string text(MySqlDataReader reader, string column)
        {
            return isNull(reader, column) ? "" : reader.GetString(column);
        }
    }
}
