using HLight.Models.Show;
using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace HLight.Services
{
    /// <summary>
    /// Lecture / écriture des fichiers de show (.hlight) en JSON indenté.
    /// L'écriture passe par un fichier temporaire : une coupure de courant ou une clé USB
    /// retirée pendant l'enregistrement ne peut pas laisser un show à moitié écrit.
    /// </summary>
    public static class ShowSerializer
    {
        private static readonly DataContractJsonSerializer Serializer = new DataContractJsonSerializer(typeof(ShowDocument));

        public static ShowDocument Load(string path)
        {
            ShowDocument document;
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    document = (ShowDocument)Serializer.ReadObject(stream);
                }
            }
            catch (SerializationException ex)
            {
                throw new InvalidDataException("Ce fichier n'est pas un show HLight valide (JSON illisible).", ex);
            }

            if (document == null || document.Format != ShowDocument.FormatName)
            {
                throw new InvalidDataException("Ce fichier n'est pas un show HLight.");
            }
            if (document.FormatVersion > ShowDocument.CurrentFormatVersion)
            {
                throw new InvalidDataException(
                    "Ce show a été créé avec une version plus récente de HLight. Mettez l'application à jour pour l'ouvrir.");
            }

            document.Normalize();
            return document;
        }

        public static void Save(ShowDocument document, string path)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = path + ".tmp";
            using (var stream = File.Create(tempPath))
            {
                write(document, stream);
            }

            if (File.Exists(path))
            {
                try
                {
                    File.Replace(tempPath, path, null);
                }
                catch (PlatformNotSupportedException)
                {
                    // Certains systèmes de fichiers (clés USB en FAT) ne savent pas remplacer atomiquement
                    File.Delete(path);
                    File.Move(tempPath, path);
                }
            }
            else
            {
                File.Move(tempPath, path);
            }
        }

        /// <summary>Copie profonde (aller-retour JSON), utilisée pour les instantanés.</summary>
        public static ShowDocument Clone(ShowDocument document)
        {
            using (var stream = new MemoryStream())
            {
                Serializer.WriteObject(stream, document);
                stream.Position = 0;
                var copy = (ShowDocument)Serializer.ReadObject(stream);
                copy.Normalize();
                return copy;
            }
        }

        private static readonly DataContractJsonSerializer GroupSerializer = new DataContractJsonSerializer(typeof(GroupData));

        /// <summary>
        /// Empreinte d'un groupe (son contenu complet en JSON) : deux empreintes égales
        /// = rien à redessiner pour ce groupe après Annuler / Rétablir.
        /// </summary>
        public static string Fingerprint(GroupData group)
        {
            using (var stream = new MemoryStream())
            {
                GroupSerializer.WriteObject(stream, group);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private static void write(ShowDocument document, Stream stream)
        {
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, new UTF8Encoding(false), false, true, "  "))
            {
                Serializer.WriteObject(writer, document);
                writer.Flush();
            }
        }
    }
}
