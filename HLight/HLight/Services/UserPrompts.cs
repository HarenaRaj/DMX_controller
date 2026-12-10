using System.Windows.Forms;

namespace HLight.Services
{
    /// <summary>Questions posées à l'utilisateur avant une action importante.</summary>
    public static class UserPrompts
    {
        /// <summary>
        /// Confirmation avant une suppression. « Non » est le bouton par défaut :
        /// Entrée appuyé par réflexe ne supprime rien.
        /// </summary>
        public static bool ConfirmDelete(IWin32Window owner, string question)
        {
            var answer = MessageBox.Show(owner,
                question + "\n\nVous pourrez revenir en arrière avec Ctrl+Z.",
                "HLight — Supprimer",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            return answer == DialogResult.Yes;
        }
    }
}
