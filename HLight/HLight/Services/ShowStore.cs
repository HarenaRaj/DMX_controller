using HLight.Enums;
using HLight.Models.Show;
using System;
using System.IO;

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
        /// Remplace le show courant (import MySQL, récupération de la sauvegarde automatique...).
        /// </summary>
        public void Replace(ShowDocument document, string filePath, bool isDirty)
        {
            setDocument(document, filePath, isDirty);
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
        /// Show vide : un univers et les projecteurs connus (Par Led LPC007H et LPC007, 7 canaux).
        /// </summary>
        public static ShowDocument CreateDefaultDocument()
        {
            var document = new ShowDocument();
            document.Universes.Add(new UniverseData { Id = document.NewId(), Name = "Univers 1" });
            document.Fixtures.Add(createParLed(document, "Par Led LPC007H", LedType.LPC007H));
            document.Fixtures.Add(createParLed(document, "Par Led LPC007", LedType.LPC007));
            return document;
        }

        private static FixtureData createParLed(ShowDocument document, string name, LedType type)
        {
            var channelTypes = new[]
            {
                ChannelType.Dimmer, ChannelType.Red, ChannelType.Green, ChannelType.Blue,
                ChannelType.Strobe, ChannelType.SetProgram, ChannelType.Speed
            };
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
