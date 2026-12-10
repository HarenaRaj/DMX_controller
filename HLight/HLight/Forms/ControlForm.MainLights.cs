using HLight.Controls;
using HLight.Repositories;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Lumière principale : LED d'éclairage de base en blanc froid, blanc chaud ou éteint
    /// (touches F2, F3, F4 ; intensité Page ↑ / Page ↓). On en met ou retire avec le clic droit
    /// sur les LED, ou avec les boutons du panneau Master. Annulable (Ctrl+Z).
    /// </summary>
    public partial class ControlForm
    {
        private ToolStripMenuItem _mainLightMenuItem;
        private readonly Dictionary<HLedControl, MainLightMark> _mainLightMarks = new Dictionary<HLedControl, MainLightMark>();

        private void setupMainLights()
        {
            _masterPanel.MainLights.AddSelectionClicked += (s, e) => addSelectionToMainLights();
            _masterPanel.MainLights.RemoveSelectionClicked += (s, e) => removeSelectionFromMainLights();
            _masterPanel.MainLights.SelectMembersClicked += (s, e) => selectMainLightLeds();

            _mainLightMenuItem = new ToolStripMenuItem("Lumière principale")
            {
                CheckOnClick = false
            };
            _mainLightMenuItem.Click += (s, e) => toggleSelectionMainLight();
            LedContextMenu.Items.Insert(0, _mainLightMenuItem);
            LedContextMenu.Items.Insert(1, new ToolStripSeparator());
            // La sélection est mise à jour juste après l'ouverture du menu (clic droit sur une LED)
            LedContextMenu.Opening += (s, e) => BeginInvoke((Action)updateMainLightMenuItem);

            LiveMainLights.MembersChanged += (s, e) => refreshMainLightMarks();
            LiveMainLights.Changed += (s, e) => refreshMainLightMarks();
        }

        /// <summary>F2 froid, F3 chaud, F4 éteint, Page ↑ / ↓ : intensité. Renvoie true si la touche est prise.</summary>
        private bool handleMainLightKey(Keys key)
        {
            switch (key)
            {
                case KeyboardShortcuts.MainLightCool:
                    setMainLightState(MainLightState.Cool);
                    return true;
                case KeyboardShortcuts.MainLightWarm:
                    setMainLightState(MainLightState.Warm);
                    return true;
                case KeyboardShortcuts.MainLightOff:
                    setMainLightState(MainLightState.Off);
                    return true;
                case KeyboardShortcuts.MainLightUp:
                    LiveMainLights.Step(10);
                    StatusNotifier.Show($"Lumière principale : {LiveMainLights.LevelPercent} %");
                    return true;
                case KeyboardShortcuts.MainLightDown:
                    LiveMainLights.Step(-10);
                    StatusNotifier.Show($"Lumière principale : {LiveMainLights.LevelPercent} %");
                    return true;
                default:
                    return false;
            }
        }

        private void setMainLightState(MainLightState state)
        {
            LiveMainLights.State = state;
            if (MainLightRepository.GetInstance().GetLedKeys().Count == 0)
            {
                StatusNotifier.Show("Lumière principale : aucune LED. Clic droit sur des LED → « Lumière principale »", isError: true);
                return;
            }
            StatusNotifier.Show($"Lumière principale : {LiveMainLights.GetName(state).ToLowerInvariant()}");
        }

        private List<HLedControl> selectedLeds()
        {
            return _ledControls.Where(x => x.IsSelected && !x.IsDisposed).ToList();
        }

        private void addSelectionToMainLights()
        {
            var selected = selectedLeds();
            if (selected.Count == 0)
            {
                StatusNotifier.Show("Sélectionnez d'abord les LED à mettre en lumière principale", isError: true);
                return;
            }
            var added = MainLightRepository.GetInstance().Add(selected.Select(x => x.Led.Key));
            StatusNotifier.Show(added == 0
                ? "Ces LED sont déjà en lumière principale"
                : $"{plural(added)} en lumière principale ({LiveMainLights.GetName(LiveMainLights.State).ToLowerInvariant()})");
        }

        private void removeSelectionFromMainLights()
        {
            var selected = selectedLeds();
            if (selected.Count == 0)
            {
                StatusNotifier.Show("Sélectionnez d'abord les LED à retirer de la lumière principale", isError: true);
                return;
            }
            var removed = MainLightRepository.GetInstance().Remove(selected.Select(x => x.Led.Key));
            StatusNotifier.Show(removed == 0
                ? "Aucune de ces LED n'est en lumière principale"
                : $"{plural(removed)} retirée(s) de la lumière principale");
        }

        /// <summary>Menu clic droit : met en lumière principale, ou retire si toutes les LED sélectionnées le sont déjà.</summary>
        private void toggleSelectionMainLight()
        {
            var selected = selectedLeds();
            if (selected.Count == 0) return;
            var repository = MainLightRepository.GetInstance();
            if (selected.All(x => repository.Contains(x.Led.Key)))
            {
                removeSelectionFromMainLights();
            }
            else
            {
                addSelectionToMainLights();
            }
        }

        private void updateMainLightMenuItem()
        {
            if (_mainLightMenuItem == null) return;
            var selected = selectedLeds();
            var repository = MainLightRepository.GetInstance();
            _mainLightMenuItem.Checked = selected.Count > 0 && selected.All(x => repository.Contains(x.Led.Key));
            _mainLightMenuItem.Text = selected.Count > 1
                ? $"Lumière principale ({selected.Count} LED)"
                : "Lumière principale";
        }

        private void selectMainLightLeds()
        {
            var keys = MainLightRepository.GetInstance().GetLedKeys();
            foreach (var ledControl in _ledControls)
            {
                ledControl.SetSelected(keys.Contains(ledControl.Led.Key));
            }
            initChannel();
            if (_selectedLedControls.Count > 0) showChannelControl();
        }

        private static string plural(int count) => count == 1 ? "1 LED" : $"{count} LED";

        /// <summary>Repère « P » en haut à droite des LED principales, de la teinte du blanc en cours.</summary>
        private void refreshMainLightMarks()
        {
            foreach (var entry in _mainLightMarks.Where(x => x.Key.IsDisposed || !x.Key.IsMainLight).ToList())
            {
                entry.Value.Dispose();
                _mainLightMarks.Remove(entry.Key);
            }

            var repository = MainLightRepository.GetInstance();
            var color = LiveMainLights.State == MainLightState.Warm ? LiveMainLights.ToColor(repository.GetWarm())
                : LiveMainLights.State == MainLightState.Cool ? LiveMainLights.ToColor(repository.GetCool())
                : Color.Empty;

            foreach (var ledControl in _ledControls.Where(x => x.IsMainLight && !x.IsDisposed))
            {
                if (!_mainLightMarks.TryGetValue(ledControl, out var mark))
                {
                    mark = new MainLightMark();
                    _mainLightMarks[ledControl] = mark;
                    ledControl.Controls.Add(mark);
                    mark.BringToFront();
                }
                mark.Location = new Point(ledControl.ClientSize.Width - mark.Width - 2, 2);
                mark.LightColor = color;
            }
        }

        /// <summary>
        /// Repère d'une LED principale. Transparent à la souris : clic, glisser et clic droit
        /// arrivent à la LED comme si le repère n'était pas là.
        /// </summary>
        private sealed class MainLightMark : Control
        {
            private const int WM_NCHITTEST = 0x84;
            private const int HTTRANSPARENT = -1;
            private Color _lightColor = Color.Empty;

            public MainLightMark()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                Size = new Size(20, 17);
                Font = new Font("Segoe UI", 8F, FontStyle.Bold);
                Text = "P";
                Anchor = AnchorStyles.Top | AnchorStyles.Right;
            }

            /// <summary>Teinte du blanc en cours ; vide = lumière principale éteinte.</summary>
            public Color LightColor
            {
                get { return _lightColor; }
                set
                {
                    if (_lightColor == value) return;
                    _lightColor = value;
                    Invalidate();
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_NCHITTEST)
                {
                    m.Result = (IntPtr)HTTRANSPARENT;
                    return;
                }
                base.WndProc(ref m);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Parent?.BackColor ?? ThemeManager.Palette.Canvas);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var off = _lightColor.IsEmpty;
                var fill = off ? ThemeManager.Palette.Surface : _lightColor;
                var border = off ? ThemeManager.Palette.MutedText
                    : Color.FromArgb(_lightColor.R * 3 / 4, _lightColor.G * 3 / 4, _lightColor.B * 3 / 4);
                var text = off ? ThemeManager.Palette.MutedText : Color.FromArgb(30, 30, 30);

                var bounds = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
                using (var path = new GraphicsPath())
                {
                    const float d = 8;
                    path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
                    path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
                    path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
                    path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
                    path.CloseFigure();
                    using (var brush = new SolidBrush(fill))
                    using (var pen = new Pen(border, 1.2f))
                    {
                        g.FillPath(brush, path);
                        g.DrawPath(pen, path);
                    }
                }
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
