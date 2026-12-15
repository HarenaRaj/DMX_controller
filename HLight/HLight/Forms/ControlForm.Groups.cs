using HLight.Controls;
using HLight.Services;
using System;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Groupes depuis l'univers : clic droit sur des LED → « Ajouter au groupe » ;
    /// Maj+C : éteindre tous les groupes.
    /// </summary>
    public partial class ControlForm
    {
        private ToolStripMenuItem _addToGroupMenuItem;

        private void setupGroupMenu()
        {
            _addToGroupMenuItem = new ToolStripMenuItem("Ajouter au groupe");
            // Il faut au moins un élément pour que la flèche du sous-menu s'affiche ;
            // la liste est refaite à chaque ouverture (groupes et sélection à jour)
            _addToGroupMenuItem.DropDownItems.Add(new ToolStripMenuItem("…"));
            _addToGroupMenuItem.DropDownOpening += (s, e) => fillAddToGroupMenu();
            LedContextMenu.Items.Insert(0, _addToGroupMenuItem);
        }

        private void fillAddToGroupMenu()
        {
            var selected = selectedLeds();
            var dropDown = _addToGroupMenuItem.DropDown;
            // Même rendu (thème clair / sombre) que le menu principal
            dropDown.Renderer = LedContextMenu.Renderer;
            dropDown.BackColor = LedContextMenu.BackColor;
            dropDown.ForeColor = LedContextMenu.ForeColor;

            foreach (var old in _addToGroupMenuItem.DropDownItems.Cast<ToolStripItem>().ToList())
            {
                old.Dispose();
            }
            _addToGroupMenuItem.DropDownItems.Clear();

            for (int i = 0; i < _groupControls.Count; i++)
            {
                var groupControl = _groupControls[i];
                var key = KeyboardShortcuts.KeyName(GroupKeys, i);
                var alreadyIn = selected.Count > 0 && selected.All(x => groupControl.LedControls.Contains(x));
                var item = new ToolStripMenuItem((key != null ? key + " · " : "") + groupControl.Group.Name)
                {
                    Checked = alreadyIn,
                    Enabled = selected.Count > 0 && !alreadyIn,
                    ForeColor = LedContextMenu.ForeColor,
                    ToolTipText = alreadyIn ? "Déjà dans ce groupe" : null
                };
                item.Click += (s, e) => addSelectionToGroup(groupControl);
                _addToGroupMenuItem.DropDownItems.Add(item);
            }

            if (_groupControls.Count > 0)
            {
                _addToGroupMenuItem.DropDownItems.Add(new ToolStripSeparator());
            }
            var newGroup = new ToolStripMenuItem("Nouveau groupe avec la sélection")
            {
                Enabled = selected.Count > 0,
                ForeColor = LedContextMenu.ForeColor
            };
            newGroup.Click += (s, e) => newGroupFromSelection();
            _addToGroupMenuItem.DropDownItems.Add(newGroup);
        }

        private void addSelectionToGroup(HGroupControl groupControl)
        {
            var selected = selectedLeds();
            if (selected.Count == 0 || groupControl.IsDisposed) return;

            var added = groupControl.AddLeds(selected);
            groupControl.SelectGroup(true);
            GroupParentPanel.Show();
            GroupPanel.ScrollControlIntoView(groupControl);
            StatusNotifier.Show(added == 0
                ? $"Ces LED sont déjà dans le groupe « {groupControl.Group.Name} »"
                : $"{plural(added)} ajoutée(s) au groupe « {groupControl.Group.Name} »");
        }

        private void newGroupFromSelection()
        {
            // Le nouveau groupe reprend les LED sélectionnées (comme « Ajouter un groupe »)
            initChannel();
            if (_selectedLedControls.Count == 0) return;
            AddGroupButton_Click(this, EventArgs.Empty);
            GroupParentPanel.Show();
            StatusNotifier.Show($"Groupe « {_groupControls.Last().Group.Name} » créé avec {plural(_groupControls.Last().LedControls.Count)}");
        }

        private void turnOffAllGroups()
        {
            if (_groupControls.Count == 0) return;
            // Couleurs et mouvements (les lyres s'arrêtent où elles sont)
            foreach (var groupControl in _groupControls.SelectMany(x => x.Parts).ToList())
            {
                groupControl.TurnOff();
            }
            StatusNotifier.Show(_groupControls.Count == 1 ? "Groupe éteint" : $"Les {_groupControls.Count} groupes sont éteints");
        }
    }
}
