using System;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Threading;

namespace HLight.Services
{
    /// <summary>
    /// Envoie l'univers DMX à l'Arduino (DMX master) sur un thread de fond.
    ///
    /// Trame binaire :
    ///   0x7E | début (2 octets, LSB d'abord) | longueur (2 octets, LSB d'abord) | données
    ///        | somme de contrôle (2 octets) | 0xE7
    /// 'début' est l'index 0-based du premier canal envoyé (canal DMX = début + 1).
    /// Somme de contrôle : Fletcher-16 (somme1 puis somme2, modulo 255) de l'en-tête (début, longueur)
    /// et des données. L'Arduino rejette toute trame dont la somme ne correspond pas : des octets
    /// mal alignés (trame tronquée) ne peuvent plus arriver sur les projecteurs.
    ///
    /// Seule la plage de canaux modifiés depuis la dernière trame est envoyée.
    /// Un univers complet est renvoyé périodiquement par sécurité.
    /// Après un envoi expiré (trame tronquée), une pause plus longue que le délai d'abandon de
    /// l'Arduino (100 ms) le remet en attente d'un début de trame avant l'univers complet suivant.
    /// </summary>
    public sealed class DmxSender : IDisposable
    {
        public const int UniverseSize = 512;

        private const byte FrameStart = 0x7E;
        private const byte FrameEnd = 0xE7;
        private const int HeaderSize = 5;
        private const int ChecksumSize = 2;
        private const int FullRefreshIntervalMs = 1000;
        private const int ResyncPauseMs = 150;

        private readonly SerialPort _port;
        private readonly object _lock = new object();
        private readonly byte[] _pending = new byte[UniverseSize];
        private readonly byte[] _lastSent = new byte[UniverseSize];
        private readonly byte[] _frame = new byte[HeaderSize + UniverseSize + ChecksumSize + 1];
        private readonly AutoResetEvent _wake = new AutoResetEvent(false);
        private readonly Thread _thread;
        private volatile bool _running;

        /// <summary>
        /// Levé (sur le thread d'envoi) quand le port devient inutilisable, par exemple si l'Arduino est débranché.
        /// </summary>
        public event Action<Exception> ConnectionLost;

        public DmxSender(string portName, int baudRate)
        {
            _port = new SerialPort(portName, baudRate)
            {
                WriteTimeout = 500
            };
            _port.Open();

            _running = true;
            _thread = new Thread(run)
            {
                IsBackground = true,
                Name = "DMX sender"
            };
            _thread.Start();
        }

        /// <summary>
        /// Met à jour l'univers à envoyer (copié : l'appelant peut réutiliser son tableau).
        /// </summary>
        public void Update(byte[] universe)
        {
            lock (_lock)
            {
                Buffer.BlockCopy(universe, 0, _pending, 0, UniverseSize);
            }
            _wake.Set();
        }

        /// <summary>
        /// Thread d'envoi : une erreur imprévue est notée dans le journal et l'envoi repart
        /// (univers complet), il ne s'arrête jamais en plein show.
        /// </summary>
        private void run()
        {
            while (_running)
            {
                try
                {
                    sendLoop();
                }
                catch (Exception ex) when (!(ex is ThreadAbortException))
                {
                    ErrorHandler.Report("Envoi DMX", ex);
                    DmxLog.Problem($"Erreur imprévue : {ex.Message} · l'envoi repart");
                    Thread.Sleep(ResyncPauseMs);
                }
            }
        }

        private void sendLoop()
        {
            var snapshot = new byte[UniverseSize];
            var sinceFullRefresh = Stopwatch.StartNew();
            var forceFull = true;

            while (_running)
            {
                _wake.WaitOne(FullRefreshIntervalMs);
                if (!_running) break;

                lock (_lock)
                {
                    Buffer.BlockCopy(_pending, 0, snapshot, 0, UniverseSize);
                }

                int first, last;
                var full = forceFull || sinceFullRefresh.ElapsedMilliseconds >= FullRefreshIntervalMs;
                if (full)
                {
                    first = 0;
                    last = UniverseSize - 1;
                }
                else if (!findChangedRange(snapshot, out first, out last))
                {
                    continue;
                }

                try
                {
                    sendFrame(snapshot, first, last - first + 1);
                    DmxLog.Sent(snapshot, first, last - first + 1);
                    Buffer.BlockCopy(snapshot, first, _lastSent, first, last - first + 1);
                    if (full)
                    {
                        forceFull = false;
                        sinceFullRefresh.Restart();
                    }
                }
                catch (TimeoutException)
                {
                    // L'Arduino ne suit pas : la trame a pu partir tronquée. On jette ce qui reste à envoyer,
                    // puis un silence plus long que son délai d'abandon (100 ms) le remet en attente d'un
                    // début de trame : la trame suivante ne peut pas être lue à la suite de la tronquée.
                    // La somme de contrôle rejette de toute façon une trame mal alignée.
                    DmxLog.Problem($"Envoi expiré ({_port.WriteTimeout} ms) : trame peut-être tronquée, pause de {ResyncPauseMs} ms puis univers complet");
                    try
                    {
                        _port.DiscardOutBuffer();
                    }
                    catch (Exception ex) when (ex is IOException || ex is InvalidOperationException)
                    {
                    }
                    Thread.Sleep(ResyncPauseMs);
                    forceFull = true;
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidOperationException || ex is UnauthorizedAccessException)
                {
                    _running = false;
                    DmxLog.Problem($"Liaison perdue : {ex.Message}");
                    ConnectionLost?.Invoke(ex);
                }
            }
        }

        private bool findChangedRange(byte[] snapshot, out int first, out int last)
        {
            first = -1;
            last = -1;
            for (int i = 0; i < UniverseSize; i++)
            {
                if (snapshot[i] != _lastSent[i])
                {
                    if (first < 0) first = i;
                    last = i;
                }
            }
            return first >= 0;
        }

        private void sendFrame(byte[] universe, int start, int length)
        {
            _frame[0] = FrameStart;
            _frame[1] = (byte)(start & 0xFF);
            _frame[2] = (byte)(start >> 8);
            _frame[3] = (byte)(length & 0xFF);
            _frame[4] = (byte)(length >> 8);
            Buffer.BlockCopy(universe, start, _frame, HeaderSize, length);
            // Fletcher-16 de l'en-tête (sans l'octet de début) et des données
            int sum1 = 0, sum2 = 0;
            for (int i = 1; i < HeaderSize + length; i++)
            {
                sum1 += _frame[i];
                if (sum1 >= 255) sum1 -= 255;
                sum2 += sum1;
                if (sum2 >= 255) sum2 -= 255;
            }
            _frame[HeaderSize + length] = (byte)sum1;
            _frame[HeaderSize + length + 1] = (byte)sum2;
            _frame[HeaderSize + length + ChecksumSize] = FrameEnd;

            _port.Write(_frame, 0, HeaderSize + length + ChecksumSize + 1);
        }

        public void Dispose()
        {
            _running = false;
            _wake.Set();
            if (Thread.CurrentThread != _thread)
            {
                _thread.Join(1000);
            }

            try
            {
                if (_port.IsOpen) _port.Close();
            }
            catch (IOException)
            {
                // Port déjà disparu (Arduino débranché) : rien à faire
            }
            _port.Dispose();
            _wake.Dispose();
        }
    }
}
