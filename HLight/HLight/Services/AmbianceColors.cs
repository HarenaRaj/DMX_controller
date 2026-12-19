using HLight.Models;
using HLight.Models.Show;
using HLight.Repositories;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// Couleurs d'une ambiance, pour la repérer d'un coup d'œil : la couleur dominante de chacune
    /// de ses scènes (animations des Couleurs, ou valeurs fixes), sans doublons, dans l'ordre.
    /// </summary>
    public static class AmbianceColors
    {
        public const int MaxColors = 5;

        /// <summary>Scènes du show par clé, à passer à <see cref="Of"/> pour toutes les ambiances.</summary>
        public static Dictionary<Guid, SceneData> SceneIndex(ShowDocument document)
        {
            var index = new Dictionary<Guid, SceneData>();
            if (document?.Groups == null) return index;
            foreach (var scene in document.Groups.SelectMany(x => x.ScenePages ?? new List<ScenePageData>())
                         .SelectMany(x => x.Scenes ?? new List<SceneData>()))
            {
                if (!index.ContainsKey(scene.Key)) index.Add(scene.Key, scene);
            }
            return index;
        }

        public static List<Color> Of(GlobalAnimationData ambiance, ShowDocument document, Dictionary<Guid, SceneData> scenes)
        {
            var colors = new List<Color>();
            if (ambiance?.Groups == null || document?.Groups == null) return colors;
            foreach (var part in ambiance.Groups.SelectMany(x => x.Parts ?? new List<GlobalPartData>()))
            {
                if (part.AnimationKey != null)
                {
                    var group = document.Groups.FirstOrDefault(x => x.Key == part.PartKey);
                    var animation = group?.Animations?.FirstOrDefault(x => x.Key == part.AnimationKey.Value);
                    if (animation == null || animation.Movement != null) continue;
                    foreach (var key in animation.SceneKeys ?? new List<Guid>())
                    {
                        if (scenes.TryGetValue(key, out var scene)) add(colors, Dominant(scene.Leds));
                    }
                }
                else if (part.Leds != null)
                {
                    add(colors, Dominant(part.Leds));
                }
            }
            return colors.Take(MaxColors).ToList();
        }

        /// <summary>Couleur la plus présente parmi les LED allumées (pondérée par leur Dimmer) ; null si aucune.</summary>
        public static Color? Dominant(IEnumerable<SceneLedData> leds)
        {
            var weights = new List<KeyValuePair<Color, double>>();
            foreach (var led in leds ?? Enumerable.Empty<SceneLedData>())
            {
                var channels = (led.Channels ?? new List<ChannelValueData>())
                    .Select(x => new LedChannel { Type = ShowMapping.ParseChannelType(x.Type), Value = x.Value })
                    .ToList();
                var color = LedColors.BaseColor(channels);
                if (color == null) continue;
                var dimmer = channels.FirstOrDefault(x => x.Type == Enums.ChannelType.Dimmer);
                var weight = dimmer == null ? 1.0 : dimmer.Value / 255.0;
                var c = color.Value;
                weight *= Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0;
                if (weight <= 0.05) continue;
                var i = weights.FindIndex(x => close(x.Key, c));
                if (i < 0) weights.Add(new KeyValuePair<Color, double>(c, weight));
                else weights[i] = new KeyValuePair<Color, double>(weights[i].Key, weights[i].Value + weight);
            }
            if (weights.Count == 0) return null;
            return weights.OrderByDescending(x => x.Value).First().Key;
        }

        private static void add(List<Color> colors, Color? color)
        {
            if (color != null && !colors.Any(x => close(x, color.Value))) colors.Add(color.Value);
        }

        private static bool close(Color a, Color b)
        {
            return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 60;
        }
    }
}
