using HLight.Forms;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Menu Outils : moniteur DMX (Ctrl+D), les 512 canaux de l'univers en temps réel, et patch DMX (Ctrl+P),
    /// conflits d'adresses et adressage automatique.
    /// </summary>
    public partial class ControlForm
    {
        private DmxMonitorForm _dmxMonitor;
        private DmxPatchForm _dmxPatch;

        /// <summary>Ouvre le moniteur DMX, le ramène devant s'il est caché, le ferme s'il est déjà au premier plan.</summary>
        private void toggleDmxMonitor()
        {
            if (_dmxMonitor != null && !_dmxMonitor.IsDisposed)
            {
                if (Form.ActiveForm == _dmxMonitor)
                {
                    _dmxMonitor.Close();
                }
                else
                {
                    if (_dmxMonitor.WindowState == FormWindowState.Minimized) _dmxMonitor.WindowState = FormWindowState.Normal;
                    _dmxMonitor.Activate();
                }
                return;
            }

            _dmxMonitor = new DmxMonitorForm(this, () => _dmxUniverse, () => _ledControls, _dmxConnection, showDmxPatch);
            _dmxMonitor.FormClosed += (s, e) => _dmxMonitor = null;
            _dmxMonitor.Show(this);
        }

        /// <summary>Ouvre le patch DMX, le ramène devant s'il est caché, le ferme s'il est déjà au premier plan.</summary>
        private void toggleDmxPatch()
        {
            if (_dmxPatch != null && !_dmxPatch.IsDisposed && Form.ActiveForm == _dmxPatch)
            {
                _dmxPatch.Close();
                return;
            }
            showDmxPatch();
        }

        private void showDmxPatch()
        {
            if (_dmxPatch != null && !_dmxPatch.IsDisposed)
            {
                if (_dmxPatch.WindowState == FormWindowState.Minimized) _dmxPatch.WindowState = FormWindowState.Normal;
                _dmxPatch.Activate();
                return;
            }
            _dmxPatch = new DmxPatchForm(this, () => _ledControls, applyDmxAddresses);
            _dmxPatch.FormClosed += (s, e) => _dmxPatch = null;
            _dmxPatch.Show(this);
        }

        /// <summary>
        /// Paramètres (Outils, Ctrl+,) : port et vitesse de l'interface DMX, sauvegarde automatique. Appliqués tout de suite :
        /// une liaison en cours repart avec le nouveau port ou la nouvelle vitesse.
        /// </summary>
        private void showSettings()
        {
            releaseAllFlashes();
            var currentPort = _dmxConnection.PortName ?? DmxConnection.LastPort;
            var autoConnect = _dmxConnection.State != DmxConnectionState.Disconnected || DmxConnection.AutoConnect;
            using (var form = new SettingsForm(_dmxConnection.AvailablePorts, currentPort, _dmxConnection.BaudRate, autoConnect, _autosaveOptions ?? AutosaveSettings.Load()))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;

                Properties.Settings.Default.DmxBaudRate = form.BaudRate;
                DmxConnection.RememberPort(form.Port, form.AutoConnect);
                AutosaveSettings.Save(form.Autosave);
                applyAutosaveOptions(form.Autosave);

                var portChanged = form.Port != null && form.Port != _dmxConnection.PortName;
                if (form.Port != null) selectPort(form.Port);
                if (portChanged && _dmxConnection.State != DmxConnectionState.Disconnected)
                {
                    // Liaison en cours : sur le nouveau port, à la nouvelle vitesse
                    _dmxConnection.ChangeBaudRate(form.BaudRate);
                    _dmxConnection.ConnectWhenAvailable(form.Port);
                }
                else
                {
                    _dmxConnection.ChangeBaudRate(form.BaudRate);
                }
                var autosave = form.Autosave.Enabled
                    ? $"sauvegarde automatique toutes les {form.Autosave.Minutes} min ({(form.Autosave.SaveShow ? "enregistrement du show" : "copie de secours")})"
                    : "sauvegarde automatique arrêtée";
                StatusNotifier.Show($"Paramètres enregistrés · interface DMX {form.Port ?? "sans port"} à {form.BaudRate} bauds · {autosave}");
            }
        }

        /// <summary>Nouvelles adresses (clé de la LED → premier canal), en une seule étape Annuler.</summary>
        private void applyDmxAddresses(IDictionary<Guid, int> addresses, string description)
        {
            if (addresses == null || addresses.Count == 0) return;
            if (ShowLock.Refuse("changer les adresses DMX")) return;
            using (ShowStore.Current.BeginChange(description))
            {
                foreach (var ledControl in _ledControls.Where(x => !x.IsDisposed && addresses.ContainsKey(x.Led.Key)).ToList())
                {
                    var address = addresses[ledControl.Led.Key];
                    ledControl.ChangeChannel(address);
                    _ledRepository.UpdateChannelNumber(ledControl.Led.Key, address);
                }
            }
            // Panneau de la LED sélectionnée : sa nouvelle adresse
            if (_selectedLedControls.Any(x => addresses.ContainsKey(x.Led.Key)))
            {
                _channelControl.Init(_ledControls, _selectedLedControls, _groupControls);
            }
            StatusNotifier.Show(addresses.Count == 1
                ? "Adresse changée : réglez-la aussi sur le projecteur"
                : $"{addresses.Count} LED réadressées : réglez les nouvelles adresses sur les projecteurs");
        }
    }
}
