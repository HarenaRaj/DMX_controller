using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Sélection de plusieurs scènes ou animations (Ctrl + clic) pour les supprimer ensemble
    /// (clic droit → Supprimer, ou touche Suppr), et « Vider » : toutes les scènes ou toutes les
    /// animations de la partie (Couleurs ou Lyres) en une fois. Une seule étape d'annulation.
    /// </summary>
    public partial class HGroupControl
    {
        private readonly HashSet<HSceneButton> _markedScenes = new HashSet<HSceneButton>();
        private readonly HashSet<HAnimationButton> _markedAnimations = new HashSet<HAnimationButton>();
        private ToolStripMenuItem _clearScenesMenuItem, _clearAnimationsMenuItem, _unmarkScenesMenuItem, _unmarkAnimationsMenuItem;
        // Partie Lyres : option « Une liste par lyre » au bas des menus (refaite à chaque ouverture)
        private readonly List<ToolStripItem> _sceneSplitItems = new List<ToolStripItem>();
        private readonly List<ToolStripItem> _animationSplitItems = new List<ToolStripItem>();

        private void setupSelection()
        {
            _unmarkScenesMenuItem = new ToolStripMenuItem("Désélectionner");
            _unmarkScenesMenuItem.Click += (s, e) => ClearMarks();
            _clearScenesMenuItem = new ToolStripMenuItem();
            _clearScenesMenuItem.Click += (s, e) => clearScenes();
            SceneContextMenu.Items.Add(_unmarkScenesMenuItem);
            SceneContextMenu.Items.Add(new ToolStripSeparator());
            SceneContextMenu.Items.Add(_clearScenesMenuItem);
            SceneContextMenu.Opening += (s, e) => updateSceneMenu();

            _unmarkAnimationsMenuItem = new ToolStripMenuItem("Désélectionner");
            _unmarkAnimationsMenuItem.Click += (s, e) => ClearMarks();
            _clearAnimationsMenuItem = new ToolStripMenuItem();
            _clearAnimationsMenuItem.Click += (s, e) => clearAnimations();
            AnimationContextMenu.Items.Add(_unmarkAnimationsMenuItem);
            AnimationContextMenu.Items.Add(new ToolStripSeparator());
            AnimationContextMenu.Items.Add(_clearAnimationsMenuItem);
            AnimationContextMenu.Opening += (s, e) => updateAnimationMenu();

            // Clic droit dans le vide d'une liste : menu avec « Vider »
            foreach (TabPage tab in SceneTabControl.TabPages)
            {
                foreach (var panel in tab.Controls.OfType<FlowLayoutPanel>())
                {
                    panel.MouseDown += ScenePanel_MouseDown;
                }
            }
            AnimationPanel.MouseDown += AnimationPanel_MouseDown;
        }

        /// <summary>« des couleurs » / « des lyres » quand le groupe a deux parties.</summary>
        private string partSuffix => _owner != null
            ? (_owner.splitMovers ? $" de « {lyreNames} »" : " des lyres")
            : _partsShown ? " des couleurs" : "";

        private string partGroupName => (_owner ?? this).Group.Name;

        private List<HSceneButton> markedScenes
        {
            get
            {
                _markedScenes.RemoveWhere(x => x.IsDisposed || x.Parent == null);
                return _markedScenes.ToList();
            }
        }

        private List<HAnimationButton> markedAnimations
        {
            get
            {
                _markedAnimations.RemoveWhere(x => x.IsDisposed || x.Parent == null);
                return _markedAnimations.ToList();
            }
        }

        /// <summary>Ctrl + clic : ajoute ou retire la scène de la sélection.</summary>
        private void toggleMark(HSceneButton button)
        {
            if (!_markedScenes.Remove(button)) _markedScenes.Add(button);
            button.IsMarked = _markedScenes.Contains(button);
            showMarkStatus();
        }

        private void toggleMark(HAnimationButton button)
        {
            if (!_markedAnimations.Remove(button)) _markedAnimations.Add(button);
            button.IsMarked = _markedAnimations.Contains(button);
            showMarkStatus();
        }

        private void showMarkStatus()
        {
            var scenes = markedScenes.Count;
            var animations = markedAnimations.Count;
            if (scenes == 0 && animations == 0) return;
            var parts = new List<string>();
            if (scenes > 0) parts.Add($"{scenes} scène(s)");
            if (animations > 0) parts.Add($"{animations} animation(s)");
            StatusNotifier.Show($"{partGroupName}{partSuffix} : {string.Join(" et ", parts)} sélectionnée(s) · clic droit → Supprimer, ou touche Suppr");
        }

        /// <summary>Vide la sélection (un clic simple sur une scène ou une animation la vide aussi).</summary>
        public void ClearMarks()
        {
            foreach (var button in _markedScenes) button.IsMarked = false;
            foreach (var button in _markedAnimations) button.IsMarked = false;
            _markedScenes.Clear();
            _markedAnimations.Clear();
        }

        /// <summary>Scènes ou animations sélectionnées dans cette partie.</summary>
        public bool HasMarks => markedScenes.Count > 0 || markedAnimations.Count > 0;

        /// <summary>Touche Suppr : supprime les scènes et animations sélectionnées (après confirmation).</summary>
        public void DeleteMarked()
        {
            if (ShowLock.Refuse("supprimer des scènes ou des animations")) return;
            var scenes = markedScenes;
            var animations = markedAnimations;
            if (scenes.Count == 0 && animations.Count == 0) return;
            var parts = new List<string>();
            if (scenes.Count > 0) parts.Add($"{scenes.Count} scène(s) ({names(scenes.Select(x => x.Scene?.Name))})");
            if (animations.Count > 0) parts.Add($"{animations.Count} animation(s) ({names(animations.Select(x => x.Animation?.Name))})");
            if (!UserPrompts.ConfirmDelete(FindForm(),
                $"Supprimer {string.Join(" et ", parts)}{partSuffix} du groupe « {partGroupName} » ?" +
                (scenes.Count > 0 ? "\nLes scènes seront aussi retirées des animations qui les utilisent." : ""))) return;

            using (ShowStore.Current.BeginChange($"Supprimer {string.Join(" et ", parts)} de « {partGroupName} »"))
            {
                deleteScenes(scenes);
                deleteAnimations(animations);
            }
        }

        private static string names(IEnumerable<string> list)
        {
            var all = list.Where(x => !string.IsNullOrEmpty(x)).ToList();
            return all.Count <= 8 ? string.Join(", ", all) : string.Join(", ", all.Take(8)) + "…";
        }

        #region Menus

        private void ScenePanel_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            _currentSceneButton = null;
            SceneContextMenu.Show((Control)sender, e.Location);
        }

        private void AnimationPanel_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            _currentAnimationButton = null;
            AnimationContextMenu.Show((Control)sender, e.Location);
        }

        /// <summary>Scènes visées par « Supprimer » : la sélection si la scène cliquée en fait partie.</summary>
        private List<HSceneButton> sceneDeleteTargets()
        {
            var marked = markedScenes;
            if (_currentSceneButton == null) return marked;
            return marked.Contains(_currentSceneButton) ? marked : new List<HSceneButton> { _currentSceneButton };
        }

        private List<HAnimationButton> animationDeleteTargets()
        {
            var marked = markedAnimations;
            if (_currentAnimationButton == null) return marked;
            return marked.Contains(_currentAnimationButton) ? marked : new List<HAnimationButton> { _currentAnimationButton };
        }

        private void updateSceneMenu()
        {
            var targets = sceneDeleteTargets();
            DeleteMenuItem.Visible = targets.Count > 0;
            DeleteMenuItem.Text = targets.Count > 1 ? $"Supprimer les {targets.Count} scènes sélectionnées" : "Supprimer";
            _unmarkScenesMenuItem.Visible = markedScenes.Count > 0;
            var count = allSceneButtons().Count();
            _clearScenesMenuItem.Text = $"Vider les scènes{partSuffix} ({count})";
            _clearScenesMenuItem.Enabled = count > 0;
            updateSplitItems(SceneContextMenu, _sceneSplitItems);
        }

        /// <summary>Partie Lyres : « Une liste par lyre » en bas du menu (si le groupe a au moins deux lyres).</summary>
        private void updateSplitItems(ContextMenuStrip menu, List<ToolStripItem> items)
        {
            foreach (var item in items)
            {
                menu.Items.Remove(item);
                item.Dispose();
            }
            items.Clear();
            if (_owner == null) return;
            var split = createSplitMenuItem();
            if (split == null) return;
            items.Add(new ToolStripSeparator());
            items.Add(split);
            var modes = createLyreModeMenuItem();
            if (modes != null) items.Add(modes);
            foreach (var item in items) menu.Items.Add(item);
        }

        private void updateAnimationMenu()
        {
            var targets = animationDeleteTargets();
            var single = _currentAnimationButton != null && targets.Count == 1;
            DeleteAnimationMenuItem.Visible = targets.Count > 0;
            DeleteAnimationMenuItem.Text = targets.Count > 1 ? $"Supprimer les {targets.Count} animations sélectionnées" : "Supprimer";
            // Les actions d'une animation (arrêter, défaut, ajouter des pas) seulement sur un bouton
            if (!single) _stopAnimationMenuItem.Visible = false;
            _saveDefaultMenuItem.Visible = single;
            _addStepsMenuItem.Visible = single;
            _unmarkAnimationsMenuItem.Visible = markedAnimations.Count > 0;
            var count = Animations?.Count ?? 0;
            _clearAnimationsMenuItem.Text = $"Vider les animations{partSuffix} ({count})";
            _clearAnimationsMenuItem.Enabled = count > 0;
            updateSplitItems(AnimationContextMenu, _animationSplitItems);
        }

        #endregion

        #region Suppression

        private void DeleteSceneMenuItem_Click(object sender, EventArgs e)
        {
            if (ShowLock.Refuse("supprimer des scènes")) return;
            var targets = sceneDeleteTargets();
            if (targets.Count == 0) return;
            var question = targets.Count == 1
                ? $"Supprimer la scène {targets[0].Scene.Name}{partSuffix} du groupe « {partGroupName} » ?"
                : $"Supprimer les {targets.Count} scènes sélectionnées ({names(targets.Select(x => x.Scene?.Name))}){partSuffix} du groupe « {partGroupName} » ?";
            question += targets.Count == 1
                ? "\nElle sera aussi retirée des animations qui l'utilisent."
                : "\nElles seront aussi retirées des animations qui les utilisent.";
            if (!UserPrompts.ConfirmDelete(FindForm(), question)) return;

            using (ShowStore.Current.BeginChange(targets.Count == 1
                ? $"Supprimer la scène {targets[0].Scene.Name} de « {partGroupName} »"
                : $"Supprimer {targets.Count} scènes de « {partGroupName} »"))
            {
                deleteScenes(targets);
            }
        }

        private void DeleteAnimationMenuItem_Click(object sender, EventArgs e)
        {
            if (ShowLock.Refuse("supprimer des animations")) return;
            var targets = animationDeleteTargets();
            if (targets.Count == 0) return;
            var question = targets.Count == 1
                ? $"Supprimer l'animation {targets[0].Animation.Name}{partSuffix} du groupe « {partGroupName} » ?"
                : $"Supprimer les {targets.Count} animations sélectionnées ({names(targets.Select(x => x.Animation?.Name))}){partSuffix} du groupe « {partGroupName} » ?";
            if (!UserPrompts.ConfirmDelete(FindForm(), question)) return;

            using (ShowStore.Current.BeginChange(targets.Count == 1
                ? $"Supprimer l'animation {targets[0].Animation.Name} de « {partGroupName} »"
                : $"Supprimer {targets.Count} animations de « {partGroupName} »"))
            {
                deleteAnimations(targets);
            }
        }

        /// <summary>« Vider les scènes » : toutes les pages de la partie.</summary>
        private void clearScenes()
        {
            if (ShowLock.Refuse("vider les scènes")) return;
            var buttons = allSceneButtons().ToList();
            if (buttons.Count == 0) return;
            if (!UserPrompts.ConfirmDelete(FindForm(),
                $"Vider les scènes{partSuffix} du groupe « {partGroupName} » ?\n" +
                $"Les {buttons.Count} scène(s) de toutes les pages seront supprimées et retirées des animations.")) return;

            using (ShowStore.Current.BeginChange($"Vider les scènes{partSuffix} de « {partGroupName} »"))
            {
                deleteScenes(buttons);
            }
            StatusNotifier.Show($"{partGroupName} : {buttons.Count} scène(s){partSuffix} supprimée(s)");
        }

        /// <summary>« Vider les animations » de la partie.</summary>
        private void clearAnimations()
        {
            if (ShowLock.Refuse("vider les animations")) return;
            var buttons = AnimationPanel.Controls.OfType<HAnimationButton>().ToList();
            if (buttons.Count == 0) return;
            if (!UserPrompts.ConfirmDelete(FindForm(),
                $"Vider les animations{partSuffix} du groupe « {partGroupName} » ?\n" +
                $"Les {buttons.Count} animation(s) seront supprimées (les scènes sont gardées).")) return;

            using (ShowStore.Current.BeginChange($"Vider les animations{partSuffix} de « {partGroupName} »"))
            {
                deleteAnimations(buttons);
            }
            StatusNotifier.Show($"{partGroupName} : {buttons.Count} animation(s){partSuffix} supprimée(s)");
        }

        private void deleteScenes(IEnumerable<HSceneButton> buttons)
        {
            var any = false;
            foreach (var button in buttons.ToList())
            {
                var scene = button.Scene;
                if (scene == null) continue;
                _sceneRepository.DeleteScene(scene.Key);
                foreach (var page in Group.ScenePages) page.Scenes.Remove(scene);
                button.Parent?.Controls.Remove(button);
                _markedScenes.Remove(button);
                if (_currentSceneButton == button) _currentSceneButton = null;
                if (_flashingSceneButton == button)
                {
                    EndSceneFlash(scene);
                    _flashingSceneButton = null;
                }
                button.Dispose();
                removeSceneFromAnimations(scene);
                any = true;
            }
            if (any) RefreshShortcuts();
        }

        private void deleteAnimations(IEnumerable<HAnimationButton> buttons)
        {
            var any = false;
            foreach (var button in buttons.ToList())
            {
                var animation = button.Animation;
                if (animation == null) continue;
                if (animation == _currentAnimation) StopAnimation();
                if (animation == _captureTarget) CancelAnimationCapture();
                if (animation == _editedAnimation) _editedAnimation = null;
                _animationRepository.DeleteAnimation(animation.Key);
                Animations.Remove(animation);
                AnimationPanel.Controls.Remove(button);
                _markedAnimations.Remove(button);
                if (_currentAnimationButton == button) _currentAnimationButton = null;
                button.Dispose();
                any = true;
            }
            if (!any) return;
            RefreshShortcuts();
            refreshAnimationEditor();
        }

        #endregion
    }
}
