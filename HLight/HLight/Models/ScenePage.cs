using System;
using System.Collections.Generic;

namespace HLight.Models
{
    public class ScenePage
    {
        public int Id { get; set; }
        public Guid Key { get; set; }
        public string Name { get; set; }
        public List<Scene> Scenes { get; set; }
        public int GroupId { get; set; }
        public Group Group { get; set; }
    }
}
