using HLight.Services;
using MetroFramework.Forms;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Forms
{
    /// <summary>Aide F1 : tous les raccourcis clavier et souris, par thème.</summary>
    public class ShortcutsHelpForm : MetroForm
    {
        public ShortcutsHelpForm()
        {
            Text = "Raccourcis clavier";
            // Aussi haute que l'écran le permet ; le reste défile
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(960, screen.Width - 40), Math.Min(900, screen.Height - 40));
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Resizable = false;
            ShowInTaskbar = false;
            KeyPreview = true;

            // Liste dans une zone qui défile (molette, barre, flèches, Page préc. / suiv.)
            var host = new ScrollHost { Dock = DockStyle.Fill, AutoScroll = true };
            var view = new ShortcutsView { Location = Point.Empty };
            host.Controls.Add(view);
            void layoutView()
            {
                var width = host.ClientSize.Width - (host.VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth);
                view.Size = new Size(Math.Max(200, width), view.MeasureHeight(Math.Max(200, width)));
            }
            host.Resize += (s, e) => layoutView();
            var footer = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                Text = "Molette ou flèches pour faire défiler · Échap ou F1 pour fermer",
                TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Segoe UI", 9.5F)
            };
            Controls.Add(host);
            Controls.Add(footer);
            ThemeManager.Apply(this);
            footer.BackColor = ThemeManager.Palette.Surface;
            footer.ForeColor = ThemeManager.Palette.MutedText;
            host.BackColor = ThemeManager.Palette.Surface;
            Shown += (s, e) =>
            {
                layoutView();
                host.Focus();
            };

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F1 || e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    Close();
                    return;
                }
                int? delta = null;
                switch (e.KeyCode)
                {
                    case Keys.Down: delta = 40; break;
                    case Keys.Up: delta = -40; break;
                    case Keys.PageDown: case Keys.Space: delta = host.ClientSize.Height - 40; break;
                    case Keys.PageUp: delta = -(host.ClientSize.Height - 40); break;
                    case Keys.Home: delta = int.MinValue / 2; break;
                    case Keys.End: delta = int.MaxValue / 2; break;
                }
                if (delta == null) return;
                e.Handled = true;
                var y = Math.Max(0, Math.Min(view.Height, -host.AutoScrollPosition.Y + delta.Value));
                host.AutoScrollPosition = new Point(0, y);
            };
        }

        /// <summary>Zone qui défile : la molette fonctionne même si le clic est sur la liste dessinée.</summary>
        private sealed class ScrollHost : Panel
        {
            public ScrollHost()
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
            }

            // Flèches : défilement (et non passage au contrôle suivant)
            protected override bool IsInputKey(Keys keyData)
            {
                var key = keyData & Keys.KeyCode;
                return key == Keys.Up || key == Keys.Down || base.IsInputKey(keyData);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                Focus();
            }
        }

        /// <summary>Liste dessinée : touches en « pastilles », descriptions à droite, sur deux colonnes.</summary>
        private sealed class ShortcutsView : Control, IThemeable
        {
            private const int ColumnGap = 40;
            private const int RowGap = 7;
            private const int ChipHeight = 22;
            private static readonly Font TitleFont = new Font("Segoe UI", 11F, FontStyle.Bold);
            private static readonly Font ChipFont = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            private static readonly Font TextFont = new Font("Segoe UI", 9.5F);

            public ShortcutsView()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            }

            public void ApplyTheme()
            {
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var palette = ThemeManager.Palette;
                g.Clear(palette.Surface);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var sections = KeyboardShortcuts.HelpSections;
                var columnWidth = (Width - ColumnGap) / 2;
                var half = splitIndex(g, sections, columnWidth);
                drawColumn(g, sections.Take(half).ToList(), 0, columnWidth);
                drawColumn(g, sections.Skip(half).ToList(), columnWidth + ColumnGap, columnWidth);
            }

            /// <summary>Hauteur de la liste pour cette largeur (la plus haute des deux colonnes).</summary>
            public int MeasureHeight(int width)
            {
                using (var g = CreateGraphics())
                {
                    var sections = KeyboardShortcuts.HelpSections;
                    var columnWidth = (width - ColumnGap) / 2;
                    var half = splitIndex(g, sections, columnWidth);
                    return Math.Max(drawColumn(g, sections.Take(half).ToList(), 0, columnWidth, measureOnly: true),
                        drawColumn(g, sections.Skip(half).ToList(), 0, columnWidth, measureOnly: true)) + 8;
                }
            }

            /// <summary>Nombre de thèmes de la colonne de gauche : les deux colonnes les plus égales possible.</summary>
            private int splitIndex(Graphics g, IReadOnlyList<KeyboardShortcuts.Section> sections, int columnWidth)
            {
                var best = (sections.Count + 1) / 2;
                var bestHeight = int.MaxValue;
                for (int i = 1; i < sections.Count; i++)
                {
                    var height = Math.Max(drawColumn(g, sections.Take(i).ToList(), 0, columnWidth, measureOnly: true),
                        drawColumn(g, sections.Skip(i).ToList(), 0, columnWidth, measureOnly: true));
                    if (height < bestHeight)
                    {
                        bestHeight = height;
                        best = i;
                    }
                }
                return best;
            }

            /// <summary>Dessine (ou mesure) une colonne de thèmes ; renvoie sa hauteur.</summary>
            private int drawColumn(Graphics g, IList<KeyboardShortcuts.Section> sections, int x, int width, bool measureOnly = false)
            {
                if (sections.Count == 0) return 0;
                var palette = ThemeManager.Palette;
                // Colonne des touches : largeur de la plus longue
                var keyWidth = sections.SelectMany(s => s.Entries).Max(entry => measureKeys(g, entry.Keys)) + 16;
                var y = 0;
                foreach (var section in sections)
                {
                    if (!measureOnly) TextRenderer.DrawText(g, section.Title, TitleFont, new Point(x, y), palette.Text);
                    y += 28;
                    if (!measureOnly)
                    {
                        using (var pen = new Pen(palette.Border)) g.DrawLine(pen, x, y - 4, x + width, y - 4);
                    }

                    foreach (var entry in section.Entries)
                    {
                        if (!measureOnly) drawKeys(g, entry.Keys, x, y);
                        var textBounds = new Rectangle(x + keyWidth, y + 2, width - keyWidth, 200);
                        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
                        if (!measureOnly) TextRenderer.DrawText(g, entry.Description, TextFont, textBounds, palette.Text, flags);
                        var textHeight = TextRenderer.MeasureText(g, entry.Description, TextFont, textBounds.Size, flags).Height;
                        y += Math.Max(ChipHeight, textHeight + 2) + RowGap;
                    }
                    y += 14;
                }
                return y;
            }

            // « Ctrl+Y / Ctrl+Maj+Z » : alternatives séparées par « ou », touches d'un combo par « + »
            private static IEnumerable<string[]> parse(string keys) =>
                keys.Split(new[] { " / " }, StringSplitOptions.None).Select(a => a.Split('+'));

            private int measureKeys(Graphics g, string keys)
            {
                return drawKeys(g, keys, 0, 0, measureOnly: true);
            }

            private int drawKeys(Graphics g, string keys, int x, int y, bool measureOnly = false)
            {
                var palette = ThemeManager.Palette;
                var start = x;
                var first = true;
                foreach (var combo in parse(keys))
                {
                    if (!first) x += drawText(g, "ou", x, y, palette.MutedText, measureOnly);
                    first = false;
                    for (int i = 0; i < combo.Length; i++)
                    {
                        if (i > 0) x += drawText(g, "+", x, y, palette.MutedText, measureOnly);
                        x += drawChip(g, combo[i], x, y, measureOnly);
                    }
                }
                return x - start;
            }

            private int drawText(Graphics g, string text, int x, int y, Color color, bool measureOnly)
            {
                var size = TextRenderer.MeasureText(g, text, TextFont, Size.Empty, TextFormatFlags.NoPadding);
                if (!measureOnly)
                {
                    TextRenderer.DrawText(g, text, TextFont, new Point(x + 4, y + (ChipHeight - size.Height) / 2), color,
                        TextFormatFlags.NoPadding);
                }
                return size.Width + 8;
            }

            private int drawChip(Graphics g, string key, int x, int y, bool measureOnly)
            {
                var textSize = TextRenderer.MeasureText(g, key, ChipFont, Size.Empty, TextFormatFlags.NoPadding);
                var width = Math.Max(ChipHeight, textSize.Width + 14);
                if (!measureOnly)
                {
                    var palette = ThemeManager.Palette;
                    var bounds = new Rectangle(x, y, width, ChipHeight);
                    using (var path = rounded(bounds, 4))
                    using (var fill = new SolidBrush(palette.Input))
                    using (var pen = new Pen(palette.Border))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(pen, path);
                    }
                    TextRenderer.DrawText(g, key, ChipFont, bounds, palette.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                return width;
            }

            private static GraphicsPath rounded(Rectangle r, int radius)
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
}
