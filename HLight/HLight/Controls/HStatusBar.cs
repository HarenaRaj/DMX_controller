using HLight.Services;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Barre de statut : état de l'interface DMX (voyant), Blackout, et messages temporaires
    /// qui remplacent les boîtes de dialogue bloquantes pendant le show.
    /// </summary>
    public class HStatusBar : Panel, IThemeable
    {
        private const int MessageDurationMs = 6000;

        private static readonly Color ConnectedColor = Color.FromArgb(46, 160, 67);
        private static readonly Color LostColor = Color.FromArgb(215, 40, 40);
        private static readonly Color BlackoutColor = Color.FromArgb(200, 30, 30);

        private readonly Label _dmxDot;
        private readonly Label _dmxLabel;
        private readonly Label _blackoutLabel;
        private readonly Label _messageLabel;
        private readonly Timer _messageTimer;
        private readonly Timer _blinkTimer;

        private DmxConnectionState _dmxState = DmxConnectionState.Disconnected;
        private bool _messageIsError;

        public HStatusBar()
        {
            Height = 30;

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                Padding = new Padding(6, 0, 0, 0)
            };

            _dmxDot = createLabel("●", new Font("Segoe UI", 12F));
            _dmxLabel = createLabel("", new Font("Segoe UI", 9.5F, FontStyle.Bold));
            _blackoutLabel = createLabel("  BLACKOUT  ", new Font("Segoe UI", 9.5F, FontStyle.Bold));
            _blackoutLabel.BackColor = BlackoutColor;
            _blackoutLabel.ForeColor = Color.White;
            _blackoutLabel.Visible = false;
            _messageLabel = createLabel("", new Font("Segoe UI", 9.5F));

            flow.Controls.Add(_dmxDot);
            flow.Controls.Add(_dmxLabel);
            flow.Controls.Add(_blackoutLabel);
            flow.Controls.Add(_messageLabel);
            Controls.Add(flow);

            _messageTimer = new Timer { Interval = MessageDurationMs };
            _messageTimer.Tick += (s, e) =>
            {
                _messageTimer.Stop();
                _messageLabel.Text = "";
            };

            // Voyant clignotant tant que la connexion est perdue
            _blinkTimer = new Timer { Interval = 500 };
            _blinkTimer.Tick += (s, e) =>
            {
                _dmxDot.ForeColor = _dmxDot.ForeColor == LostColor ? BackColor : LostColor;
            };

            LiveOutput.Changed += LiveOutput_Changed;
            StatusNotifier.MessageShown += ShowMessage;
            SetDmxState(DmxConnectionState.Disconnected, null);
        }

        public void SetDmxState(DmxConnectionState state, string portName)
        {
            _dmxState = state;
            switch (state)
            {
                case DmxConnectionState.Connected:
                    _dmxLabel.Text = $"DMX : connecté ({portName})";
                    break;
                case DmxConnectionState.Reconnecting:
                    _dmxLabel.Text = $"DMX : en attente de {portName} (reconnexion auto)";
                    break;
                default:
                    _dmxLabel.Text = "DMX : déconnecté";
                    break;
            }
            applyColors();
        }

        /// <summary>Message affiché quelques secondes, sans bloquer l'interface.</summary>
        public void ShowMessage(string text, bool isError = false)
        {
            _messageIsError = isError;
            _messageLabel.Text = string.IsNullOrEmpty(text) ? "" : "  " + text;
            applyColors();
            _messageTimer.Stop();
            _messageTimer.Start();
        }

        public void ApplyTheme()
        {
            applyColors();
        }

        private void applyColors()
        {
            var palette = ThemeManager.Palette;
            _blinkTimer.Enabled = _dmxState == DmxConnectionState.Reconnecting;
            switch (_dmxState)
            {
                case DmxConnectionState.Connected:
                    _dmxDot.ForeColor = ConnectedColor;
                    _dmxLabel.ForeColor = ConnectedColor;
                    break;
                case DmxConnectionState.Reconnecting:
                    _dmxDot.ForeColor = LostColor;
                    _dmxLabel.ForeColor = LostColor;
                    break;
                default:
                    _dmxDot.ForeColor = palette.MutedText;
                    _dmxLabel.ForeColor = palette.MutedText;
                    break;
            }
            _messageLabel.ForeColor = _messageIsError ? LostColor : palette.Text;
            _blackoutLabel.BackColor = BlackoutColor;
            _blackoutLabel.ForeColor = Color.White;
            _blackoutLabel.Visible = LiveOutput.Blackout;
        }

        private void LiveOutput_Changed(object sender, EventArgs e)
        {
            _blackoutLabel.Visible = LiveOutput.Blackout;
        }

        private static Label createLabel(string text, Font font)
        {
            return new Label
            {
                Text = text,
                Font = font,
                AutoSize = true,
                Margin = new Padding(0, 5, 6, 0)
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                LiveOutput.Changed -= LiveOutput_Changed;
                StatusNotifier.MessageShown -= ShowMessage;
                _messageTimer.Dispose();
                _blinkTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
