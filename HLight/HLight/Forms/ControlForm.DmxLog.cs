using HLight.Enums;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Menu Outils : journal DMX (<see cref="DmxLog"/>) de tous les canaux patchés, avec les actions
    /// qui peuvent changer la sortie (lumière principale, Blackout, fondu au noir, connexion).
    /// </summary>
    public partial class ControlForm
    {
        private ToolStripMenuItem _dmxLogMenuItem;
        private MainLightState _loggedMainLight;
        private bool _loggedBlackout, _loggedRest, _loggedMainLightsLifted;

        /// <summary>À construire avant d'appliquer le thème.</summary>
        private void buildToolsMenu()
        {
            outilsToolStripMenuItem.DropDownItems.Clear();

            var monitor = new ToolStripMenuItem("Moniteur DMX…") { ShortcutKeys = KeyboardShortcuts.DmxMonitor };
            monitor.Click += (s, e) => toggleDmxMonitor();
            outilsToolStripMenuItem.DropDownItems.Add(monitor);
            var patch = new ToolStripMenuItem("Patch DMX…") { ShortcutKeys = KeyboardShortcuts.DmxPatch };
            patch.Click += (s, e) => toggleDmxPatch();
            outilsToolStripMenuItem.DropDownItems.Add(patch);
            var stageView = new ToolStripMenuItem("Visualiseur de la scène…") { ShortcutKeys = KeyboardShortcuts.StageView };
            stageView.Click += (s, e) => toggleStageView();
            outilsToolStripMenuItem.DropDownItems.Add(stageView);
            outilsToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            var settings = new ToolStripMenuItem("Paramètres…") { ShortcutKeys = KeyboardShortcuts.Settings, ShortcutKeyDisplayString = "Ctrl+," };
            settings.Click += (s, e) => showSettings();
            outilsToolStripMenuItem.DropDownItems.Add(settings);
            outilsToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());

            _dmxLogMenuItem = new ToolStripMenuItem("Journal DMX");
            _dmxLogMenuItem.Click += (s, e) => toggleDmxLog();
            outilsToolStripMenuItem.DropDownItems.Add(_dmxLogMenuItem);

            var openFolder = new ToolStripMenuItem("Ouvrir le dossier des journaux DMX");
            openFolder.Click += (s, e) => openDmxLogFolder();
            outilsToolStripMenuItem.DropDownItems.Add(openFolder);

            outilsToolStripMenuItem.DropDownOpening += (s, e) => updateDmxLogMenuItem();
            DmxLog.RunningChanged += (s, e) => updateDmxLogMenuItem();
            updateDmxLogMenuItem();

            // Actions notées dans le journal (rien n'est écrit tant qu'il est arrêté)
            LiveMainLights.Changed += (s, e) =>
            {
                if (LiveMainLights.State == _loggedMainLight) return;
                _loggedMainLight = LiveMainLights.State;
                DmxLog.Note($"Lumière principale : {LiveMainLights.GetName(LiveMainLights.State).ToLowerInvariant()} ({LiveMainLights.MemberCount} LED)");
            };
            LiveOutput.Changed += (s, e) =>
            {
                if (LiveOutput.Blackout != _loggedBlackout)
                {
                    _loggedBlackout = LiveOutput.Blackout;
                    DmxLog.Note(LiveOutput.Blackout ? "Blackout activé" : "Blackout désactivé");
                }
                if (LiveOutput.Rest != _loggedRest)
                {
                    _loggedRest = LiveOutput.Rest;
                    DmxLog.Note(LiveOutput.Rest ? "Fondu au noir activé" : "Fondu au noir désactivé");
                }
                if (LiveOutput.MainLightsLifted != _loggedMainLightsLifted)
                {
                    _loggedMainLightsLifted = LiveOutput.MainLightsLifted;
                    if (LiveOutput.Rest) DmxLog.Note(_loggedMainLightsLifted ? "Fondu au noir levé pour la lumière principale" : "Fondu au noir remis sur la lumière principale");
                }
            };
            this.FormClosed += (s, e) => DmxLog.Stop();
        }

        private void updateDmxLogMenuItem()
        {
            if (_dmxLogMenuItem == null) return;
            if (InvokeRequired)
            {
                BeginInvoke((Action)updateDmxLogMenuItem);
                return;
            }
            _dmxLogMenuItem.Checked = DmxLog.IsRunning;
            _dmxLogMenuItem.Text = DmxLog.IsRunning ? "Arrêter le journal DMX" : "Démarrer le journal DMX";
        }

        private void toggleDmxLog()
        {
            if (DmxLog.IsRunning)
            {
                var path = DmxLog.FilePath;
                DmxLog.Stop();
                StatusNotifier.Show($"Journal DMX arrêté : {path}");
                return;
            }

            var labels = new Dictionary<int, string>();
            var patch = new StringBuilder("Canaux surveillés (patch du show) :");
            var owners = new Dictionary<int, List<string>>();
            // Même calcul que HLedControl.WriteDmx (et le moniteur DMX)
            var map = DmxPatch.Build(_ledControls);
            for (int index = 0; index < map.Length; index++)
            {
                if (map[index] == null) continue;
                labels[index] = string.Join(" / ", map[index].GroupBy(x => x.LedName).Select(g => $"{g.Key} · {g.Last().TypeName}"));
                owners[index] = map[index].Select(x => x.LedName).Distinct().ToList();
            }
            foreach (var led in map.Where(x => x != null).SelectMany(x => x).GroupBy(x => x.LedOrder).OrderBy(x => x.Key).Select(x => x.First()))
            {
                patch.Append($"\n  {led.LedName} ({led.FixtureName}) : canaux {led.FirstChannel} à {led.LastChannel}");
            }
            // Canaux partagés par des LED différentes (voulu pour deux projecteurs identiques, sinon conflit)
            var shared = owners.Where(x => x.Value.Count > 1).OrderBy(x => x.Key).ToList();
            if (shared.Count > 0)
            {
                patch.Append("\nCanaux partagés : " + string.Join(", ",
                    shared.GroupBy(x => string.Join(" / ", x.Value))
                        .Select(g => $"{g.Min(x => x.Key) + 1}-{g.Max(x => x.Key) + 1} ({g.Key})")));
            }

            try
            {
                DmxLog.Start(labels, patch.ToString());
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                StatusNotifier.Show($"Impossible de créer le journal DMX : {ex.Message}", isError: true);
                return;
            }
            _loggedMainLight = LiveMainLights.State;
            _loggedBlackout = LiveOutput.Blackout;
            _loggedRest = LiveOutput.Rest;
            DmxLog.Note($"Interface DMX : {_dmxConnection.StatusMessage ?? _dmxConnection.State.ToString()}");
            DmxLog.Note($"Lumière principale : {LiveMainLights.GetName(LiveMainLights.State).ToLowerInvariant()} · Blackout : {(LiveOutput.Blackout ? "oui" : "non")} · Fondu au noir : {(LiveOutput.Rest ? "oui" : "non")}");
            StatusNotifier.Show(_dmxConnection.State == DmxConnectionState.Connected
                ? $"Journal DMX démarré : {DmxLog.FilePath}"
                : "Journal DMX démarré, mais l'interface DMX n'est pas connectée : rien ne sera envoyé");
        }

        private void openDmxLogFolder()
        {
            try
            {
                System.IO.Directory.CreateDirectory(DmxLog.Folder);
                Process.Start("explorer.exe", $"\"{DmxLog.Folder}\"");
            }
            catch (Exception ex)
            {
                StatusNotifier.Show($"Impossible d'ouvrir le dossier : {ex.Message}", isError: true);
            }
        }
    }
}
