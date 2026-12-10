using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HLight.Services
{
    /// <summary>
    /// Suspend le dessin de zones de la fenêtre pendant une grosse mise à jour (chargement
    /// d'un show, Annuler / Rétablir) puis les redessine en une seule fois : pas de clignotement
    /// ni de contrôles qui apparaissent un par un.
    /// <c>using (new DrawingFreeze(panel1, panel2)) { ... }</c>
    /// </summary>
    public sealed class DrawingFreeze : IDisposable
    {
        private const int WM_SETREDRAW = 0x000B;
        private const uint RDW_INVALIDATE = 0x0001;
        private const uint RDW_ERASE = 0x0004;
        private const uint RDW_ALLCHILDREN = 0x0080;
        private const uint RDW_UPDATENOW = 0x0100;
        private const uint RDW_FRAME = 0x0400;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hWnd, IntPtr rectUpdate, IntPtr regionUpdate, uint flags);

        private readonly List<Control> _frozen = new List<Control>();

        public DrawingFreeze(params Control[] controls)
        {
            foreach (var control in controls)
            {
                // Fenêtre pas encore affichée (démarrage) : rien à geler
                if (control == null || !control.IsHandleCreated || !control.Visible) continue;
                SendMessage(control.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                _frozen.Add(control);
            }
        }

        public void Dispose()
        {
            foreach (var control in _frozen)
            {
                if (control.IsDisposed || !control.IsHandleCreated) continue;
                SendMessage(control.Handle, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                RedrawWindow(control.Handle, IntPtr.Zero, IntPtr.Zero,
                    RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN | RDW_UPDATENOW);
            }
            _frozen.Clear();
        }
    }
}
