using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HLight.Context;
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
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ThemeManager.Load();

            // Le show est enregistré dans un fichier .hlight : MySQL n'est plus nécessaire.
            // Database.config ne sert qu'à importer une fois les données de l'ancienne base (menu Fichier).
            var startupFile = args.Length > 0 ? args[0] : null;
            Application.Run(new ControlForm(startupFile));
        }
    }
}
