using HLight.Models;
using HLight.Services;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Bouton d'animation. Bordure d'accent : en lecture (pointillés : en pause) ;
    /// point orange : vitesse ou fondu modifiés en direct (valeurs par défaut intactes).
    /// </summary>
    public partial class HAnimationButton : HMiniButton
    {
        private static readonly Color ModifiedColor = Color.FromArgb(255, 140, 0);

        private bool _isPlaying, _isPaused, _isModified, _isEdited;

        /// <summary>Largeur maximale : au-delà, le nom est coupé (…).</summary>
        public const int MaxWidth = 120;

        /// <summary>Marge autour du nom : la touche du clavier (en bas à droite) et le point orange (en haut à droite).</summary>
        private const int TextMargin = 18;

        public Animation Animation { get; set; }

        public HAnimationButton()
        {
            this.TabIndex = 1;
            this.UseSelectable = true;
        }

        /// <summary>Le bouton s'élargit à la taille de son nom (au moins carré, au plus <see cref="MaxWidth"/>).</summary>
        protected override void OnTextChanged(System.EventArgs e)
        {
            base.OnTextChanged(e);
            fitWidth();
        }

        private void fitWidth()
        {
            var font = MetroFramework.MetroFonts.Button(FontSize, FontWeight);
            var textWidth = TextRenderer.MeasureText(Text ?? "", font, Size.Empty, TextFormatFlags.NoPadding).Width;
            var width = System.Math.Max(ButtonSize, System.Math.Min(MaxWidth, textWidth + TextMargin));
            if (Width != width) Width = width;
        }

        public void SetState(bool isPlaying, bool isPaused, bool isModified, bool isEdited)
        {
            if (_isPlaying == isPlaying && _isPaused == isPaused && _isModified == isModified && _isEdited == isEdited) return;
            _isPlaying = isPlaying;
            _isPaused = isPaused;
            _isModified = isModified;
            _isEdited = isEdited;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            if (_isPlaying || _isPaused)
            {
                using (var pen = new Pen(ThemeManager.Accent, 2f))
                {
                    if (_isPaused) pen.DashStyle = DashStyle.Dash;
                    g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
                }
            }
            else if (_isEdited)
            {
                using (var pen = new Pen(ThemeManager.Palette.MutedText))
                {
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            }

            if (_isModified)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brush = new SolidBrush(ModifiedColor))
                {
                    g.FillEllipse(brush, Width - 9, 3, 6, 6);
                }
            }
        }
    }
}
