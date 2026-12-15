using HLight.Models.Show;
using System;
using System.IO;
using System.Linq;

namespace HLight.Services
{
    /// <summary>Réglages de la sauvegarde automatique (fenêtre Paramètres).</summary>
    public sealed class AutosaveOptions
    {
        public bool Enabled { get; set; } = true;

        /// <summary>Intervalle entre deux sauvegardes, en minutes.</summary>
        public int Minutes { get; set; } = 1;

        /// <summary>
        /// Vrai : le show lui-même est enregistré (un show sans fichier reste en copie de secours).
        /// Faux : seulement une copie de secours, proposée au redémarrage après un plantage.
        /// </summary>
        public bool SaveShow { get; set; }

        /// <summary>Nombre de versions horodatées gardées (0 : aucune).</summary>
        public int Versions { get; set; } = 10;
    }

    /// <summary>
    /// Sauvegarde automatique : réglages gardés dans les paramètres utilisateur, et versions horodatées
    /// du show (Documents\HLight\Sauvegardes\nom du show), pour revenir à un état d'avant même après un
    /// enregistrement.
    /// </summary>
    public static class AutosaveSettings
    {
        public const int MinMinutes = 1;
        public const int MaxMinutes = 60;
        public const int MaxVersions = 100;

        public static string BackupFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HLight", "Sauvegardes");

        public static AutosaveOptions Load()
        {
            var settings = Properties.Settings.Default;
            return new AutosaveOptions
            {
                Enabled = settings.AutosaveEnabled,
                Minutes = Math.Max(MinMinutes, Math.Min(MaxMinutes, settings.AutosaveMinutes)),
                SaveShow = settings.AutosaveSaveShow,
                Versions = Math.Max(0, Math.Min(MaxVersions, settings.AutosaveVersions))
            };
        }

        public static void Save(AutosaveOptions options)
        {
            var settings = Properties.Settings.Default;
            settings.AutosaveEnabled = options.Enabled;
            settings.AutosaveMinutes = options.Minutes;
            settings.AutosaveSaveShow = options.SaveShow;
            settings.AutosaveVersions = options.Versions;
            settings.Save();
        }

        /// <summary>Dossier des versions d'un show.</summary>
        public static string VersionFolder(string showName) => Path.Combine(BackupFolder, safeName(showName));

        /// <summary>Écrit une version horodatée du show et ne garde que les <paramref name="keep"/> plus récentes.</summary>
        public static string WriteVersion(ShowDocument document, string showName, int keep)
        {
            if (keep <= 0) return null;
            var name = safeName(showName);
            var folder = VersionFolder(showName);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"{name} {DateTime.Now:yyyy-MM-dd HH-mm-ss}{ShowStore.FileExtension}");
            ShowSerializer.Save(document, path);

            var old = new DirectoryInfo(folder).GetFiles("*" + ShowStore.FileExtension)
                .OrderByDescending(x => x.LastWriteTimeUtc)
                .Skip(keep)
                .ToList();
            foreach (var file in old)
            {
                try
                {
                    file.Delete();
                }
                catch (IOException)
                {
                    // Fichier ouvert ailleurs : il partira à la prochaine sauvegarde
                }
            }
            return path;
        }

        private static string safeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) name = "Sans titre";
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }
    }
}
