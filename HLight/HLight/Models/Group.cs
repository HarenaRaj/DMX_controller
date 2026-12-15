using System;
using System.Collections.Generic;

namespace HLight.Models
{
    public class Group
    {
        public int Id { get; set; }
        public Guid Key { get; set; }
        public string Name { get; set; }
        public List<Led> Leds { get; set; }
        public List<ScenePage> ScenePages { get; set; }
        /// <summary>Taille choisie avec la poignée (0 : taille par défaut).</summary>
        public int Width { get; set; }
        public int Height { get; set; }
        /// <summary>Partie Mouvements : clé du groupe auquel elle appartient (sinon null).</summary>
        public Guid? ParentKey { get; set; }
        /// <summary>Option « Une liste par lyre » (groupe affiché seulement).</summary>
        public bool SplitMovers { get; set; }
        /// <summary>Lecture des animations des lyres avec « Une liste par lyre ».</summary>
        public HLight.Enums.LyreAnimationMode LyreMode { get; set; }
    }
}
