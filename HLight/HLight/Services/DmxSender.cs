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
    ///   0x7E | début (2 octets, LSB d'abord) | longueur (2 octets, LSB d'abord) | données | 0xE7
    /// 'début' est l'index 0-based du premier canal envoyé (canal DMX = début + 1).
    ///
    /// Seule la plage de canaux modifiés depuis la dernière trame est envoyée.
    /// Un univers complet est renvoyé périodiquement par sécurité.
    /// </summary>
    public sealed class DmxSender : IDisposable
    {
        public const int UniverseSize = 512;

        private const byte FrameStart = 0x7E;
        private const byte FrameEnd = 0xE7;
        private const int HeaderSize = 5;
        private const int FullRefreshIntervalMs = 1000;

        private readonly SerialPort _port;
        private readonly object _lock = new object();
        private readonly byte[] _pending = new byte[UniverseSize];
        private readonly byte[] _lastSent = new byte[UniverseSize];
        private readonly byte[] _frame = new byte[HeaderSize + UniverseSize + 1];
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

        private void run()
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
                    Buffer.BlockCopy(snapshot, first, _lastSent, first, last - first + 1);
                    if (full)
                    {
                        forceFull = false;
                        sinceFullRefresh.Restart();
                    }
                }
                catch (TimeoutException)
                {
                    // L'Arduino ne suit pas : une trame a pu être tronquée (elle sera rejetée côté Arduino).
                    // On renverra un univers complet au prochain passage.
                    forceFull = true;
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidOperationException || ex is UnauthorizedAccessException)
                {
                    _running = false;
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
            _frame[HeaderSize + length] = FrameEnd;

            _port.Write(_frame, 0, HeaderSize + length + 1);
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
