using HLight.Controls;
using HLight.Services;
using MetroFramework.Forms;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace HLight.Forms
{
    /// <summary>
    /// Paramètres (Outils → Paramètres, Ctrl+,) : port et vitesse de l'interface DMX, sauvegarde automatique.
    /// Gardés dans les paramètres utilisateur (plus de valeurs écrites dans le code).
    /// </summary>
    public sealed class SettingsForm : MetroForm, IThemeable
    {
        private static readonly Font SectionFont = new Font("Segoe UI", 11F, FontStyle.Bold);
        private static readonly Font TextFont = new Font("Segoe UI", 9.5F);
        private static readonly Font NoteFont = new Font("Segoe UI", 8.5F);
        private static readonly Color ErrorColor = Color.FromArgb(220, 70, 50);

        private readonly ComboBox _portCombo;
        private readonly ComboBox _baudCombo;
        private readonly CheckBox _autoConnectCheck;
        private readonly CheckBox _autosaveCheck;
        private readonly NumericUpDown _autosaveMinutes, _versionsNumeric;
        private readonly RadioButton _backupRadio, _saveShowRadio;
        private readonly NoFocusButton _versionsFolderButton;
        private readonly List<Label> _texts = new List<Label>();
        private readonly NoFocusButton _saveButton, _cancelButton;
        private readonly Label _errorLabel;
        private readonly List<Label> _sections = new List<Label>();
        private readonly List<Label> _notes = new List<Label>();

        public SettingsForm(IEnumerable<string> ports, string port, int baudRate, bool autoConnect, AutosaveOptions autosave)
        {
            Text = "Paramètres";
            Size = new Size(600, 710);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Resizable = false;
            ShowInTaskbar = false;
            Padding = new Padding(24, 64, 24, 16);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            addSection(layout, "Interface DMX (Arduino)");
            _portCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 160, Font = TextFont };
            foreach (var name in ports) _portCombo.Items.Add(name);
            _portCombo.Text = port ?? "";
            addRow(layout, "Port série", _portCombo);

            _baudCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 160, Font = TextFont };
            foreach (var rate in DmxConnection.CommonBaudRates) _baudCombo.Items.Add(rate.ToString());
            _baudCombo.Text = baudRate.ToString();
            addRow(layout, "Vitesse (bauds)", _baudCombo);

            _autoConnectCheck = new CheckBox { Text = "Se connecter à ce port au démarrage", Checked = autoConnect, AutoSize = true, Font = TextFont };
            addRow(layout, "", _autoConnectCheck);
            addNote(layout, "Le port peut être saisi même si l'Arduino n'est pas branché : HLight s'y connectera dès qu'il apparaîtra.");
            addNote(layout, $"La vitesse doit être la même que dans le programme de l'Arduino (Serial.begin, {DmxConnection.DefaultBaudRate} par défaut). " +
                "Une liaison en cours repart tout de suite avec les nouveaux réglages.");

            // --- Sauvegarde automatique ---
            addSection(layout, "Sauvegarde automatique");
            _autosaveCheck = new CheckBox { Text = "Sauvegarder automatiquement les modifications", Checked = autosave.Enabled, AutoSize = true, Font = TextFont };
            _autosaveCheck.CheckedChanged += (s, e) => updateAutosaveControls();
            addRow(layout, "", _autosaveCheck);

            _autosaveMinutes = new NumericUpDown
            {
                Minimum = AutosaveSettings.MinMinutes,
                Maximum = AutosaveSettings.MaxMinutes,
                Value = Math.Max(AutosaveSettings.MinMinutes, Math.Min(AutosaveSettings.MaxMinutes, autosave.Minutes)),
                Width = 60,
                Font = TextFont
            };
            addRow(layout, "Toutes les", inline(_autosaveMinutes, text("minute(s), seulement s'il y a des modifications")));

            _backupRadio = new RadioButton { Text = "Copie de secours (proposée après un plantage)", Checked = !autosave.SaveShow, AutoSize = true, Font = TextFont };
            _saveShowRadio = new RadioButton { Text = "Enregistrer directement le show", Checked = autosave.SaveShow, AutoSize = true, Font = TextFont };
            var modes = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            _backupRadio.Margin = new Padding(0, 0, 0, 2);
            _saveShowRadio.Margin = new Padding(0, 2, 0, 0);
            modes.Controls.Add(_backupRadio);
            modes.Controls.Add(_saveShowRadio);
            addRow(layout, "Mode", modes);

            _versionsNumeric = new NumericUpDown
            {
                Minimum = 0,
                Maximum = AutosaveSettings.MaxVersions,
                Value = Math.Max(0, Math.Min(AutosaveSettings.MaxVersions, autosave.Versions)),
                Width = 60,
                Font = TextFont
            };
            _versionsFolderButton = button("Ouvrir le dossier", 130);
            _versionsFolderButton.Height = 28;
            _versionsFolderButton.Click += (s, e) => openVersionsFolder();
            addRow(layout, "Versions gardées", inline(_versionsNumeric, text("dernières (0 : aucune)"), _versionsFolderButton));
            addNote(layout, "Avec « Copie de secours », le fichier du show ne change qu'avec Enregistrer (Ctrl+S). " +
                "Un show qui n'a pas encore de fichier est toujours sauvegardé en copie de secours. " +
                "Les versions (Documents\\HLight\\Sauvegardes) permettent de revenir à un état d'avant, même après un enregistrement.");

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 8, 0, 0)
            };
            _saveButton = button("Enregistrer", 110);
            _saveButton.Click += (s, e) => save();
            _cancelButton = button("Annuler", 100);
            _cancelButton.Click += (s, e) => Close();
            buttons.Controls.Add(_saveButton);
            buttons.Controls.Add(_cancelButton);

            _errorLabel = new Label { Dock = DockStyle.Bottom, Height = 22, Font = TextFont, ForeColor = ErrorColor, TextAlign = ContentAlignment.MiddleLeft };

            Controls.Add(layout);
            Controls.Add(_errorLabel);
            Controls.Add(buttons);

            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    Close();
                }
                else if (e.KeyCode == Keys.Enter && !_portCombo.DroppedDown && !_baudCombo.DroppedDown)
                {
                    e.Handled = true;
                    save();
                }
            };

            ThemeManager.Apply(this);
            updateAutosaveControls();
            Shown += (s, e) => _portCombo.Focus();
        }

        // --- Résultat (lu après « Enregistrer ») ---

        public string Port { get; private set; }
        public int BaudRate { get; private set; }
        public bool AutoConnect { get; private set; }
        public AutosaveOptions Autosave { get; private set; }

        public void ApplyTheme()
        {
            // Appelé une première fois par le constructeur de MetroForm, avant les contrôles
            if (_saveButton == null) return;
            var palette = ThemeManager.Palette;
            foreach (var label in _sections) label.ForeColor = ThemeManager.Accent;
            foreach (var label in _notes) label.ForeColor = palette.MutedText;
            foreach (var check in new Control[] { _autoConnectCheck, _autosaveCheck, _backupRadio, _saveShowRadio }) check.ForeColor = palette.Text;
            foreach (var label in _texts) label.ForeColor = palette.Text;
            styleButton(_versionsFolderButton, false);
            styleButton(_saveButton, true);
            styleButton(_cancelButton, false);
        }

        private void save()
        {
            var port = _portCombo.Text.Trim();
            if (!int.TryParse(_baudCombo.Text.Trim(), out var baudRate) || baudRate < 300 || baudRate > 4000000)
            {
                showError($"Vitesse invalide : un nombre de bauds entre 300 et 4 000 000 ({DmxConnection.DefaultBaudRate} pour l'Arduino HLight)", _baudCombo);
                return;
            }
            if (_autoConnectCheck.Checked && string.IsNullOrEmpty(port))
            {
                showError("Choisissez un port pour la connexion au démarrage", _portCombo);
                return;
            }

            Port = string.IsNullOrEmpty(port) ? null : port.ToUpperInvariant();
            BaudRate = baudRate;
            AutoConnect = _autoConnectCheck.Checked;
            Autosave = new AutosaveOptions
            {
                Enabled = _autosaveCheck.Checked,
                Minutes = (int)_autosaveMinutes.Value,
                SaveShow = _saveShowRadio.Checked,
                Versions = (int)_versionsNumeric.Value
            };
            DialogResult = DialogResult.OK;
            Close();
        }

        private void updateAutosaveControls()
        {
            var on = _autosaveCheck.Checked;
            foreach (var control in new Control[] { _autosaveMinutes, _backupRadio, _saveShowRadio, _versionsNumeric }) control.Enabled = on;
        }

        private void openVersionsFolder()
        {
            try
            {
                Directory.CreateDirectory(AutosaveSettings.BackupFolder);
                Process.Start("explorer.exe", $"\"{AutosaveSettings.BackupFolder}\"");
            }
            catch (Exception ex)
            {
                _errorLabel.Text = $"Impossible d'ouvrir le dossier : {ex.Message}";
            }
        }

        private Label text(string value)
        {
            var label = new Label { Text = value, Font = TextFont, AutoSize = true, Margin = new Padding(6, 6, 0, 0) };
            _texts.Add(label);
            return label;
        }

        private static FlowLayoutPanel inline(params Control[] controls)
        {
            var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            foreach (var control in controls)
            {
                if (control is Button) control.Margin = new Padding(10, 0, 0, 0);
                panel.Controls.Add(control);
            }
            return panel;
        }

        private void showError(string message, Control focus)
        {
            _errorLabel.Text = message;
            focus?.Focus();
        }

        private void addSection(TableLayoutPanel layout, string title)
        {
            var label = new Label { Text = title, Font = SectionFont, AutoSize = true, Margin = new Padding(0, layout.RowCount == 0 ? 0 : 18, 0, 6) };
            _sections.Add(label);
            layout.Controls.Add(label, 0, layout.RowCount);
            layout.SetColumnSpan(label, 2);
            layout.RowCount++;
        }

        private void addRow(TableLayoutPanel layout, string title, Control control)
        {
            var label = new Label { Text = title, Font = TextFont, AutoSize = true, Margin = new Padding(0, 7, 8, 0) };
            control.Margin = new Padding(0, 3, 0, 3);
            layout.Controls.Add(label, 0, layout.RowCount);
            layout.Controls.Add(control, 1, layout.RowCount);
            layout.RowCount++;
        }

        private void addNote(TableLayoutPanel layout, string text)
        {
            var label = new Label { Text = text, Font = NoteFont, AutoSize = true, MaximumSize = new Size(490, 0), Margin = new Padding(0, 6, 0, 0) };
            _notes.Add(label);
            layout.Controls.Add(label, 0, layout.RowCount);
            layout.SetColumnSpan(label, 2);
            layout.RowCount++;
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
                Size = new Size(width, 32),
                FlatStyle = FlatStyle.Flat,
                Font = TextFont,
                Cursor = Cursors.Hand,
                Margin = new Padding(8, 0, 0, 0)
            };
        }
    }
}
