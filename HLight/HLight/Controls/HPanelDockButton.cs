using HLight.Services;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Petit bouton dans le coin d'un panneau : le détacher dans une fenêtre, ou l'y remettre.
    /// Icône dessinée (deux fenêtres superposées / fenêtre avec panneau ancré), couleurs du thème.
    /// Ne prend jamais le focus.
    /// </summary>
    public class HPanelDockButton : Control, IThemeable
    {
        private bool _detached;
        private bool _hover;

        public HPanelDockButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Size = new Size(26, 22);
            Cursor = Cursors.Hand;
        }

        /// <summary>true : le panneau est dans une fenêtre à part (le bouton le rattache).</summary>
        public bool Detached
        {
            get { return _detached; }
            set
            {
                if (_detached == value) return;
                _detached = value;
                Invalidate();
            }
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = ThemeManager.Palette;
            var g = e.Graphics;
            var background = _hover ? palette.Hover : (Parent?.BackColor ?? palette.Surface);
            g.Clear(background);

            var color = _hover ? ThemeManager.Accent : palette.MutedText;
            using (var pen = new Pen(color, 1.5f))
            using (var brush = new SolidBrush(color))
            using (var fill = new SolidBrush(background))
            {
                var cx = Width / 2;
                var cy = Height / 2;
                if (!_detached)
                {
                    // Détacher : deux fenêtres décalées
                    var back = new Rectangle(cx - 8, cy - 3, 11, 8);
                    var front = new Rectangle(cx - 3, cy - 7, 11, 8);
                    g.DrawRectangle(pen, back);
                    g.FillRectangle(fill, front);
                    g.DrawRectangle(pen, front);
                    g.FillRectangle(brush, front.X, front.Y, front.Width, 2);
                }
                else
                {
                    // Rattacher : fenêtre avec un panneau ancré à droite
                    var frame = new Rectangle(cx - 8, cy - 6, 16, 12);
                    g.DrawRectangle(pen, frame);
                    g.FillRectangle(brush, frame.Right - 6, frame.Y, 6, frame.Height);
                }
            }
        }
    }
}
