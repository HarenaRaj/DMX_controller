using MetroFramework;
using MetroFramework.Controls;
using MetroFramework.Drawing;
using MetroFramework.Interfaces;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace HLight.Services
{
    /// <summary>
    /// Contrôle qui a besoin d'une mise à jour spécifique quand le thème change
    /// (couleurs calculées, icônes, état de sélection...). Appelé après le thème générique.
    /// </summary>
    public interface IThemeable
    {
        void ApplyTheme();
    }

    /// <summary>
    /// Couleurs utilisées pour les contrôles WinForms standards (non Metro).
    /// </summary>
    public sealed class ThemePalette
    {
        /// <summary>Fond de la zone de travail (univers des LED).</summary>
        public Color Canvas { get; set; }
        /// <summary>Fond des panneaux, menus et contrôles utilisateur.</summary>
        public Color Surface { get; set; }
        /// <summary>Fond des champs de saisie.</summary>
        public Color Input { get; set; }
        public Color Text { get; set; }
        public Color MutedText { get; set; }
        public Color Border { get; set; }
        /// <summary>Survol d'un élément de menu.</summary>
        public Color Hover { get; set; }

        public static readonly ThemePalette Light = new ThemePalette
        {
            Canvas = Color.FromArgb(227, 227, 227),
            Surface = Color.White,
            Input = Color.White,
            Text = Color.FromArgb(17, 17, 17),
            MutedText = Color.FromArgb(109, 109, 109),
            Border = Color.FromArgb(204, 204, 204),
            Hover = Color.FromArgb(230, 230, 230),
        };

        public static readonly ThemePalette Dark = new ThemePalette
        {
            Canvas = Color.FromArgb(34, 34, 34),
            Surface = Color.FromArgb(17, 17, 17),
            Input = Color.FromArgb(45, 45, 45),
            Text = Color.FromArgb(220, 220, 220),
            MutedText = Color.FromArgb(130, 130, 130),
            Border = Color.FromArgb(68, 68, 68),
            Hover = Color.FromArgb(51, 51, 51),
        };
    }

    /// <summary>
    /// Thème de l'application : Clair / Sombre + couleur d'accent (styles Metro).
    /// Le choix est enregistré dans les paramètres utilisateur.
    /// </summary>
    public static class ThemeManager
    {
        /// <summary>Couleurs d'accent proposées (tous les styles Metro sauf Default).</summary>
        public static readonly MetroColorStyle[] AccentStyles =
        {
            MetroColorStyle.Blue,
            MetroColorStyle.Teal,
            MetroColorStyle.Green,
            MetroColorStyle.Lime,
            MetroColorStyle.Yellow,
            MetroColorStyle.Orange,
            MetroColorStyle.Brown,
            MetroColorStyle.Red,
            MetroColorStyle.Pink,
            MetroColorStyle.Magenta,
            MetroColorStyle.Purple,
            MetroColorStyle.Silver,
            MetroColorStyle.Black,
            MetroColorStyle.White,
        };

        public static MetroThemeStyle Theme { get; private set; } = MetroThemeStyle.Light;
        public static MetroColorStyle Style { get; private set; } = MetroColorStyle.Blue;

        public static bool IsDark => Theme == MetroThemeStyle.Dark;
        public static ThemePalette Palette => IsDark ? ThemePalette.Dark : ThemePalette.Light;
        public static Color Accent => MetroPaint.GetStyleColor(Style);

        /// <summary>Texte lisible (noir ou blanc) posé sur la couleur d'accent.</summary>
        public static Color AccentText => GetContrastText(Accent);

        public static event EventHandler ThemeChanged;

        // Conteneurs déjà surveillés (ControlAdded) : les contrôles ajoutés plus tard prennent le thème
        private static readonly ConditionalWeakTable<Control, object> _watched = new ConditionalWeakTable<Control, object>();
        private static readonly Dictionary<Image, Image> _tintedIcons = new Dictionary<Image, Image>();

        public static string GetThemeName(MetroThemeStyle theme)
        {
            return theme == MetroThemeStyle.Dark ? "Sombre" : "Clair";
        }

        public static string GetStyleName(MetroColorStyle style)
        {
            switch (style)
            {
                case MetroColorStyle.Black: return "Noir";
                case MetroColorStyle.White: return "Blanc";
                case MetroColorStyle.Silver: return "Argent";
                case MetroColorStyle.Blue: return "Bleu";
                case MetroColorStyle.Green: return "Vert";
                case MetroColorStyle.Lime: return "Vert citron";
                case MetroColorStyle.Teal: return "Turquoise";
                case MetroColorStyle.Orange: return "Orange";
                case MetroColorStyle.Brown: return "Marron";
                case MetroColorStyle.Pink: return "Rose";
                case MetroColorStyle.Magenta: return "Magenta";
                case MetroColorStyle.Purple: return "Violet";
                case MetroColorStyle.Red: return "Rouge";
                case MetroColorStyle.Yellow: return "Jaune";
                default: return style.ToString();
            }
        }

        /// <summary>Charge le thème enregistré (à appeler au démarrage, avant d'afficher la fenêtre).</summary>
        public static void Load()
        {
            var settings = Properties.Settings.Default;
            if (Enum.TryParse(settings.Theme, out MetroThemeStyle theme) && theme != MetroThemeStyle.Default)
            {
                Theme = theme;
            }
            if (Enum.TryParse(settings.ColorStyle, out MetroColorStyle style) && style != MetroColorStyle.Default)
            {
                Style = style;
            }
        }

        public static void SetTheme(MetroThemeStyle theme)
        {
            Change(theme, Style);
        }

        public static void SetStyle(MetroColorStyle style)
        {
            Change(Theme, style);
        }

        private static void Change(MetroThemeStyle theme, MetroColorStyle style)
        {
            if (theme == MetroThemeStyle.Default) theme = MetroThemeStyle.Light;
            if (style == MetroColorStyle.Default) style = MetroColorStyle.Blue;
            if (theme == Theme && style == Style) return;

            Theme = theme;
            Style = style;

            var settings = Properties.Settings.Default;
            settings.Theme = theme.ToString();
            settings.ColorStyle = style.ToString();
            settings.Save();

            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>
        /// Applique le thème à un contrôle et à tous ses enfants (récursif).
        /// Les enfants ajoutés ensuite reçoivent automatiquement le thème.
        /// </summary>
        public static void Apply(Control control)
        {
            if (control == null || control.IsDisposed) return;

            applyToControl(control);
            applyToContextMenus(control);

            foreach (Control child in control.Controls)
            {
                Apply(child);
            }

            // Les ajustements spécifiques passent en dernier pour ne pas être écrasés
            if (control is IThemeable themeable)
            {
                themeable.ApplyTheme();
            }

            watch(control);
        }

        /// <summary>
        /// Icône monochrome adaptée au thème : l'originale en clair, recolorée avec la couleur du texte en sombre.
        /// </summary>
        public static Image Icon(Image source)
        {
            if (source == null || !IsDark) return source;

            if (!_tintedIcons.TryGetValue(source, out var tinted))
            {
                tinted = tint(source, ThemePalette.Dark.Text);
                _tintedIcons[source] = tinted;
            }
            return tinted;
        }

        public static Color GetContrastText(Color background)
        {
            // Luminance perçue (ITU-R BT.601)
            var luminance = (0.299 * background.R + 0.587 * background.G + 0.114 * background.B) / 255;
            return luminance > 0.6 ? Color.Black : Color.White;
        }

        private static void applyToControl(Control control)
        {
            var palette = Palette;

            if (control is IMetroForm metroForm)
            {
                metroForm.Theme = Theme;
                metroForm.Style = Style;
                control.BackColor = palette.Surface;
                control.ForeColor = palette.Text;
                control.Invalidate();
                return;
            }

            if (control is IMetroControl metro)
            {
                metro.Theme = Theme;
                metro.Style = Style;
                if (control is MetroTextBox textBox)
                {
                    textBox.CustomButton.Theme = Theme;
                    textBox.CustomButton.Style = Style;
                }
                // Bouton à icône : l'image est dessinée sur BackColor (gris système par défaut)
                if (control is MetroButton && control.BackgroundImage != null)
                {
                    control.BackColor = palette.Surface;
                }
                control.Invalidate();
                return;
            }

            if (control is ToolStrip toolStrip)
            {
                applyToToolStrip(toolStrip);
                return;
            }

            if (control is TrackBar || control is PictureBox)
            {
                if (control.BackColor != Color.Transparent)
                {
                    control.BackColor = palette.Surface;
                }
                return;
            }

            if (control is UpDownBase || control is TextBoxBase || control is ComboBox || control is ListControl)
            {
                control.BackColor = palette.Input;
                control.ForeColor = palette.Text;
                return;
            }

            if (control is ScrollableControl || control is Label)
            {
                if (control.BackColor != Color.Transparent)
                {
                    control.BackColor = palette.Surface;
                }
                control.ForeColor = palette.Text;
            }
        }

        /// <summary>
        /// Les menus contextuels ne sont pas dans l'arbre des contrôles : on les retrouve
        /// dans les champs du Form / UserControl qui les déclare.
        /// </summary>
        private static void applyToContextMenus(Control owner)
        {
            if (!(owner is UserControl) && !(owner is Form)) return;

            var fields = owner.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (var field in fields)
            {
                if (!typeof(ToolStripDropDown).IsAssignableFrom(field.FieldType)) continue;
                if (field.GetValue(owner) is ToolStripDropDown menu)
                {
                    applyToToolStrip(menu);
                }
            }
        }

        private static void applyToToolStrip(ToolStrip toolStrip)
        {
            if (toolStrip is IMetroControl metro)
            {
                // MetroContextMenu gère lui-même son rendu selon le thème
                metro.Theme = Theme;
                metro.Style = Style;
                return;
            }

            var palette = Palette;
            toolStrip.Renderer = new ThemeToolStripRenderer(palette);
            toolStrip.BackColor = palette.Surface;
            toolStrip.ForeColor = palette.Text;
            foreach (ToolStripItem item in toolStrip.Items)
            {
                applyToToolStripItem(item);
            }
        }

        private static void applyToToolStripItem(ToolStripItem item)
        {
            item.ForeColor = Palette.Text;
            if (item is ToolStripDropDownItem dropDownItem && dropDownItem.HasDropDownItems)
            {
                applyToToolStrip(dropDownItem.DropDown);
            }
        }

        private static void watch(Control control)
        {
            if (_watched.TryGetValue(control, out _)) return;
            _watched.Add(control, null);
            control.ControlAdded += (s, e) => Apply(e.Control);
        }

        private static Image tint(Image source, Color color)
        {
            var result = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            // Remplace le RVB par la couleur cible en conservant l'alpha
            var matrix = new ColorMatrix(new[]
            {
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 1, 0 },
                new float[] { color.R / 255f, color.G / 255f, color.B / 255f, 0, 1 },
            });

            using (var graphics = Graphics.FromImage(result))
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(matrix);
                graphics.DrawImage(source,
                    new Rectangle(0, 0, source.Width, source.Height),
                    0, 0, source.Width, source.Height,
                    GraphicsUnit.Pixel, attributes);
            }
            return result;
        }
    }

    /// <summary>Rendu des menus (MenuStrip, sous-menus) aux couleurs du thème.</summary>
    internal sealed class ThemeToolStripRenderer : ToolStripProfessionalRenderer
    {
        private readonly ThemePalette _palette;

        public ThemeToolStripRenderer(ThemePalette palette) : base(new ThemeColorTable(palette))
        {
            _palette = palette;
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _palette.Text : _palette.MutedText;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = _palette.Text;
            base.OnRenderArrow(e);
        }
    }

    internal sealed class ThemeColorTable : ProfessionalColorTable
    {
        private readonly ThemePalette _palette;

        public ThemeColorTable(ThemePalette palette)
        {
            _palette = palette;
            UseSystemColors = false;
        }

        private Color AccentSoft => Color.FromArgb(90, ThemeManager.Accent);

        public override Color MenuStripGradientBegin => _palette.Surface;
        public override Color MenuStripGradientEnd => _palette.Surface;
        public override Color ToolStripDropDownBackground => _palette.Surface;
        public override Color ImageMarginGradientBegin => _palette.Surface;
        public override Color ImageMarginGradientMiddle => _palette.Surface;
        public override Color ImageMarginGradientEnd => _palette.Surface;
        public override Color MenuBorder => _palette.Border;
        public override Color MenuItemBorder => _palette.Border;
        public override Color MenuItemSelected => _palette.Hover;
        public override Color MenuItemSelectedGradientBegin => _palette.Hover;
        public override Color MenuItemSelectedGradientEnd => _palette.Hover;
        public override Color MenuItemPressedGradientBegin => _palette.Hover;
        public override Color MenuItemPressedGradientMiddle => _palette.Hover;
        public override Color MenuItemPressedGradientEnd => _palette.Hover;
        public override Color SeparatorDark => _palette.Border;
        public override Color SeparatorLight => _palette.Surface;
        public override Color CheckBackground => AccentSoft;
        public override Color CheckSelectedBackground => AccentSoft;
        public override Color CheckPressedBackground => AccentSoft;
        public override Color ButtonSelectedBorder => ThemeManager.Accent;
    }
}
