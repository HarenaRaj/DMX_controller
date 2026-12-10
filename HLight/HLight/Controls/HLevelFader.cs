using HLight.Services;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Fader horizontal dessiné aux couleurs du thème (0 à <see cref="Maximum"/>) :
    /// on clique ou on glisse n'importe où sur la barre. Le texte est écrit dans la barre.
    /// Ne prend jamais le focus, pour laisser les raccourcis clavier à la fenêtre.
    /// </summary>
    public class HLevelFader : Control
    {
        private int _value;
        private int _maximum = 255;

        public event EventHandler ValueChanged;

        public HLevelFader()
        {
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        }

        public int Maximum
        {
            get { return _maximum; }
            set
            {
                _maximum = Math.Max(1, value);
                Value = Math.Min(_value, _maximum);
                Invalidate();
            }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                var clamped = Math.Max(0, Math.Min(_maximum, value));
                if (clamped == _value) return;
                _value = clamped;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Texte écrit dans la barre (« Intensité 80 % »...).</summary>
        public string Caption
        {
            get { return Text; }
            set
            {
                if (Text == value) return;
                Text = value;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) setFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Button == MouseButtons.Left) setFromX(e.X);
        }

        private void setFromX(int x)
        {
            var track = trackBounds();
            var ratio = (x - track.Left) / (double)Math.Max(1, track.Width);
            Value = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * _maximum);
        }

        private Rectangle trackBounds()
        {
            return new Rectangle(0, 0, Width - 1, Height - 1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = ThemeManager.Palette;
            var g = e.Graphics;
            g.Clear(palette.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var track = trackBounds();
            var fillWidth = (int)Math.Round(track.Width * _value / (double)_maximum);
            var fill = new Rectangle(track.Left, track.Top, fillWidth, track.Height);

            using (var path = roundedRect(track, 4))
            {
                using (var background = new SolidBrush(palette.Input))
                {
                    g.FillPath(background, path);
                }
                g.SetClip(path);
                using (var accent = new SolidBrush(ThemeManager.Accent))
                {
                    g.FillRectangle(accent, fill);
                }
                g.ResetClip();
                using (var border = new Pen(palette.Border))
                {
                    g.DrawPath(border, path);
                }
            }

            // Texte en couleur du thème sur le vide, en couleur sur accent sur la partie remplie
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                | TextFormatFlags.PreserveGraphicsClipping;
            var empty = new Rectangle(fill.Right, track.Top, track.Right - fill.Right + 1, track.Height + 1);
            g.SetClip(empty);
            TextRenderer.DrawText(g, Text, Font, track, palette.Text, flags);
            g.SetClip(fill);
            TextRenderer.DrawText(g, Text, Font, track, ThemeManager.AccentText, flags);
            g.ResetClip();
        }

        private static GraphicsPath roundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            var d = radius * 2;
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
