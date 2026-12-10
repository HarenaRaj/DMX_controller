using HLight.Models;
using HLight.Services;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Pas d'une animation dans l'éditeur (onglet « Liste des animations ») : page·scène.
    /// Fond d'accent : pas en cours de lecture.
    /// </summary>
    public class HStepChip : Control, IThemeable
    {
        public const int ChipHeight = 22;

        // Partagée : une police par pastille ne serait jamais libérée (les pas sont recréés souvent)
        private static readonly Font ChipFont = new Font("Segoe UI", 8.25F, FontStyle.Bold);

        private bool _isCurrent;

        public Scene Scene { get; set; }
        public int StepIndex { get; set; }

        public HStepChip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            // Fond de l'onglet (thème) dessiné derrière la pastille
            BackColor = Color.Transparent;
            Font = ChipFont;
            Height = ChipHeight;
            Margin = new Padding(0, 0, 3, 0);
            Cursor = Cursors.SizeWE;
            AllowDrop = true;
        }

        public bool IsCurrent
        {
            get => _isCurrent;
            set
            {
                if (_isCurrent == value) return;
                _isCurrent = value;
                Invalidate();
            }
        }

        protected override void OnTextChanged(System.EventArgs e)
        {
            base.OnTextChanged(e);
            Width = TextRenderer.MeasureText(Text, Font).Width + 12;
            Invalidate();
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var palette = ThemeManager.Palette;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
            using (var path = roundedRectangle(bounds, 4))
            {
                if (_isCurrent)
                {
                    using (var brush = new SolidBrush(ThemeManager.Accent))
                    {
                        g.FillPath(brush, path);
                    }
                }
                using (var pen = new Pen(_isCurrent ? ThemeManager.Accent : palette.Border))
                {
                    g.DrawPath(pen, path);
                }
            }
            // Texte au-dessus, couleurs de la scène en bande sous le texte
            var stripHeight = 4;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height - stripHeight - 1),
                _isCurrent ? ThemeManager.AccentText : palette.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (Scene != null)
            {
                g.SmoothingMode = SmoothingMode.None;
                ScenePreview.Paint(g, new Rectangle(4, Height - stripHeight - 3, Width - 9, stripHeight), Scene, palette.Surface);
            }
        }

        private static GraphicsPath roundedRectangle(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            var d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
