using HLight.Controls;
using HLight.Models.Show;
using HLight.Services;
using MetroFramework.Forms;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Forms
{
    /// <summary>
    /// Modifier le conducteur : une ligne par passage du show (ambiance, note, fondu), dans l'ordre.
    /// Rien ne change dans le show avant « Enregistrer » (une seule étape Annuler).
    /// </summary>
    public sealed class CueListForm : MetroForm, IThemeable
    {
        private static readonly Font TextFont = new Font("Segoe UI", 9.5F);
        private static readonly Font BoldFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        private static readonly Font NoteFont = new Font("Segoe UI", 8.5F);

        private const int ColumnNumber = 0;
        private const int ColumnAmbiance = 1;
        private const int ColumnNote = 2;
        private const int ColumnFade = 3;
        private const int ColumnTransition = 4;

        /// <summary>Valeur de la colonne Transition pour « celle de l'ambiance ».</summary>
        private const string AmbianceTransition = "ambiance";

        /// <summary>Valeur de la colonne Fondu pour « celui de l'ambiance ».</summary>
        private const int AmbianceFade = -1;

        private readonly DataGridView _grid;
        private readonly NoFocusButton _addButton, _addAllButton, _upButton, _downButton, _deleteButton;
        private readonly NoFocusButton _saveButton, _cancelButton;
        private readonly Label _noteLabel;
        private readonly List<CueData> _cues;
        private readonly Guid? _currentKey;
        private readonly List<Choice> _ambiances;

        public CueListForm(IEnumerable<CueData> cues, Guid? currentKey)
        {
            Text = "Conducteur";
            Size = new Size(960, 600);
            MinimumSize = new Size(640, 420);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Padding = new Padding(24, 64, 24, 16);

            _currentKey = currentKey;
            // Copie : la fenêtre travaille dessus, le show ne change qu'avec « Enregistrer »
            _cues = cues.Select(x => new CueData { Key = x.Key, AmbianceKey = x.AmbianceKey, Note = x.Note, FadeMs = x.FadeMs, Transition = x.Transition }).ToList();
            _ambiances = GlobalAnimations.All.Select(x => new Choice(x.Key.ToString(), x.Name)).ToList();
            foreach (var missing in _cues.Select(x => x.AmbianceKey).Distinct().Where(x => GlobalAnimations.Find(x) == null))
            {
                _ambiances.Add(new Choice(missing.ToString(), "(ambiance supprimée)"));
            }

            _grid = createGrid();

            var side = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 176,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(12, 0, 0, 0)
            };
            _addButton = button("+ Ajouter une ligne", 160);
            _addButton.Click += (s, e) => addLine();
            _addAllButton = button("Toutes les ambiances", 160);
            _addAllButton.Click += (s, e) => addAll();
            _upButton = button("▲ Monter", 160);
            _upButton.Click += (s, e) => moveSelected(-1);
            _downButton = button("▼ Descendre", 160);
            _downButton.Click += (s, e) => moveSelected(+1);
            _deleteButton = button("Supprimer la ligne", 160);
            _deleteButton.Click += (s, e) => deleteSelected();
            foreach (var b in new[] { _addButton, _addAllButton, _upButton, _downButton, _deleteButton })
            {
                b.Margin = new Padding(0, 0, 0, 8);
                side.Controls.Add(b);
            }
            _upButton.Margin = new Padding(0, 16, 0, 8);
            _deleteButton.Margin = new Padding(0, 16, 0, 8);

            Hints.Set(_addButton, "Nouvelle ligne après celle sélectionnée, avec l'ambiance qui suit la sienne");
            Hints.Set(_addAllButton, "Ajoute une ligne par ambiance, dans l'ordre des boutons");

            _noteLabel = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                Font = NoteFont,
                Text = $"Pendant le show : GO (touche {KeyboardShortcuts.KeyName(KeyboardShortcuts.CueGo)}) lance la ligne suivante avec son fondu, " +
                       $"{KeyboardShortcuts.KeyName(KeyboardShortcuts.CueBack)} revient à la précédente.\n" +
                       "Fondu « de l'ambiance » : celui choisi sur son bouton (clic droit → Fondu). Une même ambiance peut revenir plusieurs fois."
            };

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

            Controls.Add(_grid);
            Controls.Add(side);
            Controls.Add(_noteLabel);
            Controls.Add(buttons);

            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && !_grid.IsCurrentCellInEditMode)
                {
                    e.Handled = true;
                    Close();
                }
            };

            fillGrid(0);
            ThemeManager.Apply(this);
        }

        /// <summary>Lignes du conducteur après « Enregistrer ».</summary>
        public List<CueData> Result { get; private set; }

        public void ApplyTheme()
        {
            // Appelé une première fois par le constructeur de MetroForm, avant les contrôles
            if (_grid == null) return;
            var palette = ThemeManager.Palette;
            _grid.BackgroundColor = palette.Canvas;
            _grid.GridColor = palette.Border;
            _grid.DefaultCellStyle.BackColor = palette.Surface;
            _grid.DefaultCellStyle.ForeColor = palette.Text;
            _grid.DefaultCellStyle.SelectionBackColor = palette.Hover;
            _grid.DefaultCellStyle.SelectionForeColor = palette.Text;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = palette.Canvas;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = palette.MutedText;
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = palette.Canvas;
            _grid.Columns[ColumnNumber].DefaultCellStyle.ForeColor = palette.MutedText;
            _grid.Columns[ColumnNumber].DefaultCellStyle.SelectionForeColor = palette.MutedText;
            _noteLabel.ForeColor = palette.MutedText;
            foreach (var b in new[] { _addButton, _addAllButton, _upButton, _downButton, _deleteButton, _cancelButton }) styleButton(b, false);
            styleButton(_saveButton, true);
            markCurrent();
        }

        // --- Lignes ---

        private void fillGrid(int selectIndex)
        {
            _grid.Rows.Clear();
            for (int i = 0; i < _cues.Count; i++)
            {
                var cue = _cues[i];
                _grid.Rows.Add((i + 1).ToString(), cue.AmbianceKey.ToString(), cue.Note ?? "", cue.FadeMs ?? AmbianceFade,
                    cue.Transition == null ? AmbianceTransition : LiveTransition.Normalize(cue.Transition));
            }
            if (_cues.Count > 0)
            {
                var index = Math.Max(0, Math.Min(_cues.Count - 1, selectIndex));
                _grid.CurrentCell = _grid.Rows[index].Cells[ColumnAmbiance];
            }
            markCurrent();
            updateButtons();
        }

        // Ligne en cours pendant le show : en gras
        private void markCurrent()
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                var isCurrent = _currentKey != null && row.Index < _cues.Count && _cues[row.Index].Key == _currentKey;
                row.DefaultCellStyle.Font = isCurrent ? BoldFont : null;
                row.Cells[ColumnNumber].Value = (row.Index + 1) + (isCurrent ? " ▶" : "");
            }
        }

        private int selectedIndex => _grid.CurrentCell?.RowIndex ?? -1;

        private void updateButtons()
        {
            var index = selectedIndex;
            var hasAmbiance = GlobalAnimations.All.Count > 0;
            _addButton.Enabled = hasAmbiance;
            _addAllButton.Enabled = hasAmbiance;
            _upButton.Enabled = index > 0;
            _downButton.Enabled = index >= 0 && index < _cues.Count - 1;
            _deleteButton.Enabled = index >= 0;
        }

        private void addLine()
        {
            var all = GlobalAnimations.All;
            if (all.Count == 0) return;
            commitEdit();
            var index = selectedIndex;
            // Ambiance qui suit celle de la ligne sélectionnée (dans l'ordre des boutons), sinon l'active, sinon la première
            GlobalAnimationData ambiance;
            if (index >= 0)
            {
                var position = all.ToList().FindIndex(x => x.Key == _cues[index].AmbianceKey);
                ambiance = all[(position + 1) % all.Count];
            }
            else
            {
                ambiance = (GlobalAnimations.ActiveKey != null ? GlobalAnimations.Find(GlobalAnimations.ActiveKey.Value) : null) ?? all[0];
            }
            var insertAt = index >= 0 ? index + 1 : _cues.Count;
            _cues.Insert(insertAt, new CueData { Key = Guid.NewGuid(), AmbianceKey = ambiance.Key });
            fillGrid(insertAt);
        }

        private void addAll()
        {
            commitEdit();
            foreach (var ambiance in GlobalAnimations.All)
            {
                _cues.Add(new CueData { Key = Guid.NewGuid(), AmbianceKey = ambiance.Key });
            }
            fillGrid(_cues.Count - 1);
        }

        private void moveSelected(int delta)
        {
            commitEdit();
            var index = selectedIndex;
            var target = index + delta;
            if (index < 0 || target < 0 || target >= _cues.Count) return;
            var cue = _cues[index];
            _cues.RemoveAt(index);
            _cues.Insert(target, cue);
            fillGrid(target);
        }

        private void deleteSelected()
        {
            commitEdit();
            var index = selectedIndex;
            if (index < 0) return;
            _cues.RemoveAt(index);
            fillGrid(index);
        }

        private void commitEdit()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
        }

        private void Grid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _cues.Count) return;
            var cue = _cues[e.RowIndex];
            var value = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value;
            switch (e.ColumnIndex)
            {
                case ColumnAmbiance:
                    if (Guid.TryParse(value as string, out var key)) cue.AmbianceKey = key;
                    break;
                case ColumnNote:
                    var note = (value as string)?.Trim();
                    cue.Note = string.IsNullOrEmpty(note) ? null : note;
                    break;
                case ColumnFade:
                    var fade = value is int ms ? ms : AmbianceFade;
                    cue.FadeMs = fade == AmbianceFade ? (int?)null : fade;
                    break;
                case ColumnTransition:
                    var style = value as string;
                    cue.Transition = style == null || style == AmbianceTransition ? null : style;
                    break;
            }
        }

        private void save()
        {
            commitEdit();
            Result = _cues;
            DialogResult = DialogResult.OK;
            Close();
        }

        // --- Grille ---

        private DataGridView createGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BorderStyle = System.Windows.Forms.BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                EnableHeadersVisualStyles = false,
                EditMode = DataGridViewEditMode.EditOnEnter,
                Font = TextFont,
                ColumnHeadersHeight = 28,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing
            };
            grid.RowTemplate.Height = 28;

            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "N°",
                Width = 50,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            grid.Columns.Add(new DataGridViewComboBoxColumn
            {
                HeaderText = "Ambiance",
                Width = 200,
                DataSource = _ambiances,
                ValueMember = nameof(Choice.Value),
                DisplayMember = nameof(Choice.Text),
                ValueType = typeof(string),
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "Note (moment du show)",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                MaxInputLength = 120,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            var fades = new List<FadeChoice> { new FadeChoice(AmbianceFade, "De l'ambiance") };
            fades.AddRange(LiveTransition.PresetFadesMs.Select(x => new FadeChoice(x, LiveTransition.FadeText(x))));
            grid.Columns.Add(new DataGridViewComboBoxColumn
            {
                HeaderText = "Durée",
                Width = 130,
                DataSource = fades,
                ValueMember = nameof(FadeChoice.Value),
                DisplayMember = nameof(FadeChoice.Text),
                ValueType = typeof(int),
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });

            var transitions = new List<Choice> { new Choice(AmbianceTransition, "De l'ambiance") };
            transitions.AddRange(LiveTransition.Styles.Select(x => new Choice(x, LiveTransition.StyleName(x))));
            grid.Columns.Add(new DataGridViewComboBoxColumn
            {
                HeaderText = "Transition",
                Width = 150,
                DataSource = transitions,
                ValueMember = nameof(Choice.Value),
                DisplayMember = nameof(Choice.Text),
                ValueType = typeof(string),
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });

            grid.CellValueChanged += Grid_CellValueChanged;
            grid.CurrentCellChanged += (s, e) => updateButtons();
            // Liste déroulante : le choix compte tout de suite (sans attendre de quitter la cellule)
            grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewComboBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.DataError += (s, e) => e.ThrowException = false;
            return grid;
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

        private sealed class Choice
        {
            public Choice(string value, string text)
            {
                Value = value;
                Text = text;
            }

            public string Value { get; }
            public string Text { get; }
        }

        private sealed class FadeChoice
        {
            public FadeChoice(int value, string text)
            {
                Value = value;
                Text = text;
            }

            public int Value { get; }
            public string Text { get; }
        }
    }
}
