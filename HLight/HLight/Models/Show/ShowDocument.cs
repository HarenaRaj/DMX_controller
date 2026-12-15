using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace HLight.Models.Show
{
    /// <summary>
    /// Contenu d'un fichier de show (.hlight, JSON) : bibliothèque de projecteurs, LED patchées,
    /// groupes avec leurs pages de scènes, scènes et animations.
    /// Les liens entre objets se font par clé (Guid) : ils restent valables d'un fichier à l'autre.
    /// Les types (canaux, projecteurs) sont écrits en texte pour que le fichier reste lisible
    /// et ne dépende pas de la numérotation des enums.
    /// </summary>
    [DataContract]
    public sealed class ShowDocument
    {
        public const string FormatName = "HLight show";
        public const int CurrentFormatVersion = 1;

        [DataMember(Name = "format", Order = 0)] public string Format { get; set; } = FormatName;
        [DataMember(Name = "formatVersion", Order = 1)] public int FormatVersion { get; set; } = CurrentFormatVersion;
        /// <summary>Prochain identifiant numérique libre (les id servent seulement en mémoire, les liens utilisent les clés).</summary>
        [DataMember(Name = "nextId", Order = 2)] public int NextId { get; set; } = 1;
        [DataMember(Name = "universes", Order = 3)] public List<UniverseData> Universes { get; set; } = new List<UniverseData>();
        [DataMember(Name = "fixtures", Order = 4)] public List<FixtureData> Fixtures { get; set; } = new List<FixtureData>();
        [DataMember(Name = "leds", Order = 5)] public List<LedData> Leds { get; set; } = new List<LedData>();
        [DataMember(Name = "groups", Order = 6)] public List<GroupData> Groups { get; set; } = new List<GroupData>();
        /// <summary>
        /// LED « lumière principale » (éclairage de base blanc froid / blanc chaud / éteint).
        /// Absent des fichiers écrits avant cette fonction : créé par <see cref="Normalize"/>.
        /// </summary>
        [DataMember(Name = "mainLights", Order = 7, IsRequired = false)] public MainLightsData MainLights { get; set; } = new MainLightsData();
        /// <summary>
        /// Animations globales : un bouton rappelle d'un coup l'état de tous les groupes (animations, vitesse,
        /// fondu, mode des lyres, couleurs fixes) et les deux tempos.
        /// </summary>
        [DataMember(Name = "globalAnimations", Order = 8, IsRequired = false)] public List<GlobalAnimationData> GlobalAnimations { get; set; } = new List<GlobalAnimationData>();

        public int NewId()
        {
            return NextId++;
        }

        /// <summary>
        /// Après lecture d'un fichier : le désérialiseur ne lance pas les constructeurs,
        /// les listes absentes du JSON valent null. Recale aussi <see cref="NextId"/>.
        /// </summary>
        public void Normalize()
        {
            Universes = Universes ?? new List<UniverseData>();
            Fixtures = Fixtures ?? new List<FixtureData>();
            Leds = Leds ?? new List<LedData>();
            Groups = Groups ?? new List<GroupData>();
            MainLights = MainLights ?? new MainLightsData();
            GlobalAnimations = GlobalAnimations ?? new List<GlobalAnimationData>();
            foreach (var global in GlobalAnimations)
            {
                global.Groups = global.Groups ?? new List<GlobalGroupData>();
                foreach (var group in global.Groups)
                {
                    group.Parts = group.Parts ?? new List<GlobalPartData>();
                    foreach (var part in group.Parts.Where(x => x.Leds != null))
                    {
                        foreach (var led in part.Leds) led.Channels = led.Channels ?? new List<ChannelValueData>();
                    }
                }
            }
            MainLights.LedKeys = MainLights.LedKeys ?? new List<Guid>();
            MainLights.Cool = MainLights.Cool ?? RgbData.DefaultCool();
            MainLights.Warm = MainLights.Warm ?? RgbData.DefaultWarm();
            // Une clé dont la LED n'existe plus (fichier modifié à la main) est ignorée.
            var ledKeys = new HashSet<Guid>(Leds.Select(x => x.Key));
            MainLights.LedKeys = MainLights.LedKeys.Where(ledKeys.Contains).Distinct().ToList();

            foreach (var fixture in Fixtures)
            {
                fixture.Channels = fixture.Channels ?? new List<FixtureChannelData>();
            }
            foreach (var led in Leds)
            {
                led.Channels = led.Channels ?? new List<ChannelValueData>();
            }
            foreach (var group in Groups)
            {
                group.LedKeys = group.LedKeys ?? new List<Guid>();
                group.ScenePages = group.ScenePages ?? new List<ScenePageData>();
                group.Animations = group.Animations ?? new List<AnimationData>();
                foreach (var page in group.ScenePages)
                {
                    page.Scenes = page.Scenes ?? new List<SceneData>();
                    foreach (var scene in page.Scenes)
                    {
                        scene.Leds = scene.Leds ?? new List<SceneLedData>();
                        foreach (var sceneLed in scene.Leds)
                        {
                            sceneLed.Channels = sceneLed.Channels ?? new List<ChannelValueData>();
                        }
                    }
                }
                foreach (var animation in group.Animations)
                {
                    animation.SceneKeys = animation.SceneKeys ?? new List<Guid>();
                }
            }

            var maxId = AllIds().DefaultIfEmpty(0).Max();
            if (NextId <= maxId) NextId = maxId + 1;
        }

        private IEnumerable<int> AllIds()
        {
            foreach (var universe in Universes) yield return universe.Id;
            foreach (var fixture in Fixtures) yield return fixture.Id;
            foreach (var led in Leds) yield return led.Id;
            foreach (var group in Groups)
            {
                yield return group.Id;
                foreach (var page in group.ScenePages)
                {
                    yield return page.Id;
                    foreach (var scene in page.Scenes) yield return scene.Id;
                }
                foreach (var animation in group.Animations) yield return animation.Id;
            }
        }
    }

    [DataContract]
    public sealed class UniverseData
    {
        [DataMember(Name = "id", Order = 0)] public int Id { get; set; }
        [DataMember(Name = "name", Order = 1)] public string Name { get; set; }
    }

    /// <summary>Modèle de projecteur de la bibliothèque (ex. « Par Led LPC007H », 7 canaux).</summary>
    [DataContract]
    public sealed class FixtureData
    {
        [DataMember(Name = "id", Order = 0)] public int Id { get; set; }
        [DataMember(Name = "name", Order = 1)] public string Name { get; set; }
        [DataMember(Name = "type", Order = 2)] public string Type { get; set; }
        [DataMember(Name = "channelCount", Order = 3)] public int ChannelCount { get; set; }
        [DataMember(Name = "channels", Order = 4)] public List<FixtureChannelData> Channels { get; set; } = new List<FixtureChannelData>();
    }

    [DataContract]
    public sealed class FixtureChannelData
    {
        [DataMember(Name = "id", Order = 0)] public int Id { get; set; }
        [DataMember(Name = "number", Order = 1)] public int Number { get; set; }
        [DataMember(Name = "type", Order = 2)] public string Type { get; set; }
    }

    /// <summary>LED patchée dans un univers : adresse DMX, position à l'écran, valeurs enregistrées.</summary>
    [DataContract]
    public sealed class LedData
    {
        [DataMember(Name = "id", Order = 0)] public int Id { get; set; }
        [DataMember(Name = "key", Order = 1)] public Guid Key { get; set; }
        [DataMember(Name = "name", Order = 2)] public string Name { get; set; }
        [DataMember(Name = "fixtureId", Order = 3)] public int FixtureId { get; set; }
        [DataMember(Name = "universeId", Order = 4)] public int UniverseId { get; set; }
        [DataMember(Name = "address", Order = 5)] public int Address { get; set; }
        [DataMember(Name = "x", Order = 6)] public int PositionX { get; set; }
        [DataMember(Name = "y", Order = 7)] public int PositionY { get; set; }
        [DataMember(Name = "channels", Order = 8)] public List<ChannelValueData> Channels { get; set; } = new List<ChannelValueData>();
    }

    [DataContract]
    public sealed class ChannelValueData
    {
        [DataMember(Name = "id", Order = 0, EmitDefaultValue = false)] public int Id { get; set; }
        [DataMember(Name = "number", Order = 1)] public int Number { get; set; }
        [DataMember(Name = "type", Order = 2)] public string Type { get; set; }
        [DataMember(Name = "value", Order = 3)] public int Value { get; set; }
    }

    [DataContract]
    public sealed class GroupData
    {
        [DataMember(Name = "id", Order = 0)] public int Id { get; set; }
        [DataMember(Name = "key", Order = 1)] public Guid Key { get; set; }
        [DataMember(Name = "name", Order = 2)] public string Name { get; set; }
        [DataMember(Name = "leds", Order = 3)] public List<Guid> LedKeys { get; set; } = new List<Guid>();
        [DataMember(Name = "scenePages", Order = 4)] public List<ScenePageData> ScenePages { get; set; } = new List<ScenePageData>();
        [DataMember(Name = "animations", Order = 5)] public List<AnimationData> Animations { get; set; } = new List<AnimationData>();
        /// <summary>Taille du groupe à l'écran, absente tant qu'il garde sa taille par défaut.</summary>
        [DataMember(Name = "width", Order = 6, IsRequired = false, EmitDefaultValue = false)] public int Width { get; set; }
        [DataMember(Name = "height", Order = 7, IsRequired = false, EmitDefaultValue = false)] public int Height { get; set; }
        /// <summary>Partie Mouvements d'un groupe : clé du groupe (absent pour un groupe affiché).</summary>
        [DataMember(Name = "parent", Order = 8, IsRequired = false, EmitDefaultValue = false)] public Guid? Parent { get; set; }
        /// <summary>Option « Une liste par lyre » : une partie Lyres par lyre (sinon une pour toutes).</summary>
        [DataMember(Name = "splitMovers", Order = 9, IsRequired = false, EmitDefaultValue = false)] public bool SplitMovers { get; set; }
        /// <summary>Lecture des animations des lyres (LyreAnimationMode), absente : indépendantes.</summary>
        [DataMember(Name = "lyreMode", Order = 10, IsRequired = false, EmitDefaultValue = false)] public string LyreMode { get; set; }
    }

    /// <summary>Page de scènes d'un groupe (onglets Bank1 à Bank8).</summary>
    [DataContract]
    public sealed class ScenePageData
    {
        [DataMember(Name = "id", Order = 0)] public int Id { get; set; }
        [DataMember(Name = "key", Order = 1)] public Guid Key { get; set; }
        [DataMember(Name = "name", Order = 2)] public string Name { get; set; }
        [DataMember(Name = "scenes", Order = 3)] public List<SceneData> Scenes { get; set; } = new List<SceneData>();
    }

    [DataContract]
    public sealed class SceneData
    {
        [DataMember(Name = "id", Order = 0)] public int Id { get; set; }
        [DataMember(Name = "key", Order = 1)] public Guid Key { get; set; }
        [DataMember(Name = "name", Order = 2)] public string Name { get; set; }
        [DataMember(Name = "order", Order = 3)] public int Order { get; set; }
        [DataMember(Name = "leds", Order = 4)] public List<SceneLedData> Leds { get; set; } = new List<SceneLedData>();
    }

    /// <summary>Valeurs d'une LED dans une scène.</summary>
    [DataContract]
    public sealed class SceneLedData
    {
        [DataMember(Name = "led", Order = 0)] public Guid LedKey { get; set; }
        [DataMember(Name = "channels", Order = 1)] public List<ChannelValueData> Channels { get; set; } = new List<ChannelValueData>();
    }

    [DataContract]
    public sealed class AnimationData
    {
        [DataMember(Name = "id", Order = 0)] public int Id { get; set; }
        [DataMember(Name = "key", Order = 1)] public Guid Key { get; set; }
        [DataMember(Name = "name", Order = 2)] public string Name { get; set; }
        [DataMember(Name = "order", Order = 3)] public int Order { get; set; }
        [DataMember(Name = "speed", Order = 4)] public int Speed { get; set; }
        [DataMember(Name = "fader", Order = 5)] public int Fader { get; set; }
        [DataMember(Name = "scenes", Order = 6)] public List<Guid> SceneKeys { get; set; } = new List<Guid>();
    }

    /// <summary>Animation globale : un bouton nommé qui rappelle tout le show d'un coup.</summary>
    [DataContract]
    public sealed class GlobalAnimationData
    {
        [DataMember(Name = "key", Order = 0)] public Guid Key { get; set; }
        [DataMember(Name = "name", Order = 1)] public string Name { get; set; }
        [DataMember(Name = "colorsTempo", Order = 2, IsRequired = false, EmitDefaultValue = false)] public TempoData ColorsTempo { get; set; }
        [DataMember(Name = "lyresTempo", Order = 3, IsRequired = false, EmitDefaultValue = false)] public TempoData LyresTempo { get; set; }
        [DataMember(Name = "groups", Order = 4)] public List<GlobalGroupData> Groups { get; set; } = new List<GlobalGroupData>();
    }

    /// <summary>Tempo d'une horloge (Couleurs ou Lyres) : BPM (0 = aucun), division du pas, synchro.</summary>
    [DataContract]
    public sealed class TempoData
    {
        [DataMember(Name = "bpm", Order = 0)] public double Bpm { get; set; }
        [DataMember(Name = "division", Order = 1)] public double Division { get; set; } = 1;
        [DataMember(Name = "synced", Order = 2)] public bool Synced { get; set; }
    }

    /// <summary>État d'un groupe dans une animation globale : mode des lyres et chacune de ses parties.</summary>
    [DataContract]
    public sealed class GlobalGroupData
    {
        [DataMember(Name = "group", Order = 0)] public Guid GroupKey { get; set; }
        /// <summary>Lecture des animations des lyres (LyreAnimationMode), absente : indépendantes.</summary>
        [DataMember(Name = "lyreMode", Order = 1, IsRequired = false, EmitDefaultValue = false)] public string LyreMode { get; set; }
        [DataMember(Name = "parts", Order = 2)] public List<GlobalPartData> Parts { get; set; } = new List<GlobalPartData>();
    }

    /// <summary>
    /// Partie d'un groupe (Couleurs = le groupe, ou une partie Lyres) : son animation avec sa vitesse, son
    /// fondu et le suivi du tempo ; sans animation, les valeurs fixes de ses LED.
    /// </summary>
    [DataContract]
    public sealed class GlobalPartData
    {
        [DataMember(Name = "part", Order = 0)] public Guid PartKey { get; set; }
        [DataMember(Name = "animation", Order = 1, IsRequired = false, EmitDefaultValue = false)] public Guid? AnimationKey { get; set; }
        [DataMember(Name = "speed", Order = 2, IsRequired = false, EmitDefaultValue = false)] public int Speed { get; set; }
        [DataMember(Name = "fader", Order = 3, IsRequired = false, EmitDefaultValue = false)] public int Fader { get; set; }
        [DataMember(Name = "followsTempo", Order = 4, IsRequired = false, EmitDefaultValue = false)] public bool FollowsTempo { get; set; }
        [DataMember(Name = "leds", Order = 5, IsRequired = false, EmitDefaultValue = false)] public List<SceneLedData> Leds { get; set; }
    }

    /// <summary>Lumière principale : LED concernées et teintes des deux blancs.</summary>
    [DataContract]
    public sealed class MainLightsData
    {
        [DataMember(Name = "leds", Order = 0)] public List<Guid> LedKeys { get; set; } = new List<Guid>();
        [DataMember(Name = "cool", Order = 1)] public RgbData Cool { get; set; } = RgbData.DefaultCool();
        [DataMember(Name = "warm", Order = 2)] public RgbData Warm { get; set; } = RgbData.DefaultWarm();
    }

    [DataContract]
    public sealed class RgbData
    {
        [DataMember(Name = "r", Order = 0)] public int R { get; set; }
        [DataMember(Name = "g", Order = 1)] public int G { get; set; }
        [DataMember(Name = "b", Order = 2)] public int B { get; set; }

        public static RgbData DefaultCool() => new RgbData { R = 200, G = 220, B = 255 };
        public static RgbData DefaultWarm() => new RgbData { R = 255, G = 160, B = 60 };
    }
}
