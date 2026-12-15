using HLight.Controls;
using HLight.Forms;
using HLight.Services;
using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>Aide : menu, fenêtre des raccourcis (F1) et info-bulles de la fenêtre principale.</summary>
    public partial class ControlForm
    {
        private bool _helpOpen;

        /// <summary>Menu « Aide » (ancien « A propos », vide) — à construire avant d'appliquer le thème.</summary>
        private void buildHelpMenu()
        {
            aProposToolStripMenuItem.Text = "Aide";
            aProposToolStripMenuItem.DropDownItems.Clear();

            var shortcuts = new ToolStripMenuItem("Raccourcis clavier…") { ShortcutKeyDisplayString = "F1" };
            shortcuts.Click += (s, e) => showShortcutsHelp();
            aProposToolStripMenuItem.DropDownItems.Add(shortcuts);

            var log = new ToolStripMenuItem("Journal de l'application…");
            log.Click += (s, e) => openAppLog();
            aProposToolStripMenuItem.DropDownItems.Add(log);
            var logFolder = new ToolStripMenuItem("Ouvrir le dossier des journaux");
            logFolder.Click += (s, e) => openAppLogFolder();
            aProposToolStripMenuItem.DropDownItems.Add(logFolder);
            aProposToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());

            var about = new ToolStripMenuItem("À propos de HLight…");
            about.Click += (s, e) =>
            {
                var version = Assembly.GetExecutingAssembly().GetName().Version;
                MessageBox.Show(this, $"HLight {version.Major}.{version.Minor}\nContrôle d'éclairage DMX",
                    "À propos de HLight", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            aProposToolStripMenuItem.DropDownItems.Add(about);
        }

        /// <summary>Journal du jour (erreurs attrapées, connexions DMX, shows ouverts) dans l'éditeur de texte.</summary>
        private void openAppLog()
        {
            try
            {
                var path = AppLog.FilePath;
                if (!System.IO.File.Exists(path)) AppLog.Info("Journal ouvert depuis le menu Aide");
                System.Diagnostics.Process.Start("notepad.exe", $"\"{path}\"");
            }
            catch (Exception ex)
            {
                StatusNotifier.Show($"Impossible d'ouvrir le journal : {ex.Message}", isError: true);
            }
        }

        private void openAppLogFolder()
        {
            try
            {
                System.IO.Directory.CreateDirectory(AppLog.Folder);
                System.Diagnostics.Process.Start("explorer.exe", $"\"{AppLog.Folder}\"");
            }
            catch (Exception ex)
            {
                StatusNotifier.Show($"Impossible d'ouvrir le dossier : {ex.Message}", isError: true);
            }
        }

        private void showShortcutsHelp()
        {
            if (_helpOpen) return;
            _helpOpen = true;
            // Touches maintenues (flash...) : relâchées avant que la fenêtre d'aide prenne le clavier
            releaseAllFlashes();
            try
            {
                using (var help = new ShortcutsHelpForm())
                {
                    help.ShowDialog(this);
                }
            }
            finally
            {
                _helpOpen = false;
            }
        }

        private void applyMainHints()
        {
            _masterPanel.ShortcutsHelpClicked += (s, e) => showShortcutsHelp();

            Hints.Set(ComComboBox, "Port série de l'Arduino (DMX)");
            Hints.Set(ComButton, "Se connecter à l'Arduino sur le port choisi\nLa connexion revient seule si le câble est rebranché");
            Hints.Set(AddGroupButton, "Créer un groupe avec les LED sélectionnées");
            Hints.Set(PauseAllButton, $"Suspendre toutes les animations et lectures auto (touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.PauseAll)})");
            if (!PauseLabel.Text.Contains("("))
            {
                PauseLabel.Text += $" ({KeyboardShortcuts.KeyName(KeyboardShortcuts.PauseAll)})";
            }
        }

        private static void setLedHint(HLedControl ledControl)
        {
            Hints.Set(ledControl,
                "Clic : sélectionner · Ctrl+clic : ajouter / retirer de la sélection\n" +
                "Glisser : déplacer les LED sélectionnées\n" +
                "Clic droit : ajouter à un groupe, lumière principale, supprimer\n" +
                $"{KeyboardShortcuts.KeyName(KeyboardShortcuts.SelectAllLeds)} : sélectionner toutes les LED");
        }

        /// <summary>Numéros des groupes (touches 1 à 0) selon leur position.</summary>
        private void refreshGroupShortcuts()
        {
            foreach (var groupControl in _groupControls.ToList())
            {
                groupControl.RefreshShortcuts();
            }
        }
    }
}
