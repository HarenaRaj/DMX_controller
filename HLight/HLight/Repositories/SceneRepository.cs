using HLight.Context;
using HLight.Enums;
using HLight.Models;
using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Repositories
{
    public sealed class SceneRepository
    {
        private HLightContext _context;
        public SceneRepository()
        {
            _context = HLightContext.GetInstance();
        }

        private static SceneRepository _instance;

        public static SceneRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new SceneRepository();
            }
            return _instance;
        }

        public List<Scene> GetScenesByScenePageKey(Guid scenePageKey)
        {
            var command = new MySqlCommand(@"
                SELECT 
                    s.id AS SceneId, s.name AS SceneName, s.scene_page_id AS ScenePageId, s.key AS SceneKey,
                    l.id AS LedId, l.name AS LedName, l.key AS LedKey,
                    lsc.id AS LedSceneChannelId, lsc.type AS LedSceneType, lsc.channel_number AS LedSceneChannelNumber,
                        lsc.value AS LedSceneValue
                FROM `scene_page` sp
                INNER JOIN `scene` s ON sp.id = s.scene_page_id
                LEFT JOIN `led_scene` ls ON s.id = ls.scene_id
                LEFT JOIN `led` l ON ls.led_id = l.id
                LEFT JOIN `led_scene_channel` lsc ON ls.id = lsc.led_scene_id
                WHERE sp.key = @ScenePageKey;", _context.Connection);

            command.Parameters.AddWithValue("@ScenePageKey", scenePageKey);

            var reader = command.ExecuteReader();

            var scenes = new List<Scene>();

            while (reader.Read())
            {
                // Récupération ou création de la Scene
                var scene = scenes.FirstOrDefault(x => x.Id == reader.GetInt32("SceneId"));
                if (scene == null)
                {
                    scene = new Scene
                    {
                        Id = reader.GetInt32("SceneId"),
                        Name = reader.GetString("SceneName"),
                        ScenePageId = reader.GetInt32("ScenePageId"),
                        Key = Guid.Parse(reader.GetString("SceneKey")),
                        Leds = new List<Led>()
                    };
                    scenes.Add(scene);
                }

                // Ajout des LEDs à la scène
                if (!reader.IsDBNull(reader.GetOrdinal("LedId")))
                {
                    var led = scene.Leds.FirstOrDefault(x => x.Id == reader.GetInt32("LedId"));
                    if (led == null)
                    {
                        led = new Led
                        {
                            Id = reader.GetInt32("LedId"),
                            Name = reader.GetString("LedName"),
                            Key = Guid.Parse(reader.GetString("LedKey")),
                            Channels = new List<LedChannel>()
                        };
                        scene.Leds.Add(led);
                    }

                    // Ajout des LedSceneChannels au LED
                    if (!reader.IsDBNull(reader.GetOrdinal("LedSceneChannelId")))
                    {
                        var ledSceneChannel = led.Channels.FirstOrDefault(x => x.Id == reader.GetInt32("LedSceneChannelId"));
                        if (ledSceneChannel == null)
                        {
                            ledSceneChannel = new LedChannel
                            {
                                Id = reader.GetInt32("LedSceneChannelId"),
                                Type = (ChannelType)reader.GetInt32("LedSceneType"),
                                ChannelNumber = reader.GetInt32("LedSceneChannelNumber"),
                                Value = reader.GetInt32("LedSceneValue"),
                            };
                            led.Channels.Add(ledSceneChannel);
                        }
                    }
                }
            }

            reader.Close();
            return scenes;
        }

        public void InsertScene(Scene scene)
        {
            using (var connection = _context.Connection)
            {
                using (var transaction = connection.BeginTransaction())
                {
                    try
                    {
                        var insertSceneCommand = new MySqlCommand(@"
                            INSERT INTO scene 
                                (`key`, `name`, `order`, `scene_page_id`)
                            VALUES 
                                (@Key, @Name, @Order, @ScenePageId);
                            SELECT LAST_INSERT_ID();", connection, transaction);

                        insertSceneCommand.Parameters.AddWithValue("@Key", scene.Key.ToString());
                        insertSceneCommand.Parameters.AddWithValue("@Name", scene.Name);
                        insertSceneCommand.Parameters.AddWithValue("@Order", scene.Order);
                        insertSceneCommand.Parameters.AddWithValue("@ScenePageId", scene.ScenePageId);

                        var sceneId = Convert.ToInt32(insertSceneCommand.ExecuteScalar());

                        foreach (var led in scene.Leds)
                        {

                            var insertLedSceneCommand = new MySqlCommand(@"
                                INSERT INTO led_scene 
                                    (`led_id`, `scene_id`)
                                VALUES 
                                    (@LedId, @SceneId);
                                SELECT LAST_INSERT_ID();", connection, transaction);

                            insertLedSceneCommand.Parameters.AddWithValue("@SceneId", sceneId);
                            insertLedSceneCommand.Parameters.AddWithValue("@LedId", led.Id);

                            var ledSceneId = Convert.ToInt32(insertLedSceneCommand.ExecuteScalar());

                            foreach (var channel in led.Channels)
                            {

                                var insertLedSceneChannelCommand = new MySqlCommand(@"
                                INSERT INTO led_scene_channel 
                                    (`type`, `channel_number`, `value`, `led_scene_id`)
                                VALUES 
                                    (@Type, @ChannelNumber, @Value, @LedSceneId)", connection, transaction);

                                insertLedSceneChannelCommand.Parameters.AddWithValue("@Type", channel.Type);
                                insertLedSceneChannelCommand.Parameters.AddWithValue("@ChannelNumber", channel.ChannelNumber);
                                insertLedSceneChannelCommand.Parameters.AddWithValue("@Value", channel.Value);
                                insertLedSceneChannelCommand.Parameters.AddWithValue("@LedSceneId", ledSceneId);

                                insertLedSceneChannelCommand.ExecuteNonQuery();
                            }
                        }

                        transaction.Commit();
                    }
                    catch (Exception ex)
                    {
                        transaction.Rollback();
                        throw;
                    }
                }
            }
        }

        public void DeleteScene(Guid key)
        {
            using (var connection = _context.Connection)
            {
                using (var transaction = connection.BeginTransaction())
                {
                    try
                    {
                        var deleteSceneCommand = new MySqlCommand(@"
                            DELETE FROM scene WHERE `key` = @Key;", connection, transaction);

                        deleteSceneCommand.Parameters.AddWithValue("@Key", key.ToString());

                        deleteSceneCommand.ExecuteNonQuery();

                        transaction.Commit();
                    }
                    catch (Exception ex)
                    {
                        transaction.Rollback();
                        throw;
                    }
                }
            }
        }

    }
}
