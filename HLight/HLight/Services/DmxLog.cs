using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace HLight.Services
{
    /// <summary>
    /// Journal DMX (menu Outils) : écrit dans un fichier texte chaque changement de valeur réellement
    /// envoyé à l'Arduino sur les canaux surveillés (ceux des lyres), avec l'heure à la milliseconde,
    /// ainsi que les actions qui pourraient l'expliquer (lumière principale, Blackout, fondu au noir,
    /// connexion) et les incidents de la liaison série.
    /// Si un projecteur bouge sans ligne correspondante dans le journal, la cause n'est pas HLight
    /// (adresse réglée sur le projecteur, câble, terminaison du bus DMX...).
    /// </summary>
    public static class DmxLog
    {
        /// <summary>Au-delà, le journal s'arrête de lui-même (un fondu de Pan écrit 40 lignes par seconde).</summary>
        private const int MaxLines = 500000;

        private static readonly object _lock = new object();
        private static StreamWriter _writer;
        private static string[] _labels;     // index 0-based du canal → libellé (null : non surveillé)
        private static int[] _watched;       // index surveillés, triés
        private static readonly byte[] _last = new byte[DmxSender.UniverseSize];
        private static readonly bool[] _known = new bool[DmxSender.UniverseSize];
        private static int _lines;

        public static bool IsRunning
        {
            get { lock (_lock) return _writer != null; }
        }

        public static string FilePath { get; private set; }

        public static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HLight", "Journaux DMX");

        /// <summary>Levé (thread d'appel) au démarrage et à l'arrêt du journal.</summary>
        public static event EventHandler RunningChanged;

        /// <summary>
        /// Démarre un nouveau journal. <paramref name="labels"/> : index 0-based du canal (canal DMX - 1) → libellé.
        /// </summary>
        public static void Start(IDictionary<int, string> labels, string description)
        {
            Stop();
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, $"Journal DMX {DateTime.Now:yyyy-MM-dd HH-mm-ss}.txt");
            lock (_lock)
            {
                _labels = new string[DmxSender.UniverseSize];
                foreach (var entry in labels)
                {
                    if (entry.Key >= 0 && entry.Key < _labels.Length) _labels[entry.Key] = entry.Value;
                }
                _watched = labels.Keys.Where(x => x >= 0 && x < DmxSender.UniverseSize).OrderBy(x => x).ToArray();
                Array.Clear(_known, 0, _known.Length);
                _lines = 0;
                _writer = new StreamWriter(path, false, new UTF8Encoding(true)) { AutoFlush = true };
                FilePath = path;
                _writer.WriteLine($"Journal DMX HLight · démarré le {DateTime.Now:dd/MM/yyyy à HH:mm:ss}");
                _writer.WriteLine(description);
                _writer.WriteLine("Chaque ligne « valeur → valeur » est un changement réellement envoyé à l'Arduino.");
                _writer.WriteLine("Les lignes « >> » sont des actions dans HLight, les lignes « !! » des incidents de liaison.");
                _writer.WriteLine(new string('-', 100));
            }
            RunningChanged?.Invoke(null, EventArgs.Empty);
        }

        public static void Stop()
        {
            lock (_lock)
            {
                if (_writer == null) return;
                try
                {
                    _writer.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  Journal arrêté ({_lines} lignes)");
                }
                catch (IOException)
                {
                }
                _writer.Dispose();
                _writer = null;
            }
            RunningChanged?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>Action dans HLight (lumière principale, Blackout, connexion...).</summary>
        public static void Note(string text)
        {
            lock (_lock)
            {
                if (_writer == null) return;
                writeLine(">> " + text);
            }
        }

        /// <summary>Incident de la liaison série (thread d'envoi).</summary>
        public static void Problem(string text)
        {
            lock (_lock)
            {
                if (_writer == null) return;
                writeLine("!! " + text);
            }
        }

        /// <summary>Trame envoyée (thread d'envoi) : canaux <paramref name="start"/> à start + length - 1 (0-based).</summary>
        public static void Sent(byte[] universe, int start, int length)
        {
            lock (_lock)
            {
                if (_writer == null || _watched.Length == 0) return;
                StringBuilder changes = null;
                var end = start + length;
                foreach (var index in _watched)
                {
                    if (index < start) continue;
                    if (index >= end) break;
                    var value = universe[index];
                    if (_known[index] && _last[index] == value) continue;

                    if (changes == null) changes = new StringBuilder();
                    else changes.Append(" · ");
                    changes.Append(_labels[index]).Append(" (canal ").Append(index + 1).Append(") ");
                    if (_known[index]) changes.Append(_last[index]).Append(" → ");
                    else changes.Append("= ");
                    changes.Append(value);
                    _last[index] = value;
                    _known[index] = true;
                }
                if (changes != null) writeLine(changes.ToString());
            }
        }

        private static void writeLine(string text)
        {
            try
            {
                _writer.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  {text}");
                if (++_lines < MaxLines) return;
                _writer.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  Journal arrêté : {MaxLines} lignes atteintes");
            }
            catch (IOException)
            {
                // Disque plein, fichier verrouillé... : le journal s'arrête, la sortie DMX continue
            }
            _writer.Dispose();
            _writer = null;
        }
    }
}
