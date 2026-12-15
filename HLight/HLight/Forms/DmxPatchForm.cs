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
    /// Patch DMX (menu Outils, Ctrl+P) : carte de l'univers et liste des LED avec leur adresse, conflits
    /// d'adresses signalés (canaux partagés par des LED qui ne sont pas liées), adresse modifiable dans la liste
    /// et adressage automatique : aperçu d'abord, puis « Appliquer » (une seule étape Annuler).
    /// Changer l'adresse dans HLight ne la change pas sur le projecteur : la liste des changements se copie.
    /// </summary>
    public sealed class DmxPatchForm : DetachedPanelForm, IThemeable
    {
        private static readonly Font TitleFont = new Font("Segoe UI", 10.5F, FontStyle.Bold);
        private static readonly Font TextFont = new Font("Segoe UI", 9F);
        private static readonly Font BoldFont = new Font("Segoe UI", 9F, FontStyle.Bold);
        private static readonly Color ConflictColor = HPatchMap.ConflictColor;

        private const int ColumnName = 0, ColumnFixture = 1, ColumnSize = 2, ColumnAddress = 3, ColumnEnd = 4, ColumnOther = 5, ColumnState = 6;

        private readonly Func<IEnumerable<HLedControl>> _leds;
        private readonly Action<IDictionary<Guid, int>, string> _applyAddresses;

        private readonly Label _summaryLabel;
        private readonly HPatchMap _map;
        private readonly DataGridView _grid;
        private readonly Label _hintLabel;
        private readonly NoFocusButton _conflictsModeButton, _allModeButton, _roundButton, _proposeButton, _applyButton, _cancelButton, _copyButton;
        private readonly NumericUpDown _startNumeric;
        private readonly Label _autoLabel, _startLabel;

        private List<PatchFixture> _fixtures = new List<PatchFixture>();
        private Dictionary<Guid, List<PatchFixture>> _conflicts = new Dictionary<Guid, List<PatchFixture>>();
        // Aperçu de l'adressage automatique (clé → nouvelle adresse), null : pas d'aperçu
        private Dictionary<Guid, int> _proposal;
        private List<PatchFixture> _unplaced = new List<PatchFixture>();
        // Dernier adressage appliqué (clé → ancienne adresse) : à reporter sur les projecteurs
        private Dictionary<Guid, int> _applied = new Dictionary<Guid, int>();
        private bool _allMode;
        private bool _round;
        private bool _filling;
        private string _message;
        private bool _messageIsError;

        public DmxPatchForm(ControlForm main, Func<IEnumerable<HLedControl>> leds, Action<IDictionary<Guid, int>, string> applyAddresses)
            : base(main, "Patch DMX")
        {
            _leds = leds;
            _applyAddresses = applyAddresses;
            MinimumSize = new Size(940, 480);
            Size = new Size(1150, 720);
            Location = centeredOn(main);

            _summaryLabel = new Label { Dock = DockStyle.Top, Height = 30, Font = TitleFont, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            _map = new HPatchMap { Dock = DockStyle.Top, Height = 104 };
            var gap = new Panel { Dock = DockStyle.Top, Height = 8 };

            _grid = createGrid();

            // Barre d'adressage automatique
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                WrapContents = false,
                Padding = new Padding(0, 7, 0, 0)
            };
            _autoLabel = new Label { Text = "Adressage auto :", AutoSize = true, Font = TextFont, Margin = new Padding(0, 7, 6, 0) };
            _conflictsModeButton = button("En conflit seulement", 140);
            _conflictsModeButton.Click += (s, e) => setMode(false);
            _allModeButton = button("Tout à la suite", 115);
            _allModeButton.Click += (s, e) => setMode(true);
            _startLabel = new Label { Text = "à partir de", AutoSize = true, Font = TextFont, Margin = new Padding(10, 7, 4, 0) };
            _startNumeric = new NumericUpDown { Minimum = 1, Maximum = DmxAddressing.UniverseSize, Value = 1, Width = 60, Font = TextFont, Margin = new Padding(0, 3, 0, 0) };
            _startNumeric.ValueChanged += (s, e) => { if (_proposal != null) propose(); };
            _roundButton = button("Adresses rondes", 125);
            _roundButton.Click += (s, e) =>
            {
                _round = !_round;
                if (_proposal != null) propose();
                else updateButtons();
            };
            _proposeButton = button("Proposer", 90);
            _proposeButton.Click += (s, e) => propose();
            _applyButton = button("Appliquer", 95);
            _applyButton.Click += (s, e) => applyProposal();
            _cancelButton = button("Annuler", 80);
            _cancelButton.Click += (s, e) => cancelProposal();
            _copyButton = button("Copier la liste", 115);
            _copyButton.Click += (s, e) => copyList();
            bar.Controls.AddRange(new Control[] { _autoLabel, _conflictsModeButton, _allModeButton, _startLabel, _startNumeric, _roundButton, _proposeButton, _applyButton, _cancelButton, _copyButton });

            _hintLabel = new Label { Dock = DockStyle.Bottom, Height = 24, Font = TextFont, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };

            // Ordre d'ancrage : le dernier ajouté se place en premier
            Controls.Add(_grid);
            Controls.Add(gap);
            Controls.Add(_map);
            Controls.Add(_summaryLabel);
            Controls.Add(_hintLabel);
            Controls.Add(bar);

            Hints.Set(_conflictsModeButton, "Les LED bien placées gardent leur adresse ; celles qui chevauchent une autre\n(ou dépassent le canal 512) vont à la première place libre");
            Hints.Set(_allModeButton, "Toutes les LED à la suite, dans l'ordre des adresses actuelles, sans trou\nLes LED liées (même modèle, même adresse) restent ensemble");
            Hints.Set(_roundButton, "Chaque LED commence sur 1, 11, 21, 31… : plus simple à régler sur les projecteurs");
            Hints.Set(_proposeButton, "Calculer les nouvelles adresses : aperçu dans la carte et la liste, rien n'est changé");
            Hints.Set(_applyButton, "Donner les adresses proposées aux LED (Ctrl+Z pour revenir en arrière)");
            Hints.Set(_copyButton, "Copier la liste des adresses à régler sur les projecteurs");

            ShowStore.Current.Changed += ShowStore_Changed;
            ShowStore.Current.DocumentReplaced += ShowStore_DocumentReplaced;

            ThemeManager.Apply(this);
            rebuild();
        }

        public void ApplyTheme()
        {
            // Appelé une première fois par le constructeur de la fenêtre de base, avant les contrôles
            if (_grid == null) return;
            var palette = ThemeManager.Palette;
            _grid.BackgroundColor = palette.Surface;
            _grid.GridColor = palette.Border;
            _grid.DefaultCellStyle.BackColor = palette.Surface;
            _grid.DefaultCellStyle.ForeColor = palette.Text;
            _grid.DefaultCellStyle.SelectionBackColor = palette.Hover;
            _grid.DefaultCellStyle.SelectionForeColor = palette.Text;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = palette.Canvas;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = palette.MutedText;
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = palette.Canvas;
            _grid.Columns[ColumnAddress].DefaultCellStyle.BackColor = palette.Input;
            _grid.Columns[ColumnAddress].DefaultCellStyle.SelectionBackColor = palette.Input;
            _autoLabel.ForeColor = palette.Text;
            _startLabel.ForeColor = palette.MutedText;
            updateButtons();
            fillGrid();
            updateTexts();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ShowStore.Current.Changed -= ShowStore_Changed;
            ShowStore.Current.DocumentReplaced -= ShowStore_DocumentReplaced;
            base.OnFormClosed(e);
        }

        // La fenêtre principale met ses LED à jour après ces événements : relecture juste après
        private void ShowStore_Changed(string description) => rebuildLater();

        private void ShowStore_DocumentReplaced(object sender, EventArgs e) => rebuildLater();

        private void rebuildLater()
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke((Action)(() =>
            {
                if (!IsDisposed) rebuild();
            }));
        }

        private void rebuild()
        {
            var fixtures = DmxAddressing.From(_leds() ?? Enumerable.Empty<HLedControl>());
            var changed = !samePatch(fixtures, _fixtures);
            _fixtures = fixtures;
            _conflicts = DmxAddressing.Conflicts(_fixtures);
            // Patch modifié pendant l'aperçu : il n'est plus valable
            if (changed && _proposal != null) propose();
            else
            {
                updateMap();
                fillGrid();
                updateButtons();
                updateTexts();
            }
        }

        // --- Adressage automatique ---

        private void setMode(bool all)
        {
            _allMode = all;
            if (_proposal != null) propose();
            else updateButtons();
        }

        private void propose()
        {
            // « À partir de » : seulement pour « Tout réadresser » (sinon les places libres depuis le canal 1)
            _proposal = DmxAddressing.Propose(_fixtures, _allMode, _allMode ? (int)_startNumeric.Value : 1, _round, out _unplaced);
            _message = null;
            _messageIsError = false;
            if (_proposal.Count == 0 && _unplaced.Count == 0)
            {
                _message = _allMode ? "Les LED sont déjà à la suite : rien à changer" : "Aucun conflit : rien à changer";
                _proposal = null;
            }
            updateMap();
            fillGrid();
            updateButtons();
            updateTexts();
        }

        private void applyProposal()
        {
            if (_proposal == null || _proposal.Count == 0) return;
            var count = _proposal.Count;
            _applied = _fixtures.Where(x => _proposal.ContainsKey(x.Key)).ToDictionary(x => x.Key, x => x.Address);
            var proposal = _proposal;
            _proposal = null;
            _applyAddresses(proposal, count == 1 ? "Adressage automatique d'une LED" : $"Adressage automatique de {count} LED");
            _messageIsError = false;
            _message = $"{count} LED réadressées : réglez la nouvelle adresse sur chaque projecteur (colonne « Ancienne », « Copier la liste »)";
            rebuild();
        }

        private void cancelProposal()
        {
            _proposal = null;
            _unplaced.Clear();
            _message = null;
            rebuild();
        }

        private void copyList()
        {
            var text = new StringBuilder();
            if (_proposal != null)
            {
                text.AppendLine("Adresses DMX proposées (HLight) :");
                foreach (var fixture in _fixtures.Where(x => _proposal.ContainsKey(x.Key)))
                {
                    text.AppendLine($"{fixture.Name} ({fixture.FixtureName}) : {fixture.Address} → {_proposal[fixture.Key]}");
                }
            }
            else
            {
                text.AppendLine("Patch DMX (HLight) :");
                foreach (var fixture in _fixtures)
                {
                    var old = _applied.TryGetValue(fixture.Key, out var address) && address != fixture.Address ? $" (avant : {address})" : "";
                    text.AppendLine($"{fixture.Address,3} à {fixture.End,3} · {fixture.Name} ({fixture.FixtureName}){old}");
                }
            }
            try
            {
                Clipboard.SetText(text.ToString());
                _message = "Liste copiée dans le presse-papiers";
                _messageIsError = false;
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                _message = "Impossible de copier la liste (presse-papiers occupé), réessayez";
                _messageIsError = true;
            }
            updateTexts();
        }

        // --- Affichage ---

        private void updateMap()
        {
            if (_proposal == null)
            {
                _map.Caption = null;
                _map.SetFixtures(_fixtures);
                return;
            }
            _map.Caption = "Aperçu de l'adressage proposé";
            _map.SetFixtures(_fixtures.Select(x => new PatchFixture
            {
                Key = x.Key,
                Name = x.Name,
                FixtureName = x.FixtureName,
                FixtureId = x.FixtureId,
                Size = x.Size,
                Address = _proposal.TryGetValue(x.Key, out var address) ? address : x.Address
            }).ToList());
        }

        private void fillGrid()
        {
            _filling = true;
            try
            {
                var palette = ThemeManager.Palette;
                var showOther = _proposal != null || _applied.Any(x => _fixtures.Any(f => f.Key == x.Key && f.Address != x.Value));
                _grid.Columns[ColumnOther].Visible = showOther;
                _grid.Columns[ColumnOther].HeaderText = _proposal != null ? "Proposée" : "Ancienne";

                var selectedKey = _grid.CurrentRow?.Tag is PatchFixture current ? current.Key : (Guid?)null;
                _grid.Rows.Clear();
                foreach (var fixture in _fixtures)
                {
                    var other = "";
                    var otherChanged = false;
                    if (_proposal != null)
                    {
                        otherChanged = _proposal.TryGetValue(fixture.Key, out var proposed);
                        other = otherChanged ? proposed.ToString() : (_unplaced.Any(x => x.Key == fixture.Key) ? "pas de place" : "=");
                    }
                    else if (_applied.TryGetValue(fixture.Key, out var old) && old != fixture.Address)
                    {
                        other = old.ToString();
                        otherChanged = true;
                    }

                    var index = _grid.Rows.Add(fixture.Name, fixture.FixtureName, fixture.Size, fixture.Address, fixture.End, other, stateOf(fixture, out var problem));
                    var row = _grid.Rows[index];
                    row.Tag = fixture;
                    if (problem)
                    {
                        row.Cells[ColumnState].Style.ForeColor = ConflictColor;
                        row.Cells[ColumnState].Style.SelectionForeColor = ConflictColor;
                        row.Cells[ColumnAddress].Style.ForeColor = ConflictColor;
                        row.Cells[ColumnAddress].Style.SelectionForeColor = ConflictColor;
                    }
                    else
                    {
                        row.Cells[ColumnState].Style.ForeColor = palette.MutedText;
                        row.Cells[ColumnState].Style.SelectionForeColor = palette.MutedText;
                    }
                    if (otherChanged)
                    {
                        row.Cells[ColumnOther].Style.ForeColor = ThemeManager.Accent;
                        row.Cells[ColumnOther].Style.SelectionForeColor = ThemeManager.Accent;
                        row.Cells[ColumnOther].Style.Font = BoldFont;
                    }
                    if (fixture.Key == selectedKey) _grid.CurrentCell = row.Cells[ColumnName];
                }
            }
            finally
            {
                _filling = false;
            }
        }

        private string stateOf(PatchFixture fixture, out bool problem)
        {
            var parts = new List<string>();
            problem = false;
            if (fixture.OutOfUniverse)
            {
                parts.Add($"Hors univers : canaux {fixture.Address} à {fixture.End} (maximum 512)");
                problem = true;
            }
            if (_conflicts.TryGetValue(fixture.Key, out var others))
            {
                parts.Add("Conflit avec " + string.Join(", ", others.Select(x => $"{x.Name} ({x.Address} à {x.End})")));
                problem = true;
            }
            var linked = DmxAddressing.LinkedWith(fixture, _fixtures);
            if (linked.Count > 0)
            {
                parts.Add("Liée à " + string.Join(", ", linked.Select(x => x.Name)) + " : même modèle, même adresse, même sortie");
            }
            return parts.Count > 0 ? string.Join(" · ", parts) : "OK";
        }

        private void updateTexts()
        {
            var palette = ThemeManager.Palette;
            var conflictCount = _conflicts.Count;
            var outside = _fixtures.Count(x => x.OutOfUniverse);
            var used = new bool[DmxAddressing.UniverseSize + 1];
            foreach (var fixture in _fixtures)
            {
                for (int c = Math.Max(1, fixture.Address); c <= Math.Min(DmxAddressing.UniverseSize, fixture.End); c++) used[c] = true;
            }
            var channels = used.Count(x => x);
            var summary = $"{_fixtures.Count} LED · {channels} canaux utilisés sur 512";
            if (conflictCount > 0) summary += $" · {conflictCount} LED en conflit d'adresse";
            if (outside > 0) summary += $" · {outside} hors univers";
            if (conflictCount == 0 && outside == 0) summary += " · aucun conflit d'adresse";
            _summaryLabel.Text = summary;
            _summaryLabel.ForeColor = conflictCount > 0 || outside > 0 ? ConflictColor : palette.Text;

            string hint;
            var error = _messageIsError;
            if (_message != null)
            {
                hint = _message;
            }
            else if (_proposal != null)
            {
                hint = $"Aperçu : {_proposal.Count} LED changent d'adresse (colonne « Proposée »)";
                if (_unplaced.Count > 0)
                {
                    hint += $" · pas de place pour {string.Join(", ", _unplaced.Select(x => x.Name))} : univers plein";
                    error = true;
                }
                hint += " · « Appliquer » pour valider";
            }
            else
            {
                hint = "Adresse modifiable dans la liste. Changer l'adresse ici ne la change pas sur le projecteur : réglez-la aussi sur l'appareil.";
            }
            _hintLabel.Text = hint;
            _hintLabel.ForeColor = error ? ConflictColor : palette.MutedText;
        }

        private void updateButtons()
        {
            styleButton(_conflictsModeButton, !_allMode);
            styleButton(_allModeButton, _allMode);
            styleButton(_roundButton, _round);
            var previewing = _proposal != null;
            _startLabel.Visible = _startNumeric.Visible = _allMode;
            _proposeButton.Text = previewing ? "Recalculer" : "Proposer";
            styleButton(_proposeButton, false);
            _applyButton.Visible = previewing && _proposal.Count > 0;
            _cancelButton.Visible = previewing;
            styleButton(_applyButton, true);
            styleButton(_cancelButton, false);
            styleButton(_copyButton, false);
        }

        // --- Liste ---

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
            grid.RowTemplate.Height = 26;
            addColumn(grid, "LED", 170, true);
            addColumn(grid, "Modèle", 150, true);
            addColumn(grid, "Canaux", 60, true);
            addColumn(grid, "Adresse", 70, false);
            addColumn(grid, "Fin", 55, true);
            addColumn(grid, "Proposée", 80, true);
            var state = addColumn(grid, "État", 100, true);
            state.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            grid.Columns[ColumnOther].Visible = false;
            grid.Columns[ColumnAddress].DefaultCellStyle.Font = BoldFont;

            grid.CellValidating += Grid_CellValidating;
            grid.CellEndEdit += Grid_CellEndEdit;
            grid.DataError += (s, e) => e.ThrowException = false;
            return grid;
        }

        private static DataGridViewTextBoxColumn addColumn(DataGridView grid, string title, int width, bool readOnly)
        {
            var column = new DataGridViewTextBoxColumn
            {
                HeaderText = title,
                Width = width,
                ReadOnly = readOnly,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            grid.Columns.Add(column);
            return column;
        }

        private void Grid_CellValidating(object sender, DataGridViewCellValidatingEventArgs e)
        {
            if (_filling || e.ColumnIndex != ColumnAddress) return;
            if (!(_grid.Rows[e.RowIndex].Tag is PatchFixture fixture)) return;
            var text = Convert.ToString(e.FormattedValue)?.Trim();
            var max = DmxAddressing.UniverseSize - fixture.Size + 1;
            if (!int.TryParse(text, out var address) || address < 1 || address > max)
            {
                _message = $"Adresse de {fixture.Name} : de 1 à {max} ({fixture.Size} canaux)";
                _messageIsError = true;
                updateTexts();
                e.Cancel = true;
            }
        }

        private void Grid_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (_filling || e.ColumnIndex != ColumnAddress) return;
            if (!(_grid.Rows[e.RowIndex].Tag is PatchFixture fixture)) return;
            if (!int.TryParse(Convert.ToString(_grid.Rows[e.RowIndex].Cells[ColumnAddress].Value), out var address)) return;
            _message = null;
            _messageIsError = false;
            if (address == fixture.Address)
            {
                updateTexts();
                return;
            }
            _proposal = null;
            // Hors de l'événement de la grille : elle est remplie à nouveau après le changement
            BeginInvoke((Action)(() =>
            {
                _applyAddresses(new Dictionary<Guid, int> { { fixture.Key, address } }, $"Changer l'adresse de « {fixture.Name} »");
                rebuild();
            }));
        }

        private static bool samePatch(List<PatchFixture> a, List<PatchFixture> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Key != b[i].Key || a[i].Address != b[i].Address || a[i].Size != b[i].Size
                    || a[i].FixtureId != b[i].FixtureId || a[i].Name != b[i].Name)
                {
                    return false;
                }
            }
            return true;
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
                Font = TextFont,
                Cursor = Cursors.Hand,
                Margin = new Padding(4, 0, 0, 0)
            };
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
