using HLight.Controls;
using HLight.Enums;
using HLight.Models;
using HLight.Services;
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
    /// sauvegarde automatique de secours.
    /// </summary>
    public partial class ControlForm
    {
        private Timer _autosaveTimer;
        private AutosaveOptions _autosaveOptions;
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
                startLyreDark(led);
                insertLedInUniverseControl(led);
            }

            foreach (var group in _groups)
            {
                addGroupControl(group);
            }
            ResumeLayout();
        }

        /// <summary>
        /// Lyre à l'ouverture du show : couleur éteinte (et non le blanc enregistré) et zoom au maximum (255),
        /// jusqu'à ce qu'une scène ou une animation la règle. Le show n'est pas marqué modifié.
        /// </summary>
        private static void startLyreDark(Led led)
        {
            if (led?.Channels == null || !led.Channels.Any(x => x.Type == ChannelType.Pan || x.Type == ChannelType.Tilt)) return;
            void set(ChannelType type, int value)
            {
                foreach (var channel in led.Channels.Where(x => x.Type == type)) channel.Value = value;
            }
            var hasRgb = led.Channels.Any(x => x.Type == ChannelType.Red || x.Type == ChannelType.Green || x.Type == ChannelType.Blue);
            if (hasRgb)
            {
                foreach (var type in new[] { ChannelType.Red, ChannelType.Green, ChannelType.Blue, ChannelType.White,
                    ChannelType.ColorTemperature, ChannelType.ColorMacro })
                {
                    set(type, 0);
                }
            }
            // Mode HSI (pas de R/V/B) : l'intensité joue le rôle du Dimmer
            else if (led.Channels.Any(x => x.Type == ChannelType.Hue)) set(ChannelType.Dimmer, 0);
            set(ChannelType.Zoom, 255);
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
            // Un seul bouton par projecteur : ses autres modes DMX (lyre HSI) se choisissent
            // ensuite dans la liste « Mode » du panneau des canaux, la LED sélectionnée
            foreach (var led in _storeLeds.Where(x => LedModes.Of(x.Type)[0] == x.Type))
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
            _showTitleLabel.Text = $"Show : {store.DisplayName}{(store.IsDirty ? " *" : "")}{(ShowLock.IsLocked ? "  🔒" : "")}";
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

            // Sinon : show neuf (document par défaut déjà en place)
        }


        // ---------------------------------------------------------------- Commandes du menu Fichier

        private void newShow()
        {
            if (ShowLock.Refuse("créer un nouveau show")) return;
            if (!confirmDiscardChanges()) return;
            ShowStore.Current.NewShow();
            StatusNotifier.Show("Nouveau show");
        }

        private void openShow()
        {
            if (ShowLock.Refuse("ouvrir un autre show")) return;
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
        /// Sauvegarde automatique régulière (réglée dans les Paramètres) des modifications non enregistrées :
        /// copie de secours (« show.hlight.autosave », proposée après un plantage) ou enregistrement direct
        /// du show, plus une version horodatée dans Documents\HLight\Sauvegardes.
        /// </summary>
        private void startAutosave()
        {
            _autosaveTimer = new Timer();
            _autosaveTimer.Tick += (s, e) => runAutosave();
            applyAutosaveOptions(AutosaveSettings.Load());
            this.FormClosed += (s, e) => _autosaveTimer.Dispose();
        }

        /// <summary>Nouveaux réglages : intervalle et marche / arrêt pris en compte tout de suite.</summary>
        private void applyAutosaveOptions(AutosaveOptions options)
        {
            _autosaveOptions = options;
            _autosaveTimer.Stop();
            _autosaveTimer.Interval = Math.Max(AutosaveSettings.MinMinutes, options.Minutes) * 60 * 1000;
            if (options.Enabled) _autosaveTimer.Start();
        }

        private void runAutosave()
        {
            var store = ShowStore.Current;
            var options = _autosaveOptions;
            if (options == null || !options.Enabled || !store.IsDirty) return;
            try
            {
                // Version d'abord : l'état d'avant reste disponible même si le show est écrasé
                if (options.Versions > 0) AutosaveSettings.WriteVersion(store.Document, store.DisplayName, options.Versions);
                if (options.SaveShow && store.FilePath != null)
                {
                    store.Save();
                    StatusNotifier.Show($"Show enregistré automatiquement à {DateTime.Now:HH:mm}");
                }
                else
                {
                    store.WriteAutosave();
                }
                _autosaveErrorShown = false;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                || ex is System.Runtime.Serialization.SerializationException || ex is InvalidOperationException)
            {
                AppLog.Error("Sauvegarde automatique", ex);
                if (_autosaveErrorShown) return;
                _autosaveErrorShown = true;
                StatusNotifier.Show($"Sauvegarde automatique impossible : {ex.Message}", isError: true);
            }
        }
    }
}
