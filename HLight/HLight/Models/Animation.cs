using System;
using System.Collections.Generic;

namespace HLight.Models
{
    public class Animation
    {
        public int Id { get; set; }
        public Guid Key { get; set; }
        public int Order { get; set; }
        public string Name { get; set; }
        public int Speed { get; set; }
        public int Fader { get; set; }
        public List<Scene> Scenes { get; set; }
        /// <summary>Mouvement généré des lyres : <see cref="Scenes"/> sont alors calculées, pas des scènes des pages.</summary>
        public Show.MovementData Movement { get; set; }
        public int GroupId { get; set; }
        public Group Group { get; set; }
    }
}
