using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace HLight.Services
{
    /// <summary>
    /// Mode Show verrouillé (Ctrl+L) : pendant le spectacle, plus aucune modification du show (déplacer une LED,
    /// supprimer une scène, changer une adresse, enregistrer une ambiance…), seulement les commandes live
    /// (scènes, animations, flashs, ambiances, conducteur, tempo, effets, blackout, faders, pavé de position).
    /// Chaque action d'édition demande <see cref="Refuse"/> ; une modification qui passerait quand même est
    /// annulée par la fenêtre principale. Le verrou n'est pas enregistré : HLight démarre déverrouillé.
    /// </summary>
    public static class ShowLock
    {
        public const Keys Shortcut = Keys.Control | Keys.L;

        /// <summary>Couleur du verrou (bouton, bandeau) : bien visible dans les deux thèmes.</summary>
        public static readonly Color LockedColor = Color.FromArgb(200, 35, 60);

        public static bool IsLocked { get; private set; }

        /// <summary>Verrouillé ou déverrouillé.</summary>
        public static event EventHandler Changed;

        public static void Set(bool locked)
        {
            if (IsLocked == locked) return;
            IsLocked = locked;
            Changed?.Invoke(null, EventArgs.Empty);
            StatusNotifier.Show(locked
                ? "🔒 Show verrouillé : seules les commandes live restent actives (Ctrl+L pour déverrouiller)"
                : "🔓 Show déverrouillé : modifications possibles");
        }

        /// <summary>
        /// Action d'édition demandée : verrouillé, elle est refusée avec un message (« déplacer les LED
        /// impossible ») et la méthode renvoie true ; sinon false.
        /// </summary>
        public static bool Refuse(string action)
        {
            if (!IsLocked) return false;
            StatusNotifier.Show($"🔒 Show verrouillé : {action} impossible · Ctrl+L pour déverrouiller", isError: true);
            return true;
        }

        /// <summary>
        /// Menu contextuel : verrouillé, ses actions d'édition sont grisées à l'ouverture (et rendues au
        /// déverrouillage, à la fermeture du menu), les commandes live (<paramref name="isLive"/>) restent.
        /// Sans commande live à montrer, le menu ne s'ouvre pas et <paramref name="action"/> est refusée.
        /// À brancher après les autres gestionnaires d'ouverture du menu (ils règlent ses éléments avant).
        /// </summary>
        public static void GuardMenu(ToolStripDropDown menu, string action, Func<ToolStripItem, bool> isLive = null)
        {
            var disabled = new List<ToolStripItem>();
            ToolStripLabel header = null;

            void restore()
            {
                foreach (var item in disabled)
                {
                    if (!item.IsDisposed) item.Enabled = true;
                }
                disabled.Clear();
                if (header != null)
                {
                    menu.Items.Remove(header);
                    header.Dispose();
                    header = null;
                }
            }

            menu.Opening += (s, e) =>
            {
                restore();
                if (!IsLocked || e.Cancel) return;
                var anyLive = false;
                foreach (ToolStripItem item in menu.Items)
                {
                    if (item is ToolStripSeparator || !item.Available) continue;
                    if (isLive != null && isLive(item))
                    {
                        anyLive |= item.Enabled;
                        continue;
                    }
                    if (!item.Enabled) continue;
                    item.Enabled = false;
                    disabled.Add(item);
                }
                if (!anyLive)
                {
                    e.Cancel = true;
                    restore();
                    Refuse(action);
                    return;
                }
                header = new ToolStripLabel("🔒 Show verrouillé : commandes live seulement") { ForeColor = LockedColor };
                menu.Items.Insert(0, header);
            };
            menu.Closed += (s, e) => restore();
        }
    }
}
