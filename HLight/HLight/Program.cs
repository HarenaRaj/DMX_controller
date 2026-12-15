using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HLight.Services;
using System.Windows.Forms;

namespace HLight
{
    internal static class Program
    {
        /// <summary>
        /// Point d'entrée principal de l'application.
        /// </summary>
        /// <param name="args">Chemin d'un show (.hlight) à ouvrir, par exemple après un double-clic sur le fichier.</param>
        [STAThread]
        static void Main(string[] args)
        {
            // Avant toute fenêtre : une erreur imprévue est notée dans le journal, HLight continue
            ErrorHandler.Install();
            AppLog.StartSession();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Le show est enregistré dans un fichier .hlight
            var startupFile = args.Length > 0 ? args[0] : null;
            ControlForm form;
            try
            {
                ThemeManager.Load();
                form = new ControlForm(startupFile);
            }
            catch (Exception ex)
            {
                AppLog.Error("Démarrage", ex, fatal: true);
                MessageBox.Show($"HLight n'a pas pu démarrer :\n{ex.Message}\n\nDétails dans le journal :\n{AppLog.FilePath}",
                    "HLight", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            // Contexte de l'interface (créé avec la fenêtre) : messages des erreurs des threads de fond
            ErrorHandler.AttachUi();
            Application.Run(form);
            AppLog.Info($"Fermeture de HLight ({ErrorHandler.ErrorCount} erreur(s) attrapée(s) pendant la session)");
        }
    }
}
