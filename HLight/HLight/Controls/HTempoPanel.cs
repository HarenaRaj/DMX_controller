using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Commandes du tempo (dans le panneau Master) : bouton TAP qui clignote à chaque temps,
    /// BPM avec − / +, division du pas, synchro des scènes auto / animations / effets.
    /// </summary>
    public class HTempoPanel : Panel, IThemeable
    {
        private readonly Label _titleLabel;
        private readonly NoFocusButton _tapButton;
        private readonly Label _bpmLabel;
        private readonly NoFocusButton _minusButton;
        private readonly NoFocusButton _plusButton;
        private readonly Dictionary<double, NoFocusButton> _divisionButtons = new Dictionary<double, NoFocusButton>();
        private readonly NoFocusButton _syncButton;
        private readonly Label _hintLabel;
        private readonly Timer _blinkTimer = new Timer { Interval = 90 };
        private bool _blink;

        /// <summary>TAP cliqué (la fenêtre fournit l'heure de l'horloge de sortie).</summary>
        public event EventHandler TapClicked;

        public HTempoPanel(int width)
        {
            Width = width;

            _titleLabel = new Label
            {
                Text = "TEMPO",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Location = new Point(0, 0),
                AutoSize = true
            };
            Controls.Add(_titleLabel);

            var top = 26;
            _tapButton = new NoFocusButton
            {
                Location = new Point(0, top),
                Size = new Size(120, 46),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                Text = $"TAP ({KeyboardShortcuts.KeyName(KeyboardShortcuts.TapTempo)})",
                Cursor = Cursors.Hand
            };
            // Au clic (appui) et non au relâchement : le tap tombe sur le temps
            _tapButton.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) TapClicked?.Invoke(this, EventArgs.Empty);
            };
            Controls.Add(_tapButton);

            _minusButton = smallButton("−", new Point(width - 2 * 34 - 4, top + 8));
            _minusButton.Click += (s, e) => nudge(-1);
            _plusButton = smallButton("+", new Point(width - 34, top + 8));
            _plusButton.Click += (s, e) => nudge(+1);

            _bpmLabel = new Label
            {
                Location = new Point(_tapButton.Right + 6, top),
                Size = new Size(_minusButton.Left - _tapButton.Right - 10, 46),
                Font = new Font("Segoe UI", 15F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };
            Controls.Add(_bpmLabel);

            var divisionTop = _tapButton.Bottom + 8;
            var divisionWidth = (width - 3 * 6) / 4;
            for (int i = 0; i < LiveTempo.Divisions.Length; i++)
            {
                var division = LiveTempo.Divisions[i];
                var button = new NoFocusButton
                {
                    Location = new Point(i * (divisionWidth + 6), divisionTop),
                    Size = new Size(divisionWidth, 28),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 8.5F),
                    Text = LiveTempo.DivisionName(division),
                    Cursor = Cursors.Hand
                };
                button.Click += (s, e) => LiveTempo.Division = division;
                _divisionButtons[division] = button;
                Controls.Add(button);
            }

            _syncButton = new NoFocusButton
            {
                Location = new Point(0, divisionTop + 34),
                Size = new Size(width, 30),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _syncButton.Click += (s, e) => toggleSync();
            Controls.Add(_syncButton);

            _hintLabel = new Label
            {
                Location = new Point(0, _syncButton.Bottom + 4),
                Size = new Size(width, 34),
                Font = new Font("Segoe UI", 8.5F),
                Text = $"Tapez {KeyboardShortcuts.KeyName(KeyboardShortcuts.TapTempo)} en rythme (2 fois ou plus). " +
                       "Un seul tap recale le temps fort."
            };
            Controls.Add(_hintLabel);

            Height = _hintLabel.Bottom;

            _blinkTimer.Tick += (s, e) =>
            {
                _blinkTimer.Stop();
                _blink = false;
                updateTapButton();
            };

            applyHints();
            LiveTempo.Changed += LiveTempo_Changed;
            LiveTempo.Beat += LiveTempo_Beat;
            updateState();
        }

        private NoFocusButton smallButton(string text, Point location)
        {
            var button = new NoFocusButton
            {
                Location = location,
                Size = new Size(30, 30),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Text = text,
                Cursor = Cursors.Hand
            };
            Controls.Add(button);
            return button;
        }

        private static void nudge(int delta)
        {
            var current = LiveTempo.HasTempo ? Math.Round(LiveTempo.Bpm) : 120;
            LiveTempo.SetBpm(current + delta);
        }

        private static void toggleSync()
        {
            if (!LiveTempo.HasTempo && !LiveTempo.Synced)
            {
                // Pas encore de tempo : 120 BPM pour commencer, à ajuster
                LiveTempo.SetBpm(120);
            }
            LiveTempo.Synced = !LiveTempo.Synced;
            StatusNotifier.Show(LiveTempo.Synced
                ? $"Synchro tempo : {LiveTempo.FormatBpm()}, pas de {LiveTempo.DivisionName(LiveTempo.Division)}"
                : "Synchro tempo arrêtée : retour au fader Vitesse");
        }

        public void ApplyTheme()
        {
            _hintLabel.ForeColor = ThemeManager.Palette.MutedText;
            updateState();
        }

        private void applyHints()
        {
            var tap = KeyboardShortcuts.KeyName(KeyboardShortcuts.TapTempo);
            Hints.Set(_tapButton, $"Taper en rythme sur la musique (touche {tap})\nLe bouton clignote à chaque temps");
            Hints.Set(_minusButton, "Tempo − 1 BPM");
            Hints.Set(_plusButton, "Tempo + 1 BPM");
            Hints.Set(_syncButton, $"Scènes auto, animations et effets suivent le tempo\nsinon le fader Vitesse (Maj+{tap})");
            foreach (var entry in _divisionButtons)
            {
                Hints.Set(entry.Value, $"Une scène tous les {LiveTempo.DivisionName(entry.Key)}");
            }
        }

        private void LiveTempo_Changed(object sender, EventArgs e)
        {
            updateState();
        }

        private void LiveTempo_Beat(object sender, EventArgs e)
        {
            _blink = true;
            updateTapButton();
            _blinkTimer.Stop();
            _blinkTimer.Start();
        }

        private void updateTapButton()
        {
            var palette = ThemeManager.Palette;
            _tapButton.BackColor = _blink ? ThemeManager.Accent : palette.Surface;
            _tapButton.ForeColor = _blink ? ThemeManager.AccentText : palette.Text;
            _tapButton.FlatAppearance.BorderColor = LiveTempo.HasTempo ? ThemeManager.Accent : palette.Border;
            _tapButton.FlatAppearance.BorderSize = 2;
        }

        private void updateState()
        {
            var palette = ThemeManager.Palette;
            updateTapButton();
            _bpmLabel.Text = LiveTempo.FormatBpm();
            _bpmLabel.ForeColor = LiveTempo.HasTempo ? palette.Text : palette.MutedText;

            foreach (var button in new[] { _minusButton, _plusButton })
            {
                button.BackColor = palette.Surface;
                button.ForeColor = palette.Text;
                button.FlatAppearance.BorderColor = palette.Border;
            }
            foreach (var entry in _divisionButtons)
            {
                var active = Math.Abs(entry.Key - LiveTempo.Division) < 1e-9;
                var button = entry.Value;
                button.BackColor = active ? ThemeManager.Accent : palette.Surface;
                button.ForeColor = active ? ThemeManager.AccentText : palette.Text;
                button.FlatAppearance.BorderColor = active ? ThemeManager.Accent : palette.Border;
            }

            var on = LiveTempo.Synced;
            _syncButton.Text = on ? "Synchro tempo : ACTIVE" : "Synchro tempo : désactivée (fader Vitesse)";
            _syncButton.BackColor = on ? ThemeManager.Accent : palette.Surface;
            _syncButton.ForeColor = on ? ThemeManager.AccentText : palette.Text;
            _syncButton.FlatAppearance.BorderColor = on ? ThemeManager.Accent : palette.Border;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                LiveTempo.Changed -= LiveTempo_Changed;
                LiveTempo.Beat -= LiveTempo_Beat;
                _blinkTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
