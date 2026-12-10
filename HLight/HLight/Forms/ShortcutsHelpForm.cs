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
            Size = new Size(960, 700);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Resizable = false;
            ShowInTaskbar = false;
            KeyPreview = true;

            Controls.Add(new ShortcutsView { Dock = DockStyle.Fill });
            ThemeManager.Apply(this);

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F1 || e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    Close();
                }
            };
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
                var half = (sections.Count + 1) / 2;
                var columnWidth = (Width - ColumnGap) / 2;
                drawColumn(g, sections.Take(half).ToList(), 0, columnWidth);
                drawColumn(g, sections.Skip(half).ToList(), columnWidth + ColumnGap, columnWidth);

                TextRenderer.DrawText(g, "Échap ou F1 pour fermer", TextFont, new Rectangle(0, Height - 22, Width, 22),
                    palette.MutedText, TextFormatFlags.Right | TextFormatFlags.Bottom);
            }

            private void drawColumn(Graphics g, IList<KeyboardShortcuts.Section> sections, int x, int width)
            {
                var palette = ThemeManager.Palette;
                // Colonne des touches : largeur de la plus longue
                var keyWidth = sections.SelectMany(s => s.Entries).Max(entry => measureKeys(g, entry.Keys)) + 16;
                var y = 0;
                foreach (var section in sections)
                {
                    TextRenderer.DrawText(g, section.Title, TitleFont, new Point(x, y), palette.Text);
                    y += 28;
                    using (var pen = new Pen(palette.Border)) g.DrawLine(pen, x, y - 4, x + width, y - 4);

                    foreach (var entry in section.Entries)
                    {
                        drawKeys(g, entry.Keys, x, y);
                        var textBounds = new Rectangle(x + keyWidth, y + 2, width - keyWidth, 200);
                        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
                        TextRenderer.DrawText(g, entry.Description, TextFont, textBounds, palette.Text, flags);
                        var textHeight = TextRenderer.MeasureText(g, entry.Description, TextFont, textBounds.Size, flags).Height;
                        y += Math.Max(ChipHeight, textHeight + 2) + RowGap;
                    }
                    y += 14;
                }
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
