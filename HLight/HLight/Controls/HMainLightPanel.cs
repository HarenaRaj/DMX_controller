using HLight.Repositories;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Commandes de la lumière principale (dans le panneau Master) : état froid / chaud / éteint,
    /// fader d'intensité, ajout ou retrait des LED sélectionnées.
    /// </summary>
    public class HMainLightPanel : Panel, IThemeable
    {
        private readonly Label _titleLabel;
        private readonly Dictionary<MainLightState, NoFocusButton> _stateButtons = new Dictionary<MainLightState, NoFocusButton>();
        private readonly HLevelFader _levelFader;
        private readonly NoFocusButton _addButton;
        private readonly NoFocusButton _removeButton;
        private readonly LinkLabel _infoLabel;
        private bool _updating;

        /// <summary>« Ajouter la sélection » cliqué (la fenêtre connaît les LED sélectionnées).</summary>
        public event EventHandler AddSelectionClicked;

        /// <summary>« Retirer la sélection » cliqué.</summary>
        public event EventHandler RemoveSelectionClicked;

        /// <summary>Lien « Sélectionner » cliqué : sélectionner les LED principales.</summary>
        public event EventHandler SelectMembersClicked;

        public HMainLightPanel(int width)
        {
            Width = width;

            _titleLabel = new Label
            {
                Text = "LUMIÈRE PRINCIPALE",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Location = new Point(0, 0),
                AutoSize = true
            };
            Controls.Add(_titleLabel);

            var top = 26;
            var states = new[] { MainLightState.Cool, MainLightState.Warm, MainLightState.Off };
            var keys = new[] { KeyboardShortcuts.MainLightCool, KeyboardShortcuts.MainLightWarm, KeyboardShortcuts.MainLightOff };
            var buttonWidth = (width - 2 * 6) / 3;
            for (int i = 0; i < states.Length; i++)
            {
                var state = states[i];
                var button = new NoFocusButton
                {
                    Location = new Point(i * (buttonWidth + 6), top),
                    Size = new Size(buttonWidth, 38),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                    Text = $"{LiveMainLights.GetName(state)} ({KeyboardShortcuts.KeyName(keys[i])})",
                    Cursor = Cursors.Hand
                };
                button.Click += (s, e) => LiveMainLights.State = state;
                _stateButtons[state] = button;
                Controls.Add(button);
            }

            _levelFader = new HLevelFader
            {
                Location = new Point(0, top + 46),
                Size = new Size(width, 30),
                Maximum = LiveMainLights.MaxLevel,
                Value = LiveMainLights.Level
            };
            _levelFader.ValueChanged += (s, e) =>
            {
                if (!_updating) LiveMainLights.Level = _levelFader.Value;
            };
            Controls.Add(_levelFader);

            var halfWidth = (width - 6) / 2;
            _addButton = new NoFocusButton
            {
                Location = new Point(0, _levelFader.Bottom + 8),
                Size = new Size(halfWidth, 30),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F),
                Text = "+ Ajouter la sélection",
                Cursor = Cursors.Hand
            };
            _addButton.Click += (s, e) => AddSelectionClicked?.Invoke(this, EventArgs.Empty);
            Controls.Add(_addButton);

            _removeButton = new NoFocusButton
            {
                Location = new Point(halfWidth + 6, _levelFader.Bottom + 8),
                Size = new Size(width - halfWidth - 6, 30),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F),
                Text = "− Retirer la sélection",
                Cursor = Cursors.Hand
            };
            _removeButton.Click += (s, e) => RemoveSelectionClicked?.Invoke(this, EventArgs.Empty);
            Controls.Add(_removeButton);

            _infoLabel = new LinkLabel
            {
                Location = new Point(0, _addButton.Bottom + 4),
                Size = new Size(width, 20),
                Font = new Font("Segoe UI", 8.5F),
                LinkBehavior = LinkBehavior.HoverUnderline
            };
            _infoLabel.LinkClicked += (s, e) => SelectMembersClicked?.Invoke(this, EventArgs.Empty);
            Controls.Add(_infoLabel);

            Height = _infoLabel.Bottom;

            applyHints();
            LiveMainLights.Changed += LiveMainLights_Changed;
            LiveMainLights.MembersChanged += LiveMainLights_Changed;
            updateState();
        }

        public void ApplyTheme()
        {
            _infoLabel.ForeColor = ThemeManager.Palette.MutedText;
            _infoLabel.LinkColor = ThemeManager.Accent;
            _infoLabel.ActiveLinkColor = ThemeManager.Accent;
            updateState();
        }

        private void applyHints()
        {
            Hints.Set(_stateButtons[MainLightState.Cool], $"Lumière principale en blanc froid (touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.MainLightCool)})");
            Hints.Set(_stateButtons[MainLightState.Warm], $"Lumière principale en blanc chaud (touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.MainLightWarm)})");
            Hints.Set(_stateButtons[MainLightState.Off], $"Éteindre la lumière principale (touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.MainLightOff)})");
            Hints.Set(_levelFader, "Intensité de la lumière principale\n" +
                $"{KeyboardShortcuts.KeyName(KeyboardShortcuts.MainLightUp)} / {KeyboardShortcuts.KeyName(KeyboardShortcuts.MainLightDown)} : + / − 10 %");
            Hints.Set(_addButton, "Les LED sélectionnées deviennent lumière principale :\nelles ignorent alors scènes, animations et effets");
            Hints.Set(_removeButton, "Les LED sélectionnées redeviennent des LED normales\n(scènes, animations, effets)");
        }

        private void LiveMainLights_Changed(object sender, EventArgs e)
        {
            updateState();
        }

        private void updateState()
        {
            var palette = ThemeManager.Palette;
            var mainLights = MainLightRepository.GetInstance();
            foreach (var entry in _stateButtons)
            {
                var active = LiveMainLights.State == entry.Key;
                var button = entry.Value;
                // Bouton actif : rempli de la teinte du blanc choisi (accent pour Éteint)
                var color = entry.Key == MainLightState.Cool ? LiveMainLights.ToColor(mainLights.GetCool())
                    : entry.Key == MainLightState.Warm ? LiveMainLights.ToColor(mainLights.GetWarm())
                    : ThemeManager.Accent;
                button.BackColor = active ? color : palette.Surface;
                button.ForeColor = !active ? palette.Text
                    : entry.Key == MainLightState.Off ? ThemeManager.AccentText
                    : Color.FromArgb(30, 30, 30);
                button.FlatAppearance.BorderColor = active ? (entry.Key == MainLightState.Off ? ThemeManager.Accent : darker(color)) : palette.Border;
                button.FlatAppearance.BorderSize = active ? 2 : 1;
            }

            _updating = true;
            _levelFader.Value = LiveMainLights.Level;
            _updating = false;
            _levelFader.Caption = $"Intensité {LiveMainLights.LevelPercent} %";

            foreach (var button in new[] { _addButton, _removeButton })
            {
                button.BackColor = palette.Surface;
                button.ForeColor = palette.Text;
                button.FlatAppearance.BorderColor = palette.Border;
            }

            var count = LiveMainLights.MemberCount;
            if (count == 0)
            {
                _infoLabel.Text = "Aucune LED : sélectionnez-en puis « Ajouter »";
                _infoLabel.LinkArea = new LinkArea(0, 0);
            }
            else
            {
                var text = count == 1 ? "1 LED principale" : $"{count} LED principales";
                const string link = "Sélectionner";
                _infoLabel.Text = $"{text} · {link}";
                _infoLabel.LinkArea = new LinkArea(_infoLabel.Text.Length - link.Length, link.Length);
            }
        }

        private static Color darker(Color color)
        {
            return Color.FromArgb(color.R * 3 / 4, color.G * 3 / 4, color.B * 3 / 4);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                LiveMainLights.Changed -= LiveMainLights_Changed;
                LiveMainLights.MembersChanged -= LiveMainLights_Changed;
            }
            base.Dispose(disposing);
        }
    }
}
