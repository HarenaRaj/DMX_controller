using HLight.Controls;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace HLight.Forms
{
    /// <summary>
    /// Moniteur DMX (menu Outils, Ctrl+D) : les 512 canaux de l'univers et leur valeur en temps réel,
    /// tels que HLight les calcule pour l'interface (Grand Master, Blackout, fondu au noir, effets compris).
    /// Sert à dépanner : un projecteur qui ne réagit pas alors que ses canaux bougent ici, c'est son adresse,
    /// le câble ou l'interface ; des canaux qui ne bougent pas, c'est la configuration dans HLight.
    /// Les raccourcis clavier restent actifs (transmis à la fenêtre principale).
    /// </summary>
    public sealed class DmxMonitorForm : DetachedPanelForm, IThemeable
    {
        private const int RefreshMs = 40;
        private const int StatusEveryTicks = 6;     // ~250 ms
        private const int PatchEveryTicks = 25;     // ~1 s

        private static readonly Font InfoFont = new Font("Segoe UI", 10F);
        private static readonly Font SmallFont = new Font("Segoe UI", 9F);
        private static readonly Color WarningColor = Color.FromArgb(235, 120, 30);

        private readonly Func<byte[]> _universe;
        private readonly Func<IEnumerable<HLedControl>> _leds;
        private readonly DmxConnection _connection;

        private readonly HDmxMonitorGrid _grid;
        private readonly Panel _scroll;
        private readonly Label _statusLabel;
        private readonly Label _infoLabel;
        private readonly Label _summaryLabel;
        private readonly NoFocusButton _freezeButton;
        private readonly NoFocusButton _unitButton;
        private readonly NoFocusButton _patchButton;
        private readonly Timer _timer;
        private bool _frozen;
        private bool _statusWarning;
        private int _ticks;

        public DmxMonitorForm(ControlForm main, Func<byte[]> universe, Func<IEnumerable<HLedControl>> leds, DmxConnection connection, Action showPatch)
            : base(main, "Moniteur DMX")
        {
            _universe = universe;
            _leds = leds;
            _connection = connection;
            MinimumSize = new Size(700, 420);
            Size = new Size(1300, 760);
            Location = centeredOn(main);

            _scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            _grid = new HDmxMonitorGrid { Location = Point.Empty };
            _scroll.Controls.Add(_grid);
            _scroll.Resize += (s, e) => layoutGrid();
            _grid.InfoChanged += (s, e) => updateInfo();

            _summaryLabel = new Label { Dock = DockStyle.Bottom, Height = 22, Font = SmallFont, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            _infoLabel = new Label { Dock = DockStyle.Bottom, Height = 30, Font = InfoFont, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };

            var header = new Panel { Dock = DockStyle.Top, Height = 38 };
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Padding = new Padding(0, 3, 0, 0)
            };
            _unitButton = button("Afficher en %", 120);
            _unitButton.Click += (s, e) =>
            {
                _grid.ShowPercent = !_grid.ShowPercent;
                updateButtons();
                updateInfo();
            };
            _freezeButton = button("Figer", 90);
            _freezeButton.Click += (s, e) => toggleFreeze();
            _patchButton = button("Patch DMX…", 100);
            _patchButton.Click += (s, e) => showPatch?.Invoke();
            buttons.Controls.Add(_patchButton);
            buttons.Controls.Add(_unitButton);
            buttons.Controls.Add(_freezeButton);
            _statusLabel = new Label { Dock = DockStyle.Fill, Font = InfoFont, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            header.Controls.Add(_statusLabel);
            header.Controls.Add(buttons);

            // Ordre d'ancrage : le dernier ajouté se place en premier
            Controls.Add(_scroll);
            Controls.Add(_infoLabel);
            Controls.Add(_summaryLabel);
            Controls.Add(header);

            Hints.Set(_freezeButton, "Figer l'affichage pour lire les valeurs tranquillement\nLa sortie DMX continue normalement");
            Hints.Set(_patchButton, "Patch DMX : conflits d'adresses et adressage automatique (Ctrl+P)");
            Hints.Set(_unitButton, "Valeurs de 0 à 255 (DMX) ou en pourcentage");

            ThemeManager.Apply(this);

            _timer = new Timer { Interval = RefreshMs };
            _timer.Tick += (s, e) => refresh();
            refreshPatch();
            refresh();
            _timer.Start();
        }

        public void ApplyTheme()
        {
            // Appelé une première fois par le constructeur de la fenêtre de base, avant les contrôles
            if (_grid == null) return;
            updateButtons();
            updateStatus();
            _summaryLabel.ForeColor = ThemeManager.Palette.MutedText;
            _grid.Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            base.OnFormClosed(e);
        }

        private void refresh()
        {
            if (!_frozen) _grid.SetValues(_universe());
            _ticks++;
            if (_ticks % PatchEveryTicks == 0) refreshPatch();
            if (_ticks % StatusEveryTicks == 0)
            {
                updateStatus();
                updateInfo();
                updateSummary();
            }
        }

        private void refreshPatch()
        {
            _grid.SetPatch(DmxPatch.Build(_leds() ?? Enumerable.Empty<HLedControl>()));
            updateSummary();
        }

        private void toggleFreeze()
        {
            _frozen = !_frozen;
            updateButtons();
            updateStatus();
        }

        private void layoutGrid()
        {
            var width = _scroll.ClientSize.Width;
            var height = _scroll.ClientSize.Height;
            if (width <= 0 || height <= 0) return;
            // Pas la place pour toutes les lignes : barre de défilement verticale
            if (HDmxMonitorGrid.MinHeightFor(width) > height && !_scroll.VerticalScroll.Visible)
            {
                width -= SystemInformation.VerticalScrollBarWidth;
            }
            _grid.Size = new Size(Math.Max(1, width), Math.Max(height, HDmxMonitorGrid.MinHeightFor(width)));
        }

        private void updateStatus()
        {
            var parts = new List<string>();
            var warning = false;
            if (_frozen) parts.Add("FIGÉ");
            if (_connection.State == DmxConnectionState.Connected)
            {
                parts.Add($"Interface DMX connectée ({_connection.PortName}) : ces valeurs partent vers l'Arduino");
            }
            else
            {
                parts.Add("Interface DMX non connectée : valeurs calculées par HLight, rien n'est envoyé");
                warning = true;
            }
            if (LiveOutput.Blackout)
            {
                parts.Add("Blackout actif");
                warning = true;
            }
            if (LiveOutput.Rest || LiveOutput.RestLevel < 1)
            {
                parts.Add("Fondu au noir");
                warning = true;
            }
            if (LiveOutput.GrandMaster < LiveOutput.MaxLevel)
            {
                parts.Add($"Grand Master {Math.Round(LiveOutput.GrandMaster * 100.0 / LiveOutput.MaxLevel):0} %");
            }
            var text = string.Join(" · ", parts);
            if (_statusLabel.Text != text) _statusLabel.Text = text;
            _statusWarning = warning;
            _statusLabel.ForeColor = _statusWarning ? WarningColor : ThemeManager.Palette.Text;
        }

        private void updateInfo()
        {
            var index = _grid.ShownChannel;
            string text;
            if (index < 0)
            {
                text = "Survolez un canal pour voir sa LED et sa fonction · clic : garder ce canal affiché";
            }
            else
            {
                var value = _grid.ValueAt(index);
                var info = new StringBuilder();
                if (index == _grid.PinnedChannel) info.Append("Canal gardé · ");
                info.Append($"Canal {index + 1} : {value} / 255 ({Math.Round(value * 100 / 255.0):0} %)");
                var owners = _grid.PatchAt(index);
                if (owners == null || owners.Count == 0)
                {
                    info.Append(" · libre (aucune LED)");
                }
                else
                {
                    foreach (var owner in owners)
                    {
                        var fixture = string.IsNullOrEmpty(owner.FixtureName) ? "" : $" ({owner.FixtureName})";
                        info.Append($" · {owner.LedName}{fixture} : {owner.TypeName}, canal {index + 2 - owner.FirstChannel} de la LED ({owner.FirstChannel} à {owner.LastChannel})");
                    }
                    if (DmxPatch.IsConflict(owners)) info.Append(" · CONFLIT : LED différentes sur ce canal, seule la dernière modifiée sort");
                    else if (DmxPatch.IsShared(owners)) info.Append(" · même adresse : LED identiques, même sortie");
                }
                var since = _grid.SinceChangeMs(index);
                info.Append(since < 0 ? " · inchangé depuis l'ouverture" : $" · changé il y a {formatDuration(since)}");
                text = info.ToString();
            }
            if (_infoLabel.Text != text) _infoLabel.Text = text;
        }

        private void updateSummary()
        {
            var patched = 0;
            var conflicts = 0;
            var nonZero = 0;
            var leds = new HashSet<string>();
            for (int i = 0; i < HDmxMonitorGrid.ChannelCount; i++)
            {
                var owners = _grid.PatchAt(i);
                if (owners != null && owners.Count > 0)
                {
                    patched++;
                    foreach (var owner in owners) leds.Add(owner.LedName);
                    if (DmxPatch.IsConflict(owners)) conflicts++;
                }
                if (_grid.ValueAt(i) > 0) nonZero++;
            }
            var text = $"{patched} canaux patchés ({leds.Count} LED) · {HDmxMonitorGrid.ChannelCount - patched} libres · {nonZero} non nuls";
            if (conflicts > 0) text += $" · {conflicts} canaux en conflit (liseré orange)";
            text += " · liseré de couleur : une LED · cadre : valeur qui vient de changer";
            if (_summaryLabel.Text != text) _summaryLabel.Text = text;
            _summaryLabel.ForeColor = conflicts > 0 ? WarningColor : ThemeManager.Palette.MutedText;
        }

        private void updateButtons()
        {
            _unitButton.Text = _grid.ShowPercent ? "Afficher 0 – 255" : "Afficher en %";
            _freezeButton.Text = _frozen ? "Reprendre" : "Figer";
            styleButton(_unitButton, false);
            styleButton(_patchButton, false);
            styleButton(_freezeButton, _frozen);
        }

        private static void styleButton(Button button, bool active)
        {
            var palette = ThemeManager.Palette;
            button.BackColor = active ? ThemeManager.Accent : palette.Surface;
            button.ForeColor = active ? ThemeManager.AccentText : palette.Text;
            button.FlatAppearance.BorderColor = active ? ThemeManager.Accent : palette.Border;
        }

        private static NoFocusButton button(string text, int width)
        {
            return new NoFocusButton
            {
                Text = text,
                Size = new Size(width, 30),
                FlatStyle = FlatStyle.Flat,
                Font = SmallFont,
                Cursor = Cursors.Hand,
                Margin = new Padding(6, 0, 0, 0)
            };
        }

        private static string formatDuration(long ms)
        {
            if (ms < 1000) return $"{ms} ms";
            if (ms < 60000) return $"{ms / 1000.0:0.0} s";
            return $"{ms / 60000} min {ms / 1000 % 60:00} s";
        }

        private Point centeredOn(Form owner)
        {
            var area = Screen.FromControl(owner).WorkingArea;
            var width = Math.Min(Width, area.Width);
            var height = Math.Min(Height, area.Height);
            Size = new Size(width, height);
            var x = owner.Left + (owner.Width - width) / 2;
            var y = owner.Top + (owner.Height - height) / 2;
            return new Point(Math.Max(area.Left, Math.Min(x, area.Right - width)), Math.Max(area.Top, Math.Min(y, area.Bottom - height)));
        }
    }
}
