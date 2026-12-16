using HLight.Services;
using System;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Show verrouillé (<see cref="ShowLock"/>) dans un groupe : les boutons « + », supprimer, renommer, la poignée…
    /// refusent l'action ; les menus contextuels ne gardent que les commandes live (arrêter l'animation, désélectionner,
    /// mode des lyres joué sans être enregistré) ; le nom du groupe n'est plus modifiable.
    /// </summary>
    public partial class HGroupControl
    {
        private void setupShowLock()
        {
            bool live(ToolStripItem item) =>
                item == _stopAnimationMenuItem || item == _unmarkScenesMenuItem || item == _unmarkAnimationsMenuItem
                || (item.Text ?? "").StartsWith("Animations des lyres");
            // Après les ouvertures qui règlent ces menus (setupAnimations, setupSelection)
            ShowLock.GuardMenu(SceneContextMenu, "modifier les scènes", live);
            ShowLock.GuardMenu(AnimationContextMenu, "modifier les animations", live);
            ShowLock.GuardMenu(LedContextMenu, "retirer une LED du groupe");

            EventHandler changed = (s, e) => applyShowLock();
            ShowLock.Changed += changed;
            Disposed += (s, e) => ShowLock.Changed -= changed;
            applyShowLock();
        }

        private void applyShowLock()
        {
            NameGroupText.ReadOnly = ShowLock.IsLocked;
        }
    }
}
