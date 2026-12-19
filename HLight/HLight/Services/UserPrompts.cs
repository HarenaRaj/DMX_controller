using System.Drawing;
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

        /// <summary>Demande un texte court (nom de catégorie...) ; null : annulé ou vide.</summary>
        public static string AskText(IWin32Window owner, string title, string question, string initial = "")
        {
            using (var form = new Form
            {
                Text = "HLight — " + title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(380, 116),
                Font = new Font("Segoe UI", 9.5F)
            })
            {
                var label = new Label { Text = question, AutoSize = true, Location = new Point(14, 12) };
                var box = new TextBox { Text = initial ?? "", Location = new Point(16, 38), Width = 348, MaxLength = 40 };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(196, 76), Size = new Size(80, 28) };
                var cancel = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel, Location = new Point(284, 76), Size = new Size(80, 28) };
                form.Controls.AddRange(new Control[] { label, box, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                ThemeManager.Apply(form);
                if (form.ShowDialog(owner) != DialogResult.OK) return null;
                var text = box.Text.Trim();
                return text.Length == 0 ? null : text;
            }
        }
    }
}
