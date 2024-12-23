using HLight.Context;
using HLight.Enums;
using HLight.Models;
using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Repositories
{
    public sealed class AnimationRepository
    {
        private HLightContext _context;
        public AnimationRepository()
        {
            _context = HLightContext.GetInstance();
        }

        private static AnimationRepository _instance;

        public static AnimationRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new AnimationRepository();
            }
            return _instance;
        }

        public List<Animation> GetAnimationsByGroupId(int groupId)
        {
            var command = new MySqlCommand(@"
                SELECT 
                    a.id AS AnimationId, a.name AS AnimationName, a.key AS AnimationKey, a.fader AS Fader, 
                        a.speed AS Speed, a.order,
                    s.id AS SceneId, s.name AS SceneName, s.key AS SceneKey,
                    l.id AS LedId, l.name AS LedName, l.key AS LedKey,
                    lsc.id AS LedSceneChannelId, lsc.type AS LedSceneType, lsc.channel_number AS LedSceneChannelNumber,
                    lsc.value AS LedSceneValue
                FROM `animation` a
                INNER JOIN `scene_animation` sa ON a.id = sa.animation_id
                INNER JOIN `scene` s ON sa.scene_id = s.id
                LEFT JOIN `led_scene` ls ON s.id = ls.scene_id
                LEFT JOIN `led` l ON ls.led_id = l.id
                LEFT JOIN `led_scene_channel` lsc ON ls.id = lsc.led_scene_id
                WHERE a.group_id = @GroupId;", _context.Connection);

            command.Parameters.AddWithValue("@GroupId", groupId);

            var reader = command.ExecuteReader();

            var animations = new List<Animation>();

            while (reader.Read())
            {
                // Récupération ou création de l'Animation
                var animation = animations.FirstOrDefault(x => x.Id == reader.GetInt32("AnimationId"));
                if (animation == null)
                {
                    animation = new Animation
                    {
                        Id = reader.GetInt32("AnimationId"),
                        Name = reader.GetString("AnimationName"),
                        Key = Guid.Parse(reader.GetString("AnimationKey")), 
                        Fader = reader.GetInt32("Fader"),
                        Speed = reader.GetInt32("Speed"),
                        Order = reader.GetInt32("Order"),
                        Scenes = new List<Scene>()
                    };
                    animations.Add(animation);
                }

                // Récupération ou création de la Scene
                if (!reader.IsDBNull(reader.GetOrdinal("SceneId")))
                {
                    var scene = animation.Scenes.FirstOrDefault(x => x.Id == reader.GetInt32("SceneId"));
                    if (scene == null)
                    {
                        scene = new Scene
                        {
                            Id = reader.GetInt32("SceneId"),
                            Name = reader.GetString("SceneName"),
                            Key = Guid.Parse(reader.GetString("SceneKey")),
                            Leds = new List<Led>()
                        };
                        animation.Scenes.Add(scene);
                    }

                    // Récupération ou création de la Led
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
                                    Value = reader.GetInt32("LedSceneValue")
                                };
                                led.Channels.Add(ledSceneChannel);
                            }
                        }
                    }
                }
            }

            reader.Close();
            return animations;
        }

        public void InsertAnimation(Animation animation)
        {
            using (var connection = _context.Connection)
            {
                using (var transaction = connection.BeginTransaction())
                {
                    try
                    {
                        var insertLedCommand = new MySqlCommand(@"
                            INSERT INTO animation 
                                (`key`, `name`, `order`, `speed`, `fader`, `group_id`)
                            VALUES 
                                (@Key, @Name, @Order, @Speed, @Fader, @GroupId);
                            SELECT LAST_INSERT_ID();", connection, transaction);

                        insertLedCommand.Parameters.AddWithValue("@Key", animation.Key.ToString());
                        insertLedCommand.Parameters.AddWithValue("@Name", animation.Name);
                        insertLedCommand.Parameters.AddWithValue("@Order", animation.Order);
                        insertLedCommand.Parameters.AddWithValue("@Speed", animation.Speed);
                        insertLedCommand.Parameters.AddWithValue("@Fader", animation.Fader);
                        insertLedCommand.Parameters.AddWithValue("@GroupId", animation.GroupId);

                        var animationId = Convert.ToInt32(insertLedCommand.ExecuteScalar());
                        foreach (var scene in animation.Scenes)
                        {
                            var insertChannelCommand = new MySqlCommand(@"
                                INSERT INTO scene_animation 
                                    (`scene_id`, `animation_id`)
                                VALUES 
                                    (@SceneId, @AnimationId)", connection, transaction);

                            insertChannelCommand.Parameters.AddWithValue("@SceneId", scene.Id);
                            insertChannelCommand.Parameters.AddWithValue("@AnimationId", animationId);

                            insertChannelCommand.ExecuteNonQuery();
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

        public void DeleteLed(Guid key)
        {
            using (var connection = _context.Connection)
            {
                using (var transaction = connection.BeginTransaction())
                {
                    try
                    {
                        var updateLedCommand = new MySqlCommand(@"
                            DELETE FROM led WHERE `key` = @Key;", connection, transaction);

                        updateLedCommand.Parameters.AddWithValue("@Key", key.ToString());

                        updateLedCommand.ExecuteNonQuery();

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

        public Led GetLedWithoutChannelByKey(Guid key)
        {
            var command = new MySqlCommand(@"
                SELECT * FROM led where `key` = @Key", _context.Connection);

            command.Parameters.AddWithValue("@Key", key.ToString());

            var reader = command.ExecuteReader();
            var led = new Led();

            while (reader.Read())
            {
                led = new Led
                {
                    Id = reader.GetInt32("id"),
                    Key = Guid.Parse(reader.GetString("key")),
                    Name = reader.GetString("name"),
                    ChannelBegin = reader.GetInt32("channel_begin"),
                    StoreLedId = reader.GetInt32("store_led_id"),
                    UniverseId = reader.GetInt32("universe_id"),
                    PositionX = reader.GetInt32("position_x"),
                    PositionY = reader.GetInt32("position_y"),
                    StoreLed = new StoreLed(),
                    Channels = new List<LedChannel>()
                };
            }
            reader.Close();
            return led;
        }
    }
}
