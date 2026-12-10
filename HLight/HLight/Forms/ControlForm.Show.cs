using HLight.Controls;
using HLight.Models;
using HLight.Services;
using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Fichiers de show (.hlight) : Nouveau, Ouvrir, Enregistrer, Enregistrer sous,
    /// import de l'ancienne base MySQL, sauvegarde automatique de secours.
    /// </summary>
    public partial class ControlForm
    {
        private const int AutosaveIntervalMs = 60 * 1000;
        private Timer _autosaveTimer;
        private bool _autosaveErrorShown;

        private void buildFileMenu()
        {
            var menu = fichierToolStripMenuItem.DropDownItems;
            menu.Clear();

            menu.Add(createMenuItem("Nouveau show", Keys.Control | Keys.N, (s, e) => newShow()));
            menu.Add(createMenuItem("Ouvrir…", Keys.Control | Keys.O, (s, e) => openShow()));
            menu.Add(new ToolStripSeparator());
            menu.Add(createMenuItem("Enregistrer", Keys.Control | Keys.S, (s, e) => saveShow()));
            menu.Add(createMenuItem("Enregistrer sous…", Keys.Control | Keys.Shift | Keys.S, (s, e) => saveShowAs()));
            menu.Add(new ToolStripSeparator());
            menu.Add(createMenuItem("Importer depuis MySQL…", Keys.None, (s, e) => importFromMySql()));
            menu.Add(new ToolStripSeparator());
            var quit = createMenuItem("Quitter", Keys.None, (s, e) => Close());
            quit.ShortcutKeyDisplayString = "Alt+F4";
            menu.Add(quit);
        }

        private static ToolStripMenuItem createMenuItem(string text, Keys shortcut, EventHandler onClick)
        {
            var item = new ToolStripMenuItem(text);
            if (shortcut != Keys.None) item.ShortcutKeys = shortcut;
            item.Click += onClick;
            return item;
        }

        // ---------------------------------------------------------------- Interface du show

        /// <summary>Construit la palette de projecteurs, les LED et les groupes à partir du show courant.</summary>
        private void loadShowUi()
        {
            _universe = Repositories.UniverseRepository.GetInstance().GetUniverseById(1);
            _leds = _ledRepository.GetLedsByUniverseId(_universe.Id);
            _groups = _groupRepository.GetGroups();

            SuspendLayout();
            fillFixturePalette();

            foreach (var led in _leds)
            {
                insertLedInUniverseControl(led);
            }

            foreach (var group in _groups)
            {
                addGroupControl(group);
            }
            ResumeLayout();
        }

        /// <summary>Palette des projecteurs disponibles (à gauche) : un clic ajoute une LED.</summary>
        private void fillFixturePalette()
        {
            foreach (var control in LedPanel.Controls.OfType<Control>().ToList())
            {
                LedPanel.Controls.Remove(control);
                control.Dispose();
            }

            _storeLeds = _storeLedRepository.GetStoreLeds();
            foreach (var led in _storeLeds)
            {
                var lebBox = new HStoreLedControl(led);
                lebBox.Name = led.Name;
                lebBox.Size = new Size(80, 120);
                lebBox.Cursor = Cursors.Hand;
                lebBox.MouseDown += this.ledBox_Click;
                this.LedPanel.Controls.Add(lebBox);
                Hints.Set(lebBox, $"Cliquer pour ajouter un projecteur « {led.Name} » à l'univers");
            }
        }

        /// <summary>Retire tout ce qui appartient au show affiché (avant d'en afficher un autre).</summary>
        private void clearShowUi()
        {
            releaseAllFlashes();
            LiveEffects.StopAll();
            _dragLeader = null;
            _dragOrigins = null;
            _clickedLed = null;
            _isDraggingLeds = false;

            SuspendLayout();
            // Les listes sont partagées avec HChannelControl et les groupes : on les vide sans les remplacer
            foreach (var groupControl in _groupControls.ToList())
            {
                removeGroupControl(groupControl);
            }
            _groupControls.Clear();

            foreach (var ledControl in _ledControls.ToList())
            {
                UniversePanel.Controls.Remove(ledControl);
                ledControl.Dispose();
            }
            _ledControls.Clear();
            _selectedLedControls = new List<HLedControl>();

            foreach (var control in LedPanel.Controls.OfType<Control>().ToList())
            {
                LedPanel.Controls.Remove(control);
                control.Dispose();
            }

            _channelControl.Init(_ledControls, _selectedLedControls, _groupControls);
            _channelControl.LedInfoPanel.Visible = false;
            GroupCommandPanel.Visible = false;
            ResumeLayout();
        }

        private void ShowStore_DocumentReplaced(object sender, EventArgs e)
        {
            if (_restoringUndoStep && _groupPrintsBeforeUndo != null)
            {
                // Annuler / Rétablir : même show, seul ce qui a changé est redessiné
                refreshShowUiInPlace();
                return;
            }

            // Autre show : tout est reconstruit, sans dessiner avant la fin
            using (new DrawingFreeze(UniversePanel, LedPanel))
            {
                clearShowUi();
                loadShowUi();
            }
            FocusManager.ClearFocus(this);
        }

        private void ShowStore_StateChanged(object sender, EventArgs e)
        {
            updateTitle();
        }

        private MetroFramework.Controls.MetroLabel _showTitleLabel;

        /// <summary>
        /// Nom du show dans l'en-tête, à droite du bouton de connexion (« * » = non enregistré).
        /// Le titre natif de MetroForm (Text) serait en partie caché par la barre de menu.
        /// </summary>
        private void updateTitle()
        {
            if (_showTitleLabel == null)
            {
                _showTitleLabel = new MetroFramework.Controls.MetroLabel
                {
                    AutoSize = true,
                    FontSize = MetroFramework.MetroLabelSize.Medium,
                    FontWeight = MetroFramework.MetroLabelWeight.Bold
                };
                Controls.Add(_showTitleLabel);
                _showTitleLabel.BringToFront();
                ComButton.LocationChanged += (s, e) => placeShowTitle();
                ComButton.SizeChanged += (s, e) => placeShowTitle();
            }

            var store = ShowStore.Current;
            _showTitleLabel.Text = $"Show : {store.DisplayName}{(store.IsDirty ? " *" : "")}";
            placeShowTitle();
        }

        private void placeShowTitle()
        {
            if (_showTitleLabel == null) return;
            _showTitleLabel.Location = new Point(
                ComButton.Right + 20,
                ComButton.Top + (ComButton.Height - _showTitleLabel.Height) / 2);
        }

        // ---------------------------------------------------------------- Démarrage

        private void openStartupShow(string startupFile)
        {
            var path = startupFile ?? ShowStore.LastShowFile;
            if (path != null)
            {
                if (File.Exists(path))
                {
                    if (openShowFile(path)) return;
                }
                else
                {
                    StatusNotifier.Show($"Show introuvable : {path}. Un show vide a été ouvert.", isError: true);
                }
            }

            // Show jamais enregistré, interrompu (plantage, coupure) : proposer de le récupérer
            var untitledAutosave = ShowStore.FindNewerAutosave(null);
            if (untitledAutosave != null && tryRecoverAutosave(untitledAutosave, null)) return;

            // Premier démarrage depuis la version MySQL : les données existantes sont reprises
            if (ShowStore.LastShowFile == null && MySqlImporter.IsAvailable)
            {
                try
                {
                    var document = MySqlImporter.Import();
                    var target = uniqueFilePath(Path.Combine(ShowStore.DefaultFolder, "Mon show" + ShowStore.FileExtension));
                    ShowStore.Current.Replace(document, null, isDirty: true);
                    ShowStore.Current.SaveAs(target);
                    StatusNotifier.Show($"Vos données MySQL ont été importées dans « {target} »");
                }
                catch (Exception ex) when (isImportError(ex))
                {
                    ShowStore.Current.NewShow();
                    StatusNotifier.Show($"Import MySQL impossible ({ex.Message}). Un show vide a été ouvert.", isError: true);
                }
            }
            // Sinon : show neuf (document par défaut déjà en place)
        }

        private static string uniqueFilePath(string path)
        {
            if (!File.Exists(path)) return path;
            var directory = Path.GetDirectoryName(path);
            var name = Path.GetFileNameWithoutExtension(path);
            var extension = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                var candidate = Path.Combine(directory, $"{name} {i}{extension}");
                if (!File.Exists(candidate)) return candidate;
            }
        }

        // ---------------------------------------------------------------- Commandes du menu Fichier

        private void newShow()
        {
            if (!confirmDiscardChanges()) return;
            ShowStore.Current.NewShow();
            StatusNotifier.Show("Nouveau show");
        }

        private void openShow()
        {
            if (!confirmDiscardChanges()) return;
            using (var dialog = new OpenFileDialog
            {
                Filter = ShowStore.FileFilter,
                InitialDirectory = currentShowFolder(),
                Title = "Ouvrir un show"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (openShowFile(dialog.FileName))
                {
                    StatusNotifier.Show($"Show « {ShowStore.Current.DisplayName} » ouvert");
                }
            }
        }

        /// <summary>Ouvre un fichier (en proposant de récupérer une sauvegarde automatique plus récente).</summary>
        private bool openShowFile(string path)
        {
            var autosave = ShowStore.FindNewerAutosave(Path.GetFullPath(path));
            if (autosave != null && tryRecoverAutosave(autosave, Path.GetFullPath(path))) return true;

            try
            {
                ShowStore.Current.Open(path);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                MessageBox.Show(messageOwner(), $"Impossible d'ouvrir « {path} » :\n{ex.Message}", "HLight",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private bool tryRecoverAutosave(string autosavePath, string showPath)
        {
            var name = showPath == null ? "Sans titre" : Path.GetFileNameWithoutExtension(showPath);
            var date = File.GetLastWriteTime(autosavePath);
            var answer = MessageBox.Show(messageOwner(),
                $"Des modifications non enregistrées du show « {name} » ont été retrouvées " +
                $"(sauvegarde automatique du {date:dd/MM/yyyy à HH:mm}).\n\nVoulez-vous les récupérer ?",
                "HLight — Récupération", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (answer != DialogResult.Yes)
            {
                ShowStore.Current.DiscardAutosave(autosavePath);
                return false;
            }

            try
            {
                var document = ShowSerializer.Load(autosavePath);
                ShowStore.Current.Replace(document, showPath, isDirty: true);
                StatusNotifier.Show("Modifications récupérées : pensez à enregistrer (Ctrl+S)");
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                MessageBox.Show(messageOwner(), $"La sauvegarde automatique est illisible :\n{ex.Message}", "HLight",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private bool saveShow()
        {
            if (ShowStore.Current.FilePath == null) return saveShowAs();
            try
            {
                ShowStore.Current.Save();
                StatusNotifier.Show($"Show enregistré : {ShowStore.Current.FilePath}");
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                MessageBox.Show(messageOwner(), $"Impossible d'enregistrer le show :\n{ex.Message}", "HLight",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private bool saveShowAs()
        {
            using (var dialog = new SaveFileDialog
            {
                Filter = ShowStore.FileFilter,
                DefaultExt = ShowStore.FileExtension.TrimStart('.'),
                AddExtension = true,
                FileName = ShowStore.Current.DisplayName,
                InitialDirectory = currentShowFolder(),
                Title = "Enregistrer le show sous"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                try
                {
                    ShowStore.Current.SaveAs(dialog.FileName);
                    StatusNotifier.Show($"Show enregistré : {ShowStore.Current.FilePath}");
                    return true;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    MessageBox.Show(messageOwner(), $"Impossible d'enregistrer le show :\n{ex.Message}", "HLight",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }
            }
        }

        private void importFromMySql()
        {
            if (!MySqlImporter.IsAvailable)
            {
                MessageBox.Show(messageOwner(),
                    "La connexion MySQL n'est pas configurée.\n\n" +
                    "Copiez « Database.example.config » en « Database.config » à côté de HLight.exe, " +
                    "renseignez l'utilisateur et le mot de passe, puis relancez l'import.",
                    "HLight — Import MySQL", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!confirmDiscardChanges()) return;

            try
            {
                var document = MySqlImporter.Import();
                ShowStore.Current.Replace(document, null, isDirty: true);
                StatusNotifier.Show($"Données MySQL importées ({document.Leds.Count} LED, {document.Groups.Count} groupes) : enregistrez le show (Ctrl+S)");
            }
            catch (Exception ex) when (isImportError(ex))
            {
                MessageBox.Show(messageOwner(), $"Import MySQL impossible :\n{ex.Message}", "HLight",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static bool isImportError(Exception ex)
        {
            return ex is MySqlException || ex is InvalidOperationException || ex is FormatException
                || ex is IOException || ex is System.Configuration.ConfigurationErrorsException;
        }

        /// <summary>
        /// Modifications non enregistrées : propose de les enregistrer.
        /// Renvoie false si l'utilisateur annule (l'action en cours ne doit pas continuer).
        /// </summary>
        private bool confirmDiscardChanges()
        {
            var store = ShowStore.Current;
            if (!store.IsDirty) return true;

            var answer = MessageBox.Show(messageOwner(),
                $"Enregistrer les modifications du show « {store.DisplayName} » ?",
                "HLight", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (answer == DialogResult.Cancel) return false;
            if (answer == DialogResult.Yes) return saveShow();
            return true;
        }

        private void ControlForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!confirmDiscardChanges())
            {
                e.Cancel = true;
                return;
            }
            // Fermeture voulue sans enregistrer : la copie de secours n'a plus lieu d'être
            if (ShowStore.Current.IsDirty)
            {
                ShowStore.Current.DiscardAutosave(ShowStore.Current.AutosavePath);
            }
        }

        /// <summary>Propriétaire des boîtes de dialogue (aucun tant que la fenêtre n'est pas créée, au démarrage).</summary>
        private IWin32Window messageOwner()
        {
            return IsHandleCreated ? this : null;
        }

        private static string currentShowFolder()
        {
            var path = ShowStore.Current.FilePath;
            var folder = path != null ? Path.GetDirectoryName(path) : ShowStore.DefaultFolder;
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return folder;
        }

        // ---------------------------------------------------------------- Sauvegarde automatique

        /// <summary>
        /// Toutes les minutes, les modifications non enregistrées sont copiées dans un fichier
        /// de secours (« show.hlight.autosave ») : rien n'est perdu en cas de plantage ou de coupure.
        /// </summary>
        private void startAutosave()
        {
            _autosaveTimer = new Timer { Interval = AutosaveIntervalMs };
            _autosaveTimer.Tick += (s, e) =>
            {
                try
                {
                    ShowStore.Current.WriteAutosave();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    if (_autosaveErrorShown) return;
                    _autosaveErrorShown = true;
                    StatusNotifier.Show($"Sauvegarde automatique impossible : {ex.Message}", isError: true);
                }
            };
            _autosaveTimer.Start();
            this.FormClosed += (s, e) => _autosaveTimer.Dispose();
        }
    }
}
