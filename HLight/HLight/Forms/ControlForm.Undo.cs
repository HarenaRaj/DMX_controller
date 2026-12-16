using HLight.Controls;
using HLight.Models;
using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Annuler / Rétablir (Ctrl+Z, Ctrl+Y) : menu Édition, raccourcis, et reconstruction
    /// de l'affichage en gardant la sélection et les valeurs en cours des LED.
    /// </summary>
    public partial class ControlForm
    {
        private UndoHistory _undoHistory;
        private ToolStripMenuItem _editMenu;
        private ToolStripMenuItem _undoMenuItem;
        private ToolStripMenuItem _redoMenuItem;
        private bool _restoringUndoStep;

        /// <summary>Menu « Édition », placé juste après « Fichier » (à construire avant d'appliquer le thème).</summary>
        private void buildEditMenu()
        {
            _editMenu = new ToolStripMenuItem("Édition");

            // Raccourcis affichés seulement : ils sont traités dans ProcessCmdKey pour laisser
            // Ctrl+Z fonctionner normalement dans un champ de saisie
            _undoMenuItem = new ToolStripMenuItem("Annuler") { ShortcutKeyDisplayString = "Ctrl+Z" };
            _undoMenuItem.Click += (s, e) => undo();
            _redoMenuItem = new ToolStripMenuItem("Rétablir") { ShortcutKeyDisplayString = "Ctrl+Y" };
            _redoMenuItem.Click += (s, e) => redo();

            _editMenu.DropDownItems.Add(_undoMenuItem);
            _editMenu.DropDownItems.Add(_redoMenuItem);

            var fileIndex = MenuStrip.Items.IndexOf(fichierToolStripMenuItem);
            MenuStrip.Items.Insert(fileIndex + 1, _editMenu);
            updateUndoMenu();
        }

        /// <summary>À appeler une fois le show de démarrage chargé : il devient le point de départ de l'historique.</summary>
        private void startUndoHistory()
        {
            _undoHistory = new UndoHistory(ShowStore.Current);
            _undoHistory.Changed += (s, e) => updateUndoMenu();
            updateUndoMenu();
        }

        private void updateUndoMenu()
        {
            if (_undoMenuItem == null) return;
            var canUndo = _undoHistory != null && _undoHistory.CanUndo;
            var canRedo = _undoHistory != null && _undoHistory.CanRedo;
            _undoMenuItem.Enabled = canUndo;
            _redoMenuItem.Enabled = canRedo;
            _undoMenuItem.Text = canUndo ? $"Annuler : {shorten(_undoHistory.UndoDescription)}" : "Annuler";
            _redoMenuItem.Text = canRedo ? $"Rétablir : {shorten(_undoHistory.RedoDescription)}" : "Rétablir";
        }

        private static string shorten(string text)
        {
            const int max = 60;
            if (string.IsNullOrEmpty(text)) return "dernière action";
            return text.Length <= max ? text : text.Substring(0, max - 1) + "…";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // F1 : aide, même depuis un champ de saisie
            if (keyData == KeyboardShortcuts.Help)
            {
                showShortcutsHelp();
                return true;
            }
            // Ctrl+L : verrouiller / déverrouiller le show, même depuis un champ de saisie
            if (keyData == ShowLock.Shortcut)
            {
                toggleShowLock();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Z) || keyData == (Keys.Control | Keys.Y)
                || keyData == (Keys.Control | Keys.Shift | Keys.Z))
            {
                // Dans un champ de saisie, Ctrl+Z annule la frappe (comportement habituel)
                if (!FocusManager.IsTextInput(findFocusedControl(this)))
                {
                    if (keyData == (Keys.Control | Keys.Z)) undo();
                    else redo();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void undo()
        {
            if (_undoHistory == null || ShowLock.Refuse("annuler")) return;
            if (!_undoHistory.CanUndo)
            {
                StatusNotifier.Show("Rien à annuler");
                return;
            }
            var description = runUndoStep(_undoHistory.Undo);
            StatusNotifier.Show($"Annulé : {description ?? "dernière action"}");
        }

        private void redo()
        {
            if (_undoHistory == null || ShowLock.Refuse("rétablir")) return;
            if (!_undoHistory.CanRedo)
            {
                StatusNotifier.Show("Rien à rétablir");
                return;
            }
            var description = runUndoStep(_undoHistory.Redo);
            StatusNotifier.Show($"Rétabli : {description ?? "dernière action"}");
        }


        private string runUndoStep(Func<string> step)
        {
            // Un glisser en cours ne doit pas s'appliquer à l'état restauré
            endLedDrag();
            // État que l'affichage représente avant la restauration : sert à ne redessiner que ce qui change
            var document = ShowStore.Current.Document;
            _groupPrintsBeforeUndo = groupFingerprints(document);
            _fixturePrintBeforeUndo = fixtureFingerprint(document);
            _restoringUndoStep = true;
            try
            {
                return step();
            }
            finally
            {
                _restoringUndoStep = false;
                _groupPrintsBeforeUndo = null;
                _fixturePrintBeforeUndo = null;
            }
        }

        // ---------------------------------------------------------------- Mise à jour ciblée de l'affichage

        private Dictionary<Guid, string> _groupPrintsBeforeUndo;
        private string _fixturePrintBeforeUndo;

        /// <summary>
        /// Empreinte de chaque groupe : son contenu, plus le nom de ses LED (affiché dans l'onglet LED).
        /// Empreinte inchangée = le contrôle du groupe est gardé tel quel (animation en cours comprise).
        /// </summary>
        private static Dictionary<Guid, string> groupFingerprints(ShowDocument document)
        {
            var ledNames = new Dictionary<Guid, string>();
            foreach (var led in document.Leds) ledNames[led.Key] = led.Name;

            var prints = new Dictionary<Guid, string>();
            foreach (var group in document.Groups)
            {
                var names = group.LedKeys.Select(k => ledNames.TryGetValue(k, out var name) ? name : "");
                prints[group.Key] = ShowSerializer.Fingerprint(group) + "\u001e" + string.Join("\u001f", names);
            }
            // Partie Mouvements : rechargée avec son groupe (elle n'a pas de contrôle à elle dans la liste)
            foreach (var part in document.Groups.Where(x => x.Parent != null))
            {
                if (prints.TryGetValue(part.Parent.Value, out var parentPrint) && prints.TryGetValue(part.Key, out var partPrint))
                {
                    prints[part.Parent.Value] = parentPrint + "\u001d" + partPrint;
                }
            }
            foreach (var part in document.Groups.Where(x => x.Parent != null)) prints.Remove(part.Key);
            return prints;
        }

        private static string fixtureFingerprint(ShowDocument document)
        {
            return string.Join("\u001f", document.Fixtures.Select(f => $"{f.Id}|{f.Name}|{f.Type}|{f.ChannelCount}"));
        }

        /// <summary>
        /// Annuler / Rétablir : au lieu de tout recréer (≈ 200 ms par groupe et un clignotement),
        /// les LED existantes sont déplacées / renommées sur place et seul le contenu des groupes modifiés
        /// est rechargé. La sélection, les valeurs en cours et les animations en cours restent.
        /// </summary>
        private void refreshShowUiInPlace()
        {
            var document = ShowStore.Current.Document;
            var groupPrintsBefore = _groupPrintsBeforeUndo;
            var groupPrintsAfter = groupFingerprints(document);
            var fixturesChanged = fixtureFingerprint(document) != _fixturePrintBeforeUndo;
            var leds = _ledRepository.GetLedsByUniverseId(_universe.Id);

            // Simple déplacement / renommage de LED : Windows ne redessine que les zones touchées.
            // Contrôles ajoutés, retirés ou rechargés : dessin suspendu puis fait en une fois.
            var structural = fixturesChanged
                || !sameKeys(_ledControls.Select(x => x.Led.Key), leds.Select(x => x.Key))
                || groupPrintsBefore.Count != groupPrintsAfter.Count
                || groupPrintsAfter.Any(x => !groupPrintsBefore.TryGetValue(x.Key, out var print) || print != x.Value);

            using (structural ? new DrawingFreeze(UniversePanel, LedPanel) : null)
            {
                UniversePanel.SuspendLayout();
                GroupPanel.SuspendLayout();

                if (fixturesChanged)
                {
                    fillFixturePalette();
                }

                var replaced = refreshLedControls(leds);
                // LED dont le mode a changé : les groupes doivent pointer vers le nouveau contrôle
                removeDeletedLedsFromGroups(replaced);

                // Groupes : gardés si identiques, contenu rechargé s'ils ont changé (sans recréer
                // le contrôle, coûteux), créés ou retirés s'ils apparaissent / disparaissent
                var existing = new Dictionary<Guid, HGroupControl>();
                foreach (var groupControl in _groupControls) existing[groupControl.Group.Key] = groupControl;

                _groups = _groupRepository.GetGroups();
                var ordered = new List<HGroupControl>();
                foreach (var group in _groups)
                {
                    existing.TryGetValue(group.Key, out var groupControl);
                    existing.Remove(group.Key);
                    if (groupControl == null)
                    {
                        groupControl = addGroupControl(group);
                    }
                    else if (!groupPrintsBefore.TryGetValue(group.Key, out var before)
                        || !groupPrintsAfter.TryGetValue(group.Key, out var after)
                        || before != after)
                    {
                        groupControl.ReloadContent(group, ledControlsOfGroup(group));
                    }
                    ordered.Add(groupControl);
                }
                foreach (var removed in existing.Values)
                {
                    removeGroupControl(removed);
                }

                _groupControls.Clear();
                _groupControls.AddRange(ordered);
                for (int i = 0; i < ordered.Count; i++)
                {
                    GroupPanel.Controls.SetChildIndex(ordered[i], i);
                }

                GroupPanel.ResumeLayout();
                UniversePanel.ResumeLayout();
                refreshGroupShortcuts();

                initChannel();
                if (_selectedLedControls.Count == 0) _channelControl.LedInfoPanel.Visible = false;
            }
        }

        /// <summary>LED de l'univers : supprimées, ajoutées, ou mises à jour sur place (nom, adresse, position).</summary>
        private static bool sameKeys(IEnumerable<Guid> first, IEnumerable<Guid> second)
        {
            return new HashSet<Guid>(first).SetEquals(second);
        }

        /// <returns>Contrôles remplacés (LED dont le modèle / mode a changé), déjà retirés et libérés.</returns>
        private List<HLedControl> refreshLedControls(List<Models.Led> leds)
        {
            var replaced = new List<HLedControl>();
            var wanted = new HashSet<Guid>(leds.Select(x => x.Key));

            foreach (var ledControl in _ledControls.Where(x => !wanted.Contains(x.Led.Key)).ToList())
            {
                UniversePanel.Controls.Remove(ledControl);
                _ledControls.Remove(ledControl);
                ledControl.Dispose();
            }

            var existing = new Dictionary<Guid, HLedControl>();
            foreach (var ledControl in _ledControls) existing[ledControl.Led.Key] = ledControl;

            foreach (var led in leds)
            {
                if (!existing.TryGetValue(led.Key, out var ledControl))
                {
                    insertLedInUniverseControl(led);
                    continue;
                }
                if (ledControl.Led.StoreLed?.Id != led.StoreLed?.Id)
                {
                    // Autre modèle (mode DMX) : d'autres canaux, le contrôle est recréé
                    replaceLedControl(ledControl, led);
                    replaced.Add(ledControl);
                    continue;
                }
                // Valeurs des canaux non touchées : la LED garde ce qu'elle affiche en ce moment
                if (ledControl.Led.Name != led.Name) ledControl.ChangeName(led.Name);
                if (ledControl.Led.ChannelBegin != led.ChannelBegin) ledControl.ChangeChannel(led.ChannelBegin);
                ledControl.Led.PositionX = led.PositionX;
                ledControl.Led.PositionY = led.PositionY;
                var location = new Point(led.PositionX, led.PositionY);
                if (ledControl.Location != location) ledControl.Location = location;
            }
            _leds = leds;
            return replaced;
        }

        /// <summary>Recrée le contrôle d'une LED (nouveaux canaux) à la même place dans la liste et à l'écran.</summary>
        private void replaceLedControl(HLedControl old, Models.Led led)
        {
            var index = _ledControls.IndexOf(old);
            var zOrder = UniversePanel.Controls.GetChildIndex(old);
            insertLedInUniverseControl(led);
            var created = _ledControls[_ledControls.Count - 1];
            _ledControls.RemoveAt(_ledControls.Count - 1);
            _ledControls[index] = created;

            UniversePanel.Controls.Remove(old);
            UniversePanel.Controls.SetChildIndex(created, Math.Min(zOrder, UniversePanel.Controls.Count - 1));
            created.SetSelected(old.IsSelected);
            old.Dispose();
        }

        /// <summary>Crée le contrôle d'un groupe avec ses LED (à la fin de la liste des groupes).</summary>
        private HGroupControl addGroupControl(Group group)
        {
            insertGroupInGroupPanel(ledControlsOfGroup(group), group);
            return _groupControls.Last();
        }

        /// <summary>
        /// LED supprimées de l'univers : le show les a déjà retirées des groupes et des scènes,
        /// les groupes concernés rechargent leur contenu (sinon le nom restait affiché dans l'onglet LED).
        /// </summary>
        private void removeDeletedLedsFromGroups(ICollection<HLedControl> deleted)
        {
            var affected = _groupControls.Where(x => x.LedControls.Any(deleted.Contains)).ToList();
            if (affected.Count == 0) return;

            var groups = _groupRepository.GetGroups().ToDictionary(x => x.Key);
            foreach (var groupControl in affected)
            {
                if (groups.TryGetValue(groupControl.Group.Key, out var group))
                {
                    groupControl.ReloadContent(group, ledControlsOfGroup(group));
                }
            }
        }

        private List<HLedControl> ledControlsOfGroup(Group group)
        {
            var groupLeds = new HashSet<Guid>(_groupRepository.GetLedInGroup(group.Key).Select(x => x.Key));
            return _ledControls.Where(x => groupLeds.Contains(x.Led.Key)).ToList();
        }

        private void removeGroupControl(HGroupControl groupControl)
        {
            groupControl.EndAllFlashes();
            groupControl.TimerAnimation.Stop();
            groupControl.TimerSpeed.Stop();
            GroupPanel.Controls.Remove(groupControl);
            _groupControls.Remove(groupControl);
            groupControl.Dispose();
        }
    }
}
