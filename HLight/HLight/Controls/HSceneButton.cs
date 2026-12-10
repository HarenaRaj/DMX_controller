using HLight.Models;
using HLight.Services;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Bouton de scène : aperçu des couleurs de la scène (une bande par LED, voir <see cref="ScenePreview"/>),
    /// numéro en bas à gauche, touche du clavier en bas à droite.
    /// </summary>
    public partial class HSceneButton : HMiniButton
    {
        /// <summary>Couleur du mode enregistrement d'une animation (numéros de pas, bordure du groupe).</summary>
        public static readonly Color CaptureColor = Color.FromArgb(220, 50, 50);

        public const int SceneButtonWidth = 40;

        private static readonly Font NumberFont = new Font("Segoe UI", 7.5F, FontStyle.Bold);
        private static readonly Font StepFont = new Font("Segoe UI", 6.75F, FontStyle.Bold);
        private string _stepText;
        private bool _isHovered, _isPressed;

        public Scene Scene { get; set; }

        public HSceneButton()
        {
            this.Size = new Size(SceneButtonWidth, ButtonSize);
            this.TabIndex = 1;
            this.UseSelectable = true;
        }

        /// <summary>Numéros de pas de la scène dans l'animation en cours d'enregistrement (null = aucun).</summary>
        public string StepText
        {
            get => _stepText;
            set
            {
                if (_stepText == value) return;
                _stepText = value;
                Invalidate();
            }
        }

        protected override bool PaintsItself => true;

        protected override void PaintButton(PaintEventArgs e)
        {
            var g = e.Graphics;
            var palette = ThemeManager.Palette;

            using (var background = new SolidBrush(_isPressed ? palette.Hover : palette.Surface))
            {
                g.FillRectangle(background, ClientRectangle);
            }

            // Aperçu de la scène
            var swatch = new Rectangle(3, 3, Width - 6, Height - 15);
            ScenePreview.Paint(g, swatch, Scene, palette.Surface);
            using (var pen = new Pen(palette.Border))
            {
                g.DrawRectangle(pen, swatch.X - 1, swatch.Y - 1, swatch.Width + 1, swatch.Height + 1);
            }

            // Numéro de la scène sous l'aperçu (la touche est dessinée à droite par HMiniButton)
            TextRenderer.DrawText(g, Text, NumberFont, new Rectangle(3, Height - 12, Width - 6, 12), palette.Text,
                TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

            var border = !string.IsNullOrEmpty(_stepText) ? CaptureColor
                : _isHovered ? ThemeManager.Accent
                : palette.Border;
            using (var pen = new Pen(border, string.IsNullOrEmpty(_stepText) ? 1f : 2f))
            {
                if (pen.Width > 1) g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
                else g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }

            // Enregistrement d'une animation : numéros de pas sur l'aperçu, lisibles quelle que soit la couleur
            if (!string.IsNullOrEmpty(_stepText))
            {
                var size = TextRenderer.MeasureText(_stepText, StepFont, Size.Empty, TextFormatFlags.NoPadding);
                var badge = new Rectangle(3, 3, Math.Min(size.Width + 4, Width - 6), size.Height);
                using (var brush = new SolidBrush(palette.Surface))
                {
                    g.FillRectangle(brush, badge);
                }
                TextRenderer.DrawText(g, _stepText, StepFont, badge, CaptureColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _isHovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _isHovered = false;
            _isPressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _isPressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _isPressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }
    }
}
