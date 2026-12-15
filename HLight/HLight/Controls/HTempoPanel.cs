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
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            // Couleurs ⇄ Lyres sans passer par un groupe : le tap vaut alors pour toutes leurs animations
            _titleLabel.Click += (s, e) =>
            {
                var clock = LiveTempo.Target == LiveTempo.Colors ? LiveTempo.Movements : LiveTempo.Colors;
                LiveTempo.SetTarget(clock, all: true);
                StatusNotifier.Show($"Tempo {clock.Name} : le tap règle toutes les animations {(clock == LiveTempo.Colors ? "des couleurs" : "des lyres")}");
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
            for (int i = 0; i < TempoClock.Divisions.Length; i++)
            {
                var division = TempoClock.Divisions[i];
                var button = new NoFocusButton
                {
                    Location = new Point(i * (divisionWidth + 6), divisionTop),
                    Size = new Size(divisionWidth, 28),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 8.5F),
                    Text = TempoClock.DivisionName(division),
                    Cursor = Cursors.Hand
                };
                button.Click += (s, e) => LiveTempo.Target.Division = division;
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
            foreach (var clock in LiveTempo.Clocks)
            {
                clock.Changed += LiveTempo_Changed;
                clock.Beat += LiveTempo_Beat;
            }
            LiveTempo.TargetChanged += LiveTempo_TargetChanged;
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
            var current = LiveTempo.Target.HasTempo ? Math.Round(LiveTempo.Target.Bpm) : 120;
            LiveTempo.Target.SetBpm(current + delta);
        }

        private static void toggleSync()
        {
            if (!LiveTempo.Target.HasTempo && !LiveTempo.Target.Synced)
            {
                // Pas encore de tempo : 120 BPM pour commencer, à ajuster
                LiveTempo.Target.SetBpm(120);
            }
            LiveTempo.Target.Synced = !LiveTempo.Target.Synced;
            StatusNotifier.Show(LiveTempo.Target.Synced
                ? $"Synchro tempo {LiveTempo.Target.Name} : {LiveTempo.Target.FormatBpm()}, pas de {TempoClock.DivisionName(LiveTempo.Target.Division)}"
                : $"Synchro tempo {LiveTempo.Target.Name} arrêtée : retour au fader Vitesse");
        }

        public void ApplyTheme()
        {
            _hintLabel.ForeColor = ThemeManager.Palette.MutedText;
            updateState();
        }

        private void applyHints()
        {
            var tap = KeyboardShortcuts.KeyName(KeyboardShortcuts.TapTempo);
            Hints.Set(_tapButton, $"Taper en rythme sur la musique (touche {tap})\nLe bouton clignote à chaque temps\n" +
                "Deux tempos : Couleurs et Lyres. Cliquez dans la partie Couleurs ou Lyres d'un groupe\npour choisir celui que le tap règle");
            Hints.Set(_titleLabel, "Clic : passer du tempo Couleurs au tempo Lyres (ou l'inverse)\n" +
                "Le tap règle alors toutes les animations des couleurs (ou des lyres) en cours\n" +
                "Un clic dans une partie de groupe revient à cette seule partie");
            Hints.Set(_minusButton, "Tempo − 1 BPM");
            Hints.Set(_plusButton, "Tempo + 1 BPM");
            Hints.Set(_syncButton, $"Scènes auto, animations et effets suivent le tempo\nsinon le fader Vitesse (Maj+{tap})");
            foreach (var entry in _divisionButtons)
            {
                Hints.Set(entry.Value, $"Une scène tous les {TempoClock.DivisionName(entry.Key)}");
            }
        }

        private void LiveTempo_Changed(object sender, EventArgs e)
        {
            if (sender == LiveTempo.Target) updateState();
        }

        /// <summary>Partie Couleurs ↔ Lyres : le panneau montre et règle l'autre tempo.</summary>
        private void LiveTempo_TargetChanged(object sender, EventArgs e)
        {
            _blink = false;
            updateState();
        }

        private void LiveTempo_Beat(object sender, EventArgs e)
        {
            if (sender != LiveTempo.Target) return;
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
            _tapButton.FlatAppearance.BorderColor = LiveTempo.Target.HasTempo ? ThemeManager.Accent : palette.Border;
            _tapButton.FlatAppearance.BorderSize = 2;
        }

        private void updateState()
        {
            var palette = ThemeManager.Palette;
            var title = $"TEMPO · {LiveTempo.Target.Name.ToUpperInvariant()} ⇄";
            if (_titleLabel.Text != title) _titleLabel.Text = title;
            var hint = LiveTempo.TargetsAll
                ? $"Toutes les animations {(LiveTempo.Target == LiveTempo.Colors ? "des couleurs" : "des lyres")} suivent ce tempo. " +
                  "Clic sur le titre : l'autre tempo."
                : $"Tapez {KeyboardShortcuts.KeyName(KeyboardShortcuts.TapTempo)} en rythme (2 fois ou plus). " +
                  "Un seul tap recale le temps fort.";
            if (_hintLabel.Text != hint) _hintLabel.Text = hint;
            updateTapButton();
            _bpmLabel.Text = LiveTempo.Target.FormatBpm();
            _bpmLabel.ForeColor = LiveTempo.Target.HasTempo ? palette.Text : palette.MutedText;

            foreach (var button in new[] { _minusButton, _plusButton })
            {
                button.BackColor = palette.Surface;
                button.ForeColor = palette.Text;
                button.FlatAppearance.BorderColor = palette.Border;
            }
            foreach (var entry in _divisionButtons)
            {
                var active = Math.Abs(entry.Key - LiveTempo.Target.Division) < 1e-9;
                var button = entry.Value;
                button.BackColor = active ? ThemeManager.Accent : palette.Surface;
                button.ForeColor = active ? ThemeManager.AccentText : palette.Text;
                button.FlatAppearance.BorderColor = active ? ThemeManager.Accent : palette.Border;
            }

            var on = LiveTempo.Target.Synced;
            _syncButton.Text = on ? "Synchro tempo : ACTIVE" : "Synchro tempo : désactivée (fader Vitesse)";
            _syncButton.BackColor = on ? ThemeManager.Accent : palette.Surface;
            _syncButton.ForeColor = on ? ThemeManager.AccentText : palette.Text;
            _syncButton.FlatAppearance.BorderColor = on ? ThemeManager.Accent : palette.Border;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var clock in LiveTempo.Clocks)
                {
                    clock.Changed -= LiveTempo_Changed;
                    clock.Beat -= LiveTempo_Beat;
                }
                LiveTempo.TargetChanged -= LiveTempo_TargetChanged;
                _blinkTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
