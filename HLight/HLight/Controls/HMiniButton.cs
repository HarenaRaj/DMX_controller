using HLight.Services;
using System.Drawing;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Petit bouton (scène, animation). <see cref="ShortcutText"/> affiche la touche du clavier
    /// correspondante dans le coin inférieur droit.
    /// </summary>
    public partial class HMiniButton : MetroFramework.Controls.MetroButton
    {
        public const int ButtonSize = 30;

        private static readonly Font ShortcutFont = new Font("Segoe UI", 6.75F, FontStyle.Bold);
        private string _shortcutText;

        public HMiniButton()
        {
            this.Size = new System.Drawing.Size(ButtonSize, ButtonSize);
            this.TabIndex = 1;
            this.UseSelectable = true;
        }

        /// <summary>Touche du clavier affichée sur le bouton (null = aucune).</summary>
        public string ShortcutText
        {
            get => _shortcutText;
            set
            {
                if (_shortcutText == value) return;
                _shortcutText = value;
                Invalidate();
            }
        }

        /// <summary>
        /// Vrai : la classe dérivée dessine tout le bouton dans <see cref="PaintButton"/>
        /// (le rendu Metro, texte centré, est alors ignoré) ; la touche reste dessinée par-dessus.
        /// </summary>
        protected virtual bool PaintsItself => false;

        protected virtual void PaintButton(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (PaintsItself) PaintButton(e);
            else base.OnPaint(e);
            if (string.IsNullOrEmpty(_shortcutText)) return;
            var bounds = new Rectangle(0, 0, Width - 2, Height - 1);
            TextRenderer.DrawText(e.Graphics, _shortcutText, ShortcutFont, bounds, ThemeManager.Palette.MutedText,
                TextFormatFlags.Right | TextFormatFlags.Bottom | TextFormatFlags.NoPadding);
        }
    }
}
