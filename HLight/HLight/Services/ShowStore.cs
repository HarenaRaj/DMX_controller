using HLight.Enums;
using HLight.Models.Show;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// Show en cours d'édition : son contenu, son fichier, et s'il a des modifications non enregistrées.
    /// Les repositories lisent et modifient <see cref="Document"/> ; rien n'est écrit sur le disque
    /// avant Enregistrer (ou la sauvegarde automatique de secours).
    /// </summary>
    public sealed class ShowStore
    {
        public const string FileExtension = ".hlight";
        public const string FileFilter = "Show HLight (*.hlight)|*.hlight|Tous les fichiers (*.*)|*.*";
        private const string AutosaveSuffix = ".autosave";

        public static ShowStore Current { get; } = new ShowStore();

        public ShowDocument Document { get; private set; } = CreateDefaultDocument();

        /// <summary>Fichier du show, ou null s'il n'a jamais été enregistré.</summary>
        public string FilePath { get; private set; }

        public bool IsDirty { get; private set; }

        public string DisplayName => FilePath == null ? "Sans titre" : Path.GetFileNameWithoutExtension(FilePath);

        /// <summary>
        /// Le document a été remplacé (Nouveau, Ouvrir, import, Annuler / Rétablir...) :
        /// l'interface doit être reconstruite.
        /// </summary>
        public event EventHandler DocumentReplaced;

        /// <summary>
        /// Un autre show a été chargé (Nouveau, Ouvrir, import, récupération) : l'historique
        /// Annuler / Rétablir repart de zéro. Non levé pour Annuler / Rétablir.
        /// </summary>
        public event EventHandler DocumentLoaded;

        /// <summary>Le show vient d'être enregistré dans son fichier.</summary>
        public event EventHandler Saved;

        /// <summary>Nom du fichier ou état « modifié » changé : titre de la fenêtre à mettre à jour.</summary>
        public event EventHandler StateChanged;

        /// <summary>Une modification vient d'être faite dans le document (texte décrivant l'action).</summary>
        public event Action<string> Changed;

        /// <summary>Dossier proposé par défaut pour les shows : Documents\HLight.</summary>
        public static string DefaultFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HLight");

        private static string AppDataFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HLight");

        /// <summary>Dernier show ouvert ou enregistré (rouvert au démarrage).</summary>
        public static string LastShowFile
        {
            get
            {
                var path = Properties.Settings.Default.LastShowFile;
                return string.IsNullOrEmpty(path) ? null : path;
            }
        }

        private int _changeDepth;
        private bool _changedInGroup;
        private string _groupDescription;
        private string _lastDescriptionInGroup;

        /// <summary>À appeler par les repositories après chaque modification du document.</summary>
        public void MarkChanged(string description)
        {
            IsDirty = true;
            if (_changeDepth > 0)
            {
                // Dans un groupe : une seule notification à la fin (une seule étape d'annulation)
                _changedInGroup = true;
                _lastDescriptionInGroup = description;
                return;
            }
            Changed?.Invoke(description);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Regroupe plusieurs modifications en une seule action (une seule étape Annuler) :
        /// <c>using (ShowStore.Current.BeginChange("Déplacer 3 LED")) { ... }</c>.
        /// Sans description, celle de la dernière modification du groupe est gardée.
        /// </summary>
        public IDisposable BeginChange(string description = null)
        {
            if (_changeDepth == 0)
            {
                _changedInGroup = false;
                _groupDescription = description;
                _lastDescriptionInGroup = null;
            }
            else if (_groupDescription == null)
            {
                _groupDescription = description;
            }
            _changeDepth++;
            return new ChangeScope(this);
        }

        private void endChange()
        {
            if (_changeDepth == 0) return;
            _changeDepth--;
            if (_changeDepth > 0 || !_changedInGroup) return;

            _changedInGroup = false;
            Changed?.Invoke(_groupDescription ?? _lastDescriptionInGroup);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        private sealed class ChangeScope : IDisposable
        {
            private ShowStore _store;

            public ChangeScope(ShowStore store)
            {
                _store = store;
            }

            public void Dispose()
            {
                _store?.endChange();
                _store = null;
            }
        }

        public void NewShow()
        {
            Replace(CreateDefaultDocument(), null, isDirty: false);
        }

        public void Open(string path)
        {
            var document = ShowSerializer.Load(path);
            Replace(document, Path.GetFullPath(path), isDirty: false);
            rememberFile();
        }

        /// <summary>
        /// Remplace le show courant (ouverture, récupération de la sauvegarde automatique...).
        /// </summary>
        public void Replace(ShowDocument document, string filePath, bool isDirty)
        {
            setDocument(document, filePath, isDirty);
            AppLog.Info(filePath != null
                ? $"Show ouvert : {filePath} ({document.Leds.Count} LED, {document.Groups.Count} groupes)"
                : $"Nouveau show ({document.Leds.Count} LED)");
            DocumentLoaded?.Invoke(this, EventArgs.Empty);
            DocumentReplaced?.Invoke(this, EventArgs.Empty);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Remet un état précédent du même show (Annuler / Rétablir) : même fichier.
        /// <paramref name="isDirty"/> est faux quand on revient exactement à l'état enregistré.
        /// </summary>
        public void RestoreSnapshot(ShowDocument document, bool isDirty)
        {
            setDocument(document, FilePath, isDirty);
            DocumentReplaced?.Invoke(this, EventArgs.Empty);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        private void setDocument(ShowDocument document, string filePath, bool isDirty)
        {
            document.Normalize();
            AddMissingFixtures(document);
            UpdateKnownFixtureChannels(document);
            MovementGroups.SyncAll(document);
            Document = document;
            FilePath = filePath;
            IsDirty = isDirty;
            _changeDepth = 0;
            _changedInGroup = false;
        }

        public void Save()
        {
            if (FilePath == null)
            {
                throw new InvalidOperationException("Le show n'a pas encore de fichier : utiliser SaveAs.");
            }
            ShowSerializer.Save(Document, FilePath);
            AppLog.Info($"Show enregistré : {FilePath}");
            IsDirty = false;
            deleteAutosave();
            rememberFile();
            Saved?.Invoke(this, EventArgs.Empty);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        public void SaveAs(string path)
        {
            var previousAutosave = AutosavePath;
            FilePath = Path.GetFullPath(path);
            Save();
            tryDelete(previousAutosave);
        }

        /// <summary>Copie de secours des modifications non enregistrées, à côté du show (ou dans AppData).</summary>
        public string AutosavePath =>
            (FilePath ?? Path.Combine(AppDataFolder, "Sans titre" + FileExtension)) + AutosaveSuffix;

        public void WriteAutosave()
        {
            if (!IsDirty) return;
            ShowSerializer.Save(Document, AutosavePath);
        }

        /// <summary>
        /// Sauvegarde automatique plus récente que le fichier du show : des modifications
        /// n'ont pas été enregistrées (plantage, coupure de courant...).
        /// </summary>
        public static string FindNewerAutosave(string showPath)
        {
            var autosave = (showPath ?? Path.Combine(AppDataFolder, "Sans titre" + FileExtension)) + AutosaveSuffix;
            if (!File.Exists(autosave)) return null;
            if (showPath != null && File.Exists(showPath)
                && File.GetLastWriteTimeUtc(autosave) <= File.GetLastWriteTimeUtc(showPath))
            {
                return null;
            }
            return autosave;
        }

        public void DiscardAutosave(string autosavePath)
        {
            tryDelete(autosavePath);
        }

        private void deleteAutosave()
        {
            tryDelete(AutosavePath);
        }

        private static void tryDelete(string path)
        {
            try
            {
                if (path != null && File.Exists(path)) File.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void rememberFile()
        {
            var settings = Properties.Settings.Default;
            settings.LastShowFile = FilePath ?? "";
            settings.Save();
        }

        /// <summary>
        /// Modèles de projecteurs connus, avec leurs canaux dans l'ordre DMX.
        /// Propriété et non champ : <see cref="Current"/> crée un show avant l'initialisation des champs déclarés plus bas.
        /// </summary>
        private static (string Name, LedType Type, ChannelType[] Channels)[] KnownFixtures => new (string Name, LedType Type, ChannelType[] Channels)[]
        {
            ("Par Led LPC007H", LedType.LPC007H, ParLedChannels()),
            ("Par Led LPC007", LedType.LPC007, ParLedChannels()),
            // Lyre 7 × 40 W RGBW 4-en-1, mode standard « 17CH » sur l'afficheur (la notice en annonce 16) :
            // le 17e canal doit faire partie de la lyre, sinon une autre LED patchée dessus la fait repartir
            ("Beam Wash 7x40W RGBW", LedType.BeamWash7, new[]
            {
                ChannelType.Pan, ChannelType.PanFine, ChannelType.Tilt, ChannelType.TiltFine,
                ChannelType.PanTiltSpeed, ChannelType.Dimmer, ChannelType.Strobe,
                ChannelType.Red, ChannelType.Green, ChannelType.Blue, ChannelType.White,
                // Ordre corrigé par rapport à la notice (qui inverse Zoom, Effet et Temp. couleur)
                ChannelType.ColorTemperature, ChannelType.ColorMacro, ChannelType.Zoom,
                ChannelType.Effect, ChannelType.Reset, ChannelType.Function
            }),
            // Même lyre en mode HSI 11 canaux : pas de Dimmer, R/V/B/Blanc, Macro, Effet ni CCT ;
            // la couleur passe par Teinte / Saturation et l'intensité (canal 9) joue le rôle du Dimmer
            ("Beam Wash 7x40W RGBW HSI", LedType.BeamWash7Hsi, new[]
            {
                ChannelType.Pan, ChannelType.PanFine, ChannelType.Tilt, ChannelType.TiltFine,
                ChannelType.PanTiltSpeed, ChannelType.Strobe,
                ChannelType.Hue, ChannelType.Saturation, ChannelType.Dimmer,
                ChannelType.Zoom, ChannelType.Reset
            }),
        };

        private static ChannelType[] ParLedChannels()
        {
            return new[]
            {
                ChannelType.Dimmer, ChannelType.Red, ChannelType.Green, ChannelType.Blue,
                ChannelType.Strobe, ChannelType.SetProgram, ChannelType.Speed
            };
        }

        /// <summary>
        /// Show vide : un univers et les projecteurs connus (Par Led LPC007H et LPC007, Beam Wash standard et HSI).
        /// </summary>
        public static ShowDocument CreateDefaultDocument()
        {
            var document = new ShowDocument();
            document.Universes.Add(new UniverseData { Id = document.NewId(), Name = "Univers 1" });
            AddMissingFixtures(document);
            return document;
        }

        /// <summary>
        /// Ajoute à la bibliothèque du show les modèles connus qui n'y sont pas encore
        /// (show enregistré avant l'arrivée d'un nouveau modèle).
        /// </summary>
        public static void AddMissingFixtures(ShowDocument document)
        {
            foreach (var known in KnownFixtures)
            {
                var type = known.Type.ToString();
                if (document.Fixtures.Any(x => x.Type == type)) continue;
                document.Fixtures.Add(createFixture(document, known.Name, known.Type, known.Channels));
            }
        }

        /// <summary>
        /// Modèles connus dont la liste de canaux a été corrigée depuis l'enregistrement du show :
        /// canaux remis dans l'ordre connu ; les valeurs des LED et de leurs scènes sont gardées
        /// par type de canal (un canal nouveau vaut 0, un canal disparu est retiré).
        /// </summary>
        public static void UpdateKnownFixtureChannels(ShowDocument document)
        {
            foreach (var known in KnownFixtures)
            {
                var type = known.Type.ToString();
                var wanted = known.Channels.Select(x => x.ToString()).ToList();
                foreach (var fixture in document.Fixtures.Where(x => x.Type == type))
                {
                    var current = fixture.Channels.OrderBy(x => x.Number).Select(x => x.Type).ToList();
                    if (current.SequenceEqual(wanted)) continue;

                    fixture.ChannelCount = wanted.Count;
                    fixture.Channels = wanted.Select((channelType, i) => new FixtureChannelData
                    {
                        Id = document.NewId(),
                        Number = i + 1,
                        Type = channelType
                    }).ToList();

                    var leds = document.Leds.Where(x => x.FixtureId == fixture.Id).ToList();
                    var keys = new HashSet<Guid>(leds.Select(x => x.Key));
                    foreach (var led in leds)
                    {
                        led.Channels = relayout(document, led.Channels, wanted);
                    }
                    foreach (var sceneLed in document.Groups.SelectMany(x => x.ScenePages).SelectMany(x => x.Scenes)
                        .SelectMany(x => x.Leds).Where(x => keys.Contains(x.LedKey)))
                    {
                        // Une scène ne reçoit pas les canaux qu'elle n'avait pas (scènes Couleurs / Mouvements)
                        var present = new HashSet<string>(sceneLed.Channels.Select(x => x.Type));
                        sceneLed.Channels = relayout(document, sceneLed.Channels, wanted)
                            .Where(x => present.Contains(x.Type)).ToList();
                    }
                }
            }
        }

        private static List<ChannelValueData> relayout(ShowDocument document, List<ChannelValueData> channels, List<string> wanted)
        {
            return wanted.Select((channelType, i) => new ChannelValueData
            {
                Id = document.NewId(),
                Number = i + 1,
                Type = channelType,
                Value = channels.FirstOrDefault(x => x.Type == channelType)?.Value ?? 0
            }).ToList();
        }

        private static FixtureData createFixture(ShowDocument document, string name, LedType type, ChannelType[] channelTypes)
        {
            var fixture = new FixtureData
            {
                Id = document.NewId(),
                Name = name,
                Type = type.ToString(),
                ChannelCount = channelTypes.Length
            };
            for (int i = 0; i < channelTypes.Length; i++)
            {
                fixture.Channels.Add(new FixtureChannelData
                {
                    Id = document.NewId(),
                    Number = i + 1,
                    Type = channelTypes[i].ToString()
                });
            }
            return fixture;
        }
    }
}
