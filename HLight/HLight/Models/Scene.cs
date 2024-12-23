using System;
using System.Collections.Generic;

namespace HLight.Models
{
    public class Scene
    {
        public int Id { get; set; }
        public Guid Key { get; set; }
        public int Order { get; set; }
        public string Name { get; set; }
        public List<Led> Leds { get; set; }
        public int ScenePageId { get; set; }
        public ScenePage ScenePage { get; set; }
    }
}
