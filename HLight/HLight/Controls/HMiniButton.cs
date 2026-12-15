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
        private bool _isMarked;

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

        /// <summary>Sélectionné (Ctrl + clic) : bordure d'accent et coche en haut à gauche.</summary>
        public bool IsMarked
        {
            get => _isMarked;
            set
            {
                if (_isMarked == value) return;
                _isMarked = value;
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
            if (_isMarked) paintMark(e.Graphics);
            if (string.IsNullOrEmpty(_shortcutText)) return;
            var bounds = new Rectangle(0, 0, Width - 2, Height - 1);
            TextRenderer.DrawText(e.Graphics, _shortcutText, ShortcutFont, bounds, ThemeManager.Palette.MutedText,
                TextFormatFlags.Right | TextFormatFlags.Bottom | TextFormatFlags.NoPadding);
        }

        private void paintMark(Graphics g)
        {
            var accent = ThemeManager.Accent;
            using (var pen = new Pen(accent, 2f))
            {
                g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            }
            var box = new Rectangle(2, 2, 11, 11);
            using (var brush = new SolidBrush(accent))
            {
                g.FillRectangle(brush, box);
            }
            var smoothing = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.White, 1.6f))
            {
                g.DrawLines(pen, new[] { new PointF(4.5f, 7.5f), new PointF(6.8f, 9.8f), new PointF(10.8f, 4.8f) });
            }
            g.SmoothingMode = smoothing;
        }
    }
}
