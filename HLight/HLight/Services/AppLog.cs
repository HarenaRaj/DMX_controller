using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace HLight.Services
{
    /// <summary>
    /// Journal de l'application : un fichier texte par jour (Documents\HLight\Journaux), gardé 30 jours.
    /// Démarrages, connexions DMX, shows ouverts / enregistrés et surtout les erreurs avec leur pile d'appels.
    /// Utilisable depuis n'importe quel thread ; n'échoue jamais (un journal impossible à écrire est ignoré).
    /// Une même erreur répétée (ex. dans la boucle de sortie, 40 fois par seconde) n'est écrite qu'une fois
    /// toutes les <see cref="RepeatWindowSeconds"/> secondes, avec le nombre de répétitions.
    /// </summary>
    public static class AppLog
    {
        public const int RepeatWindowSeconds = 30;
        private const int KeepDays = 30;

        private static readonly object _lock = new object();
        private static readonly Dictionary<string, RepeatInfo> _repeats = new Dictionary<string, RepeatInfo>();

        public static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HLight", "Journaux");

        /// <summary>Fichier du jour.</summary>
        public static string FilePath => Path.Combine(Folder, $"HLight {DateTime.Now:yyyy-MM-dd}.log");

        /// <summary>Début de session : version, système ; efface les journaux de plus de 30 jours.</summary>
        public static void StartSession()
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            write("", null, new string('=', 100));
            Info($"Démarrage de HLight {version} · {Environment.OSVersion} · .NET {Environment.Version} · " +
                 $"{(Environment.Is64BitProcess ? "64" : "32")} bits · processus {Process.GetCurrentProcess().Id}");
            cleanOldFiles();
        }

        public static void Info(string message) => write("INFO ", message, null);

        public static void Warning(string message) => write("ALERTE", message, null);

        /// <summary>
        /// Erreur avec sa pile d'appels. Renvoie false si la même erreur a déjà été écrite il y a moins de
        /// <see cref="RepeatWindowSeconds"/> secondes (elle est seulement comptée).
        /// </summary>
        public static bool Error(string where, Exception ex, bool fatal = false)
        {
            if (ex == null) return false;
            var key = $"{where}|{ex.GetType().FullName}|{ex.Message}|{firstFrame(ex)}";
            int repeated;
            lock (_lock)
            {
                var now = DateTime.UtcNow;
                if (_repeats.TryGetValue(key, out var info) && (now - info.LastWrittenUtc).TotalSeconds < RepeatWindowSeconds && !fatal)
                {
                    info.Suppressed++;
                    return false;
                }
                repeated = info?.Suppressed ?? 0;
                _repeats[key] = new RepeatInfo { LastWrittenUtc = now };
            }
            var text = new StringBuilder();
            text.Append(where).Append(" : ").Append(ex.GetType().Name).Append(" : ").Append(ex.Message);
            if (repeated > 0) text.Append($" (s'est aussi produite {repeated} fois depuis la dernière ligne)");
            write(fatal ? "FATAL" : "ERREUR", text.ToString(), ex.ToString());
            return true;
        }

        private static void write(string level, string message, string details)
        {
            try
            {
                var line = new StringBuilder();
                if (message != null)
                {
                    line.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append("  ").Append(level.PadRight(6)).Append("  ")
                        .Append(message).Append(Environment.NewLine);
                }
                if (details != null)
                {
                    foreach (var detail in details.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
                    {
                        line.Append("                        ").Append(detail).Append(Environment.NewLine);
                    }
                }
                lock (_lock)
                {
                    Directory.CreateDirectory(Folder);
                    File.AppendAllText(FilePath, line.ToString(), new UTF8Encoding(true));
                }
            }
            catch (Exception)
            {
                // Disque plein, dossier protégé... : le journal ne doit jamais faire tomber l'application
            }
        }

        private static string firstFrame(Exception ex)
        {
            var trace = ex.StackTrace;
            if (string.IsNullOrEmpty(trace)) return "";
            var end = trace.IndexOf('\n');
            return end < 0 ? trace.Trim() : trace.Substring(0, end).Trim();
        }

        private static void cleanOldFiles()
        {
            try
            {
                if (!Directory.Exists(Folder)) return;
                var limit = DateTime.Now.AddDays(-KeepDays);
                foreach (var file in Directory.GetFiles(Folder, "HLight *.log").Where(x => File.GetLastWriteTime(x) < limit))
                {
                    File.Delete(file);
                }
            }
            catch (Exception)
            {
                // Ménage facultatif
            }
        }

        private sealed class RepeatInfo
        {
            public DateTime LastWrittenUtc;
            public int Suppressed;
        }
    }
}
