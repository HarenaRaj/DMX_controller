using System;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Services
{
    public enum DmxConnectionState
    {
        /// <summary>Pas de connexion souhaitée.</summary>
        Disconnected,
        /// <summary>Connexion souhaitée mais port absent ou indisponible : nouvel essai chaque seconde.</summary>
        Reconnecting,
        Connected
    }

    /// <summary>
    /// Connexion à l'interface DMX (Arduino) :
    ///  - surveille la liste des ports série (branchement / débranchement) ;
    ///  - se reconnecte automatiquement quand l'Arduino revient ;
    ///  - mémorise le dernier port pour s'y reconnecter au démarrage.
    /// Tous les événements sont levés sur le thread UI. Aucune boîte de dialogue :
    /// l'interface affiche <see cref="State"/> et <see cref="StatusMessage"/>.
    /// </summary>
    public sealed class DmxConnection : IDisposable
    {
        private const int MonitorIntervalMs = 1000;

        private readonly Control _uiOwner;
        private readonly int _baudRate;
        private readonly Timer _monitorTimer;
        private DmxSender _sender;
        private string[] _ports = new string[0];

        public DmxConnectionState State { get; private set; } = DmxConnectionState.Disconnected;

        /// <summary>Port voulu (connecté, ou attendu en mode reconnexion).</summary>
        public string PortName { get; private set; }

        /// <summary>Dernier message à afficher (succès, perte, erreur).</summary>
        public string StatusMessage { get; private set; }

        /// <summary>Le dernier message signale un problème (échec d'ouverture, perte de connexion).</summary>
        public bool StatusIsError { get; private set; }

        public string[] AvailablePorts => _ports;

        public event EventHandler StateChanged;
        public event EventHandler PortsChanged;

        public DmxConnection(Control uiOwner, int baudRate)
        {
            _uiOwner = uiOwner;
            _baudRate = baudRate;
            _ports = readPorts();

            _monitorTimer = new Timer { Interval = MonitorIntervalMs };
            _monitorTimer.Tick += monitorTimer_Tick;
            _monitorTimer.Start();
        }

        /// <summary>Port mémorisé à la dernière connexion réussie, si la reconnexion au démarrage est active.</summary>
        public static string RememberedPort
        {
            get
            {
                var settings = Properties.Settings.Default;
                return settings.DmxAutoConnect && !string.IsNullOrEmpty(settings.DmxLastPort)
                    ? settings.DmxLastPort
                    : null;
            }
        }

        /// <summary>Connexion demandée par l'utilisateur. En cas d'échec, on reste déconnecté.</summary>
        public bool Connect(string portName)
        {
            closeSender();
            PortName = portName;
            if (tryOpen(out var error))
            {
                return true;
            }
            setState(DmxConnectionState.Disconnected, $"Impossible d'ouvrir {portName} : {error}", isError: true);
            return false;
        }

        /// <summary>
        /// Attend le port et s'y connecte dès qu'il est disponible (démarrage, ou après une perte).
        /// </summary>
        public void ConnectWhenAvailable(string portName)
        {
            closeSender();
            PortName = portName;
            if (!_ports.Contains(portName) || !tryOpen(out _))
            {
                setState(DmxConnectionState.Reconnecting, $"En attente de {portName}…");
            }
        }

        /// <summary>Déconnexion demandée par l'utilisateur : plus de reconnexion automatique.</summary>
        public void Disconnect()
        {
            closeSender();
            saveSettings(PortName, autoConnect: false);
            setState(DmxConnectionState.Disconnected, "Interface DMX déconnectée");
        }

        public void Update(byte[] universe)
        {
            if (State == DmxConnectionState.Connected)
            {
                _sender?.Update(universe);
            }
        }

        private bool tryOpen(out string error)
        {
            error = null;
            try
            {
                _sender = new DmxSender(PortName, _baudRate);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                || ex is ArgumentException || ex is InvalidOperationException)
            {
                error = ex.Message;
                _sender = null;
                return false;
            }

            _sender.ConnectionLost += sender_ConnectionLost;
            saveSettings(PortName, autoConnect: true);
            setState(DmxConnectionState.Connected, $"Interface DMX connectée sur {PortName}");
            return true;
        }

        private void sender_ConnectionLost(Exception ex)
        {
            // Levé sur le thread d'envoi : on revient sur le thread UI
            if (_uiOwner.IsDisposed || !_uiOwner.IsHandleCreated) return;
            var sender = _sender;
            _uiOwner.BeginInvoke((Action)(() =>
            {
                if (_sender != sender || State != DmxConnectionState.Connected) return;
                connectionLost(ex.Message);
            }));
        }

        private void connectionLost(string reason)
        {
            closeSender();
            setState(DmxConnectionState.Reconnecting, $"Connexion DMX perdue ({reason}) : reconnexion automatique…", isError: true);
        }

        private void monitorTimer_Tick(object sender, EventArgs e)
        {
            var ports = readPorts();
            if (!ports.SequenceEqual(_ports))
            {
                _ports = ports;
                PortsChanged?.Invoke(this, EventArgs.Empty);
            }

            switch (State)
            {
                case DmxConnectionState.Connected:
                    // Arduino débranché : le port disparaît parfois avant la première erreur d'écriture
                    if (!_ports.Contains(PortName))
                    {
                        connectionLost("port débranché");
                    }
                    break;

                case DmxConnectionState.Reconnecting:
                    // Le port peut apparaître une seconde avant d'être utilisable : on réessaie au tick suivant
                    if (_ports.Contains(PortName))
                    {
                        tryOpen(out _);
                    }
                    break;
            }
        }

        private void closeSender()
        {
            if (_sender == null) return;
            _sender.ConnectionLost -= sender_ConnectionLost;
            _sender.Dispose();
            _sender = null;
        }

        private void setState(DmxConnectionState state, string message, bool isError = false)
        {
            State = state;
            StatusMessage = message;
            StatusIsError = isError;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        private static void saveSettings(string portName, bool autoConnect)
        {
            var settings = Properties.Settings.Default;
            if (!string.IsNullOrEmpty(portName))
            {
                settings.DmxLastPort = portName;
            }
            settings.DmxAutoConnect = autoConnect;
            settings.Save();
        }

        private static string[] readPorts()
        {
            return SerialPort.GetPortNames().Distinct().OrderBy(x => x.Length).ThenBy(x => x).ToArray();
        }

        public void Dispose()
        {
            _monitorTimer.Stop();
            _monitorTimer.Dispose();
            closeSender();
        }
    }
}
