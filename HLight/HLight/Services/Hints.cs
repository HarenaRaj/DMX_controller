using System.Windows.Forms;

namespace HLight.Services
{
    /// <summary>
    /// Info-bulles de l'application (une seule ToolTip partagée).
    /// Une info-bulle posée sur un contrôle l'est aussi sur ses enfants (image, libellés...),
    /// sinon elle n'apparaît pas quand la souris est sur eux.
    /// </summary>
    public static class Hints
    {
        private static readonly ToolTip _toolTip = new ToolTip
        {
            InitialDelay = 600,
            ReshowDelay = 200,
            AutoPopDelay = 12000,
            ShowAlways = true
        };

        public static void Set(Control control, string text, bool includeChildren = true)
        {
            if (control == null || control.IsDisposed) return;
            if (_toolTip.GetToolTip(control) != text)
            {
                var isNew = string.IsNullOrEmpty(_toolTip.GetToolTip(control));
                _toolTip.SetToolTip(control, text);
                // Contrôles recréés souvent (boutons de scène...) : libérés de la ToolTip avec eux
                if (isNew) control.Disposed += (s, e) => _toolTip.SetToolTip((Control)s, null);
            }
            if (!includeChildren) return;
            foreach (Control child in control.Controls)
            {
                Set(child, text);
            }
        }
    }
}
