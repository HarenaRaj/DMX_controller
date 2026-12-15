using HLight.Controls;
using HLight.Forms;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Disposition de la fenêtre : le panneau des groupes et celui des faders / couleur
    /// se redimensionnent (poignée à glisser) et se détachent dans leur propre fenêtre
    /// (bouton dans leur coin, ou menu Affichage). La disposition est mémorisée.
    /// </summary>
    public partial class ControlForm
    {
        private sealed class DockablePanel
        {
            public string Key;
            public string Title;
            public Control Panel;
            public DockStyle Dock;
            public Splitter Splitter;
            public HPanelDockButton Button;
            public ToolStripMenuItem MenuItem;
            public DetachedPanelForm Window;
            public Rectangle FloatBounds;
            /// <summary>Largeur (panneau à droite) ou hauteur (panneau en bas) quand il est dans la fenêtre.</summary>
            public int DockedSize;
            public int DefaultSize;
            public bool RestoreDetached;
            public bool IsDetached => Window != null;
        }

        private DockablePanel _groupsDock;
        private DockablePanel _channelDock;
        private DockablePanel _globalDock;
        private bool _layoutLoaded;

        private IEnumerable<DockablePanel> dockablePanels() => new[] { _groupsDock, _globalDock, _channelDock };

        private void setupPanelLayout()
        {
            _groupsDock = createDockable("groups", "Groupes", GroupParentPanel, DockStyle.Right, 300);
            _channelDock = createDockable("channel", "Faders et couleur", _channelControl, DockStyle.Bottom, 120);
            _globalDock = createDockable("global", "Animations globales", _globalAnimationsPanel, DockStyle.Bottom, 70);
            arrangeDocking();
            buildViewMenu();
            loadPanelLayout();

            // Les fenêtres détachées s'ouvrent une fois la fenêtre principale affichée
            Shown += (s, e) =>
            {
                // Tailles recalées sur la vraie taille de la fenêtre (agrandie au démarrage)
                foreach (var dockable in dockablePanels()) applyDockedSize(dockable);
                foreach (var dockable in dockablePanels().Where(x => x.RestoreDetached))
                {
                    detach(dockable);
                }
                _layoutLoaded = true;
            };
            ThemeManager.ThemeChanged += (s, e) => themeSplitters();
            themeSplitters();
        }

        private DockablePanel createDockable(string key, string title, Control panel, DockStyle dock, int minSize)
        {
            var dockable = new DockablePanel
            {
                Key = key,
                Title = title,
                Panel = panel,
                Dock = dock,
                DockedSize = dock == DockStyle.Right ? panel.Width : panel.Height,
            };
            dockable.DefaultSize = dockable.DockedSize;

            dockable.Splitter = new Splitter
            {
                Dock = dock,
                MinSize = minSize,
                MinExtra = 200
            };
            if (dock == DockStyle.Right) dockable.Splitter.Width = 6;
            else dockable.Splitter.Height = 6;
            dockable.Splitter.SplitterMoved += (s, e) =>
            {
                dockable.DockedSize = dock == DockStyle.Right ? panel.Width : panel.Height;
                savePanelLayout();
            };
            Hints.Set(dockable.Splitter, $"Glisser pour redimensionner le panneau « {title} »");
            UniversePanel.Controls.Add(dockable.Splitter);

            dockable.Button = new HPanelDockButton { Anchor = AnchorStyles.Top | AnchorStyles.Right };
            dockable.Button.Click += (s, e) => toggleDetach(dockable);
            panel.Controls.Add(dockable.Button);
            placeDockButton(dockable);
            panel.Resize += (s, e) => placeDockButton(dockable);
            updateDockUi(dockable);
            return dockable;
        }

        private static void placeDockButton(DockablePanel dockable)
        {
            var button = dockable.Button;
            var location = new Point(dockable.Panel.ClientSize.Width - button.Width - 4, 2);
            if (button.Location != location) button.Location = location;
            button.BringToFront();
        }

        /// <summary>
        /// Ordre d'ancrage dans l'univers (l'index 0 est ancré en dernier) : faders en bas sur toute
        /// la largeur, leur poignée, les animations globales au-dessus (toute la largeur aussi), leur poignée,
        /// puis les groupes à droite et leur poignée. Index bas = au-dessus des LED, qui restent dessous
        /// quand on les glisse.
        /// </summary>
        private void arrangeDocking()
        {
            var order = new Control[]
            {
                _groupsDock.Splitter, GroupParentPanel,
                _globalDock.Splitter, _globalAnimationsPanel,
                _channelDock.Splitter, _channelControl
            };
            var index = 0;
            foreach (var control in order.Where(x => x.Parent == UniversePanel))
            {
                UniversePanel.Controls.SetChildIndex(control, index++);
            }
        }

        private void themeSplitters()
        {
            foreach (var dockable in dockablePanels())
            {
                dockable.Splitter.BackColor = ThemeManager.Palette.Border;
            }
        }

        private void buildViewMenu()
        {
            var viewMenu = new ToolStripMenuItem("Affichage");
            foreach (var dockable in dockablePanels())
            {
                var item = new ToolStripMenuItem($"Panneau « {dockable.Title} » dans une fenêtre");
                item.Click += (s, e) => toggleDetach(dockable);
                dockable.MenuItem = item;
                viewMenu.DropDownItems.Add(item);
            }
            viewMenu.DropDownItems.Add(new ToolStripSeparator());
            var reset = new ToolStripMenuItem("Réinitialiser la disposition");
            reset.Click += (s, e) => resetPanelLayout();
            viewMenu.DropDownItems.Add(reset);

            // Avant « Thème » (ou à défaut avant « Aide »)
            var before = MenuStrip.Items.Cast<ToolStripItem>().FirstOrDefault(x => x.Text == "Thème") ?? aProposToolStripMenuItem;
            MenuStrip.Items.Insert(MenuStrip.Items.IndexOf(before), viewMenu);
            foreach (var dockable in dockablePanels()) updateDockUi(dockable);
        }

        private void updateDockUi(DockablePanel dockable)
        {
            dockable.Button.Detached = dockable.IsDetached;
            Hints.Set(dockable.Button, dockable.IsDetached
                ? $"Remettre le panneau « {dockable.Title} » dans la fenêtre principale\n(ou fermer cette fenêtre)"
                : $"Détacher le panneau « {dockable.Title} » dans une fenêtre\n(à déplacer, par exemple sur un 2e écran)");
            if (dockable.MenuItem != null) dockable.MenuItem.Checked = dockable.IsDetached;
        }

        private void toggleDetach(DockablePanel dockable)
        {
            if (dockable.IsDetached) attach(dockable);
            else detach(dockable);
        }

        private void detach(DockablePanel dockable)
        {
            if (dockable.IsDetached) return;
            var panel = dockable.Panel;
            // Fenêtre posée là où était le panneau (sauf position mémorisée encore visible)
            var screenBounds = panel.Parent != null ? panel.RectangleToScreen(panel.ClientRectangle) : new Rectangle(100, 100, 600, 400);
            if (panel.Parent == UniversePanel)
            {
                dockable.DockedSize = dockable.Dock == DockStyle.Right ? panel.Width : panel.Height;
            }

            var window = new DetachedPanelForm(this, dockable.Title);
            var bounds = isVisibleOnScreen(dockable.FloatBounds)
                ? dockable.FloatBounds
                : new Rectangle(screenBounds.X - window.Padding.Left, screenBounds.Y - window.Padding.Top,
                    screenBounds.Width + window.Padding.Horizontal, screenBounds.Height + window.Padding.Vertical);

            using (new DrawingFreeze(UniversePanel))
            {
                UniversePanel.Controls.Remove(panel);
                dockable.Splitter.Visible = false;
                panel.Dock = DockStyle.Fill;
                window.Controls.Add(panel);
            }
            window.Bounds = bounds;
            window.ReattachRequested += (s, e) => attach(dockable);
            window.BoundsCommitted += (s, e) =>
            {
                dockable.FloatBounds = window.WindowState == FormWindowState.Normal ? window.Bounds : window.RestoreBounds;
                savePanelLayout();
            };
            dockable.Window = window;
            window.Show(this);
            placeDockButton(dockable);
            updateDockUi(dockable);
            savePanelLayout();
        }

        private void attach(DockablePanel dockable)
        {
            if (!dockable.IsDetached) return;
            var window = dockable.Window;
            dockable.Window = null;
            dockable.FloatBounds = window.WindowState == FormWindowState.Normal ? window.Bounds : window.RestoreBounds;

            var panel = dockable.Panel;
            using (new DrawingFreeze(UniversePanel))
            {
                window.Controls.Remove(panel);
                panel.Dock = dockable.Dock;
                applyDockedSize(dockable);
                UniversePanel.Controls.Add(panel);
                dockable.Splitter.Visible = true;
                arrangeDocking();
            }
            if (!window.IsClosing) window.Close();
            placeDockButton(dockable);
            updateDockUi(dockable);
            savePanelLayout();
        }

        private void applyDockedSize(DockablePanel dockable)
        {
            // Jamais plus grand que l'univers moins la place laissée au reste
            var available = dockable.Dock == DockStyle.Right ? UniversePanel.ClientSize.Width : UniversePanel.ClientSize.Height;
            var size = Math.Max(dockable.Splitter.MinSize, Math.Min(dockable.DockedSize, Math.Max(dockable.Splitter.MinSize, available - dockable.Splitter.MinExtra)));
            if (dockable.Dock == DockStyle.Right) dockable.Panel.Width = size;
            else dockable.Panel.Height = size;
        }

        private void resetPanelLayout()
        {
            foreach (var dockable in dockablePanels())
            {
                attach(dockable);
                dockable.FloatBounds = Rectangle.Empty;
                dockable.DockedSize = dockable.DefaultSize;
                applyDockedSize(dockable);
            }
            savePanelLayout();
            StatusNotifier.Show("Disposition réinitialisée");
        }

        private static bool isVisibleOnScreen(Rectangle bounds)
        {
            if (bounds.Width < 200 || bounds.Height < 120) return false;
            // Au moins le haut de la fenêtre (barre de titre) doit être sur un écran
            var title = new Rectangle(bounds.X, bounds.Y, bounds.Width, 40);
            return Screen.AllScreens.Any(x => x.WorkingArea.IntersectsWith(title));
        }

        // Réglage PanelLayout : « groups.size=471;groups.detached=1;groups.bounds=10,20,600,800;channel.size=250 »
        private void loadPanelLayout()
        {
            var values = (Properties.Settings.Default.PanelLayout ?? "")
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Split(new[] { '=' }, 2))
                .Where(x => x.Length == 2)
                .GroupBy(x => x[0].Trim())
                .ToDictionary(x => x.Key, x => x.Last()[1].Trim());

            foreach (var dockable in dockablePanels())
            {
                if (values.TryGetValue(dockable.Key + ".size", out var size) && int.TryParse(size, NumberStyles.Integer, CultureInfo.InvariantCulture, out var docked))
                {
                    dockable.DockedSize = docked;
                    applyDockedSize(dockable);
                }
                if (values.TryGetValue(dockable.Key + ".bounds", out var bounds))
                {
                    var parts = bounds.Split(',').Select(x => int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : (int?)null).ToList();
                    if (parts.Count == 4 && parts.All(x => x.HasValue))
                    {
                        dockable.FloatBounds = new Rectangle(parts[0].Value, parts[1].Value, parts[2].Value, parts[3].Value);
                    }
                }
                dockable.RestoreDetached = values.TryGetValue(dockable.Key + ".detached", out var detached) && detached == "1";
            }
        }

        private void savePanelLayout()
        {
            // Pas d'écriture pendant la restauration au démarrage
            if (!_layoutLoaded) return;
            var parts = new List<string>();
            foreach (var dockable in dockablePanels())
            {
                parts.Add(FormattableString.Invariant($"{dockable.Key}.size={dockable.DockedSize}"));
                parts.Add($"{dockable.Key}.detached={(dockable.IsDetached ? 1 : 0)}");
                var b = dockable.FloatBounds;
                if (!b.IsEmpty) parts.Add(FormattableString.Invariant($"{dockable.Key}.bounds={b.X},{b.Y},{b.Width},{b.Height}"));
            }
            var settings = Properties.Settings.Default;
            settings.PanelLayout = string.Join(";", parts);
            settings.Save();
        }

        // --- Clavier depuis une fenêtre détachée : mêmes raccourcis que dans la fenêtre principale ---

        internal void HandleDetachedKeyDown(KeyEventArgs e)
        {
            ControlForm_KeyDown(this, e);
        }

        internal void HandleDetachedKeyUp(KeyEventArgs e)
        {
            ControlForm_KeyUp(this, e);
        }

        internal void HandleDetachedDeactivate()
        {
            releaseAllFlashes();
        }

        internal bool HandleDetachedCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == KeyboardShortcuts.Help)
            {
                showShortcutsHelp();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Z) || keyData == (Keys.Control | Keys.Y)
                || keyData == (Keys.Control | Keys.Shift | Keys.Z))
            {
                if (FocusManager.IsTextInput(focusedControlAnywhere())) return false;
                if (keyData == (Keys.Control | Keys.Z)) undo();
                else redo();
                return true;
            }
            // Raccourcis du menu (Ctrl+S, Ctrl+O...) : la fenêtre détachée n'a pas de menu
            var item = findMenuShortcut(MenuStrip.Items, keyData);
            if (item != null)
            {
                item.PerformClick();
                return true;
            }
            return false;
        }

        private static ToolStripMenuItem findMenuShortcut(ToolStripItemCollection items, Keys keyData)
        {
            foreach (var menuItem in items.OfType<ToolStripMenuItem>())
            {
                if (menuItem.ShortcutKeys == keyData && menuItem.Enabled) return menuItem;
                var found = findMenuShortcut(menuItem.DropDownItems, keyData);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Contrôle qui a le focus, dans la fenêtre principale ou une fenêtre détachée.</summary>
        private Control focusedControlAnywhere()
        {
            var focused = findFocusedControl(this);
            if (focused != null) return focused;
            foreach (var dockable in dockablePanels().Where(x => x.IsDetached))
            {
                focused = findFocusedControl(dockable.Window);
                if (focused != null) return focused;
            }
            // Fenêtres d'outils (moniteur, patch DMX : adresse en cours de saisie...)
            foreach (var owned in OwnedForms)
            {
                focused = findFocusedControl(owned);
                if (focused != null) return focused;
            }
            return null;
        }
    }
}
