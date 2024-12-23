using HLight.Context;
using HLight.Enums;
using HLight.Models;
using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace HLight.Repositories
{
    public sealed class ScenePageRepository
    {
        private HLightContext _context;
        public ScenePageRepository()
        {
            _context = HLightContext.GetInstance();
        }

        private static ScenePageRepository _instance;

        public static ScenePageRepository GetInstance()
        {
            if (_instance == null)
            {
                _instance = new ScenePageRepository();
            }
            return _instance;
        }

        public List<Led> GetLeds()
        {
            var command = new MySqlCommand(@"
                SELECT 
                    l.id AS LedId, l.name, l.number_channel, l.type AS LedType, l.value
                    lc.id AS ChannelId, lc.channel_number, lc.type AS ChannelType, lc.led_id
                FROM led l
                LEFT JOIN led_channel lc ON l.id = lc.led_id", _context.Connection);

            var reader = command.ExecuteReader();
            var leds = new List<Led>();

            while (reader.Read())
            {
                var led = leds.FirstOrDefault(x => x.Id == reader.GetInt32("LedId"));
                if (led == null)
                {
                    led = new Led
                    {
                        Id = reader.GetInt32("LedId"),
                        Name = reader.GetString("name"),
                        Channels = new List<LedChannel>()
                    };
                    leds.Add(led);
                }

                if (!reader.IsDBNull(reader.GetOrdinal("ChannelId")))
                {
                    var ledChannel = new LedChannel
                    {
                        Id = reader.GetInt32("ChannelId"),
                        ChannelNumber = reader.GetInt32("channel_number"),
                        Type = (ChannelType)reader.GetInt32("ChannelType"),
                        LedId = reader.GetInt32("store_led_id"),
                    };
                    led.Channels.Add(ledChannel);
                }
            }
            reader.Close();
            return leds;
        }

        public int InsertScenePage(ScenePage scenePage)
        {
            using (var connection = _context.Connection)
            {
                using (var transaction = connection.BeginTransaction())
                {
                    try
                    {
                        var insertSceneCommand = new MySqlCommand(@"
                            INSERT INTO scene_page 
                                (`key`, `name`, `group_id`)
                            VALUES 
                                (@Key, @Name, @GroupId);
                            SELECT LAST_INSERT_ID();", connection, transaction);

                        insertSceneCommand.Parameters.AddWithValue("@Key", scenePage.Key.ToString());
                        insertSceneCommand.Parameters.AddWithValue("@Name", scenePage.Name);
                        insertSceneCommand.Parameters.AddWithValue("@GroupId", scenePage.GroupId);

                        var scenePageId = Convert.ToInt32(insertSceneCommand.ExecuteScalar());

                        transaction.Commit();

                        return scenePageId;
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
