using MetroFramework.Controls;
using System;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace HLight.Services
{
    /// <summary>
    /// Le focus clavier ne reste que dans un champ de saisie volontairement cliqué.
    /// Un clic ailleurs (groupe, bouton, onglet, LED, fader...) le rend à la fenêtre :
    /// plus de champ qui reste en surbrillance, et les raccourcis clavier refonctionnent
    /// (ils sont ignorés tant qu'un champ de saisie a le focus).
    /// Entrée ou Échap dans un champ termine aussi la saisie.
    /// </summary>
    public static class FocusManager
    {
        private static readonly ConditionalWeakTable<Control, object> _hooked = new ConditionalWeakTable<Control, object>();

        /// <summary>Surveille le contrôle, ses enfants et ceux ajoutés plus tard.</summary>
        public static void ReleaseFocusOnClick(Control root)
        {
            hook(root);
        }

        private static readonly ConditionalWeakTable<Control, object> _handlesOwnFocus = new ConditionalWeakTable<Control, object>();

        /// <summary>
        /// Le contrôle gère lui-même le focus au clic (ex. bouton qui ouvre un champ « Renommer » au
        /// double-clic : le relâchement de la souris ne doit pas le refermer aussitôt).
        /// </summary>
        public static void HandlesOwnFocus(Control control)
        {
            if (control != null && !_handlesOwnFocus.TryGetValue(control, out _)) _handlesOwnFocus.Add(control, null);
        }

        /// <summary>Retire le focus de tout contrôle : il revient à la fenêtre.</summary>
        public static void ClearFocus(Control anyControl)
        {
            var form = anyControl?.FindForm();
            if (form == null || form.IsDisposed) return;
            form.ActiveControl = null;
        }

        /// <summary>Champ de saisie (ou partie d'un champ : bouton d'un NumericUpDown, TextBox interne d'un MetroTextBox...).</summary>
        public static bool IsTextInput(Control control)
        {
            for (var current = control; current != null; current = current.Parent)
            {
                if (current is TextBoxBase || current is UpDownBase || current is MetroTextBox
                    || (current is ComboBox combo && !isListOnly(combo)))
                {
                    return true;
                }
            }
            return false;
        }

        private static void hook(Control control)
        {
            if (control == null || _hooked.TryGetValue(control, out _)) return;
            _hooked.Add(control, null);

            if (control is ComboBox listCombo && isListOnly(listCombo))
            {
                // Liste déroulante (ex. port COM) : le focus part une fois le choix fait.
                // Sinon les lettres des raccourcis changent la sélection de la liste.
                // (Pas de MouseUp ici : retirer le focus refermerait la liste aussitôt ouverte.)
                listCombo.DropDownClosed += ListCombo_DropDownClosed;
            }
            else if (IsTextInput(control))
            {
                control.KeyDown += TextInput_KeyDown;
            }
            else
            {
                control.MouseUp += Control_MouseUp;
            }

            foreach (Control child in control.Controls)
            {
                hook(child);
            }
            control.ControlAdded += (s, e) => hook(e.Control);
        }

        private static void Control_MouseUp(object sender, MouseEventArgs e)
        {
            if (_handlesOwnFocus.TryGetValue((Control)sender, out _)) return;
            var form = ((Control)sender).FindForm();
            if (form == null || !form.IsHandleCreated) return;

            // Après la fin du traitement du clic : retirer le focus pendant le clic
            // d'un bouton annulerait son événement Click
            form.BeginInvoke((Action)(() =>
            {
                if (!form.IsDisposed) form.ActiveControl = null;
            }));
        }

        private static void ListCombo_DropDownClosed(object sender, EventArgs e)
        {
            var form = ((Control)sender).FindForm();
            if (form == null || !form.IsHandleCreated) return;
            form.BeginInvoke((Action)(() =>
            {
                if (!form.IsDisposed) form.ActiveControl = null;
            }));
        }

        private static bool isListOnly(ComboBox combo)
        {
            return combo.DropDownStyle == ComboBoxStyle.DropDownList;
        }

        private static void TextInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter && e.KeyCode != Keys.Escape) return;
            if (sender is TextBoxBase textBox && textBox.Multiline) return;

            e.Handled = true;
            e.SuppressKeyPress = true; // pas de « ding » sur Entrée
            ClearFocus((Control)sender);
        }
    }
}
