using HLight.Controls;
using HLight.Enums;
using HLight.Forms;
using HLight.Models;
using HLight.Repositories;
using HLight.Services;
using MetroFramework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace HLight
{
    public partial class ControlForm : MetroFramework.Forms.MetroForm, IThemeable
    {
        private HChannelControl _channelControl;
        // Bande des animations globales (au-dessus des faders)
        private HGlobalAnimationsPanel _globalAnimationsPanel;

        //private List<StoreLed> _storeLeds = new List<StoreLed>()
        //{
        //    new StoreLed() {
        //        Id = 1,
        //        Name = "Par Led LPC007H",
        //        NumberChannel = 7,
        //        Type = LedType.LPC007H,
        //        Channels = new List<StoreLedChannel>()
        //        {
        //            new StoreLedChannel() {Id = 1, ChannelNumber = 1, Type = ChannelType.Dimmer},
        //            new StoreLedChannel() {Id = 2, ChannelNumber = 2, Type = ChannelType.Red},
        //            new StoreLedChannel() {Id = 3, ChannelNumber = 3, Type = ChannelType.Green},
        //            new StoreLedChannel() {Id = 4, ChannelNumber = 4, Type = ChannelType.Blue},
        //            new StoreLedChannel() {Id = 5, ChannelNumber = 5, Type = ChannelType.Strobe},
        //            new StoreLedChannel() {Id = 6, ChannelNumber = 6, Type = ChannelType.SetProgram},
        //            new StoreLedChannel() {Id = 7, ChannelNumber = 7, Type = ChannelType.Speed},
        //        }
        //    },
        //    new StoreLed() {
        //        Id = 2,
        //        Name = "Par Led LPC007",
        //        NumberChannel = 7,
        //        Type = LedType.LPC007,
        //        Channels = new List<StoreLedChannel>()
        //        {
        //            new StoreLedChannel() {Id = 1, ChannelNumber = 1, Type = ChannelType.Dimmer},
        //            new StoreLedChannel() {Id = 2, ChannelNumber = 2, Type = ChannelType.Red},
        //            new StoreLedChannel() {Id = 3, ChannelNumber = 3, Type = ChannelType.Green},
        //            new StoreLedChannel() {Id = 4, ChannelNumber = 4, Type = ChannelType.Blue},
        //            new StoreLedChannel() {Id = 5, ChannelNumber = 5, Type = ChannelType.Strobe},
        //            new StoreLedChannel() {Id = 6, ChannelNumber = 6, Type = ChannelType.SetProgram},
        //            new StoreLedChannel() {Id = 7, ChannelNumber = 7, Type = ChannelType.Speed},
        //        }
        //    }
        //};
        private List<StoreLed> _storeLeds;

        private List<Led> _leds;

        private List<Group> _groups;

        private List<HLedControl> _ledControls = new List<HLedControl>();

        private List<HLedControl> _selectedLedControls = new List<HLedControl>();

        private List<HGroupControl> _groupControls = new List<HGroupControl>();

        private bool _ctrlPressed;

        private StoreLedRepository _storeLedRepository;
        private LedRepository _ledRepository;
        private GroupRepository _groupRepository;
        private Universe _universe;

        // Déplacement à la souris de toutes les LED sélectionnées ensemble
        private HLedControl _dragLeader;
        private Point _dragStartCursor;
        private bool _isDraggingLeds;
        private bool _dragLeaderWasSelected;
        private HLedControl _clickedLed;     // LED cliquée, jusqu'au MouseUp
        private bool _lastDragMoved;          // le dernier glisser a-t-il déplacé les LED
        private Dictionary<HLedControl, Point> _dragOrigins;

        private DmxConnection _dmxConnection;
        private readonly byte[] _dmxUniverse = new byte[DmxSender.UniverseSize];
        // LED du même modèle à la même adresse : mêmes valeurs, une seule sortie
        private readonly LinkedLeds _linkedLeds = new LinkedLeds();
        // Horloge des fondus (crossfade) : TimerSerial fait avancer la sortie de toutes les LED
        private readonly Stopwatch _outputClock = Stopwatch.StartNew();

        // Commandes générales (Grand Master, Vitesse, Fondu, Blackout) et barre de statut
        private HMasterPanel _masterPanel;
        private HStatusBar _statusBar;

        // Raccourcis clavier : touches enfoncées (ignore la répétition automatique)
        // et flashs à relâcher quand la touche est relâchée
        private readonly HashSet<Keys> _keysDown = new HashSet<Keys>();
        private readonly Dictionary<Keys, Action> _keyFlashReleases = new Dictionary<Keys, Action>();

        // Touches définies dans KeyboardShortcuts (affichées aussi sur les boutons et dans l'aide F1)
        private static readonly Keys[] GroupKeys = KeyboardShortcuts.GroupKeys;
        private static readonly Keys[] SceneKeys = KeyboardShortcuts.SceneKeys;
        private static readonly Keys[] AnimationKeys = KeyboardShortcuts.AnimationKeys;
        private const Keys BlackoutKey = KeyboardShortcuts.Blackout;
        private const Keys PanicBlackoutKey = KeyboardShortcuts.PanicBlackout;
        private const Keys GroupFlashKey = KeyboardShortcuts.GroupFlash;
        private const Keys GroupOffKey = KeyboardShortcuts.GroupOff;

        // Sélection rectangulaire (clic maintenu + glisser) dans UniversePanel
        private bool _isRubberBandSelecting = false;
        private bool _rubberBandMoved = false;
        private Point _rubberBandStart;
        private Rectangle _rubberBandRect = Rectangle.Empty;
        private HashSet<HLedControl> _selectionBeforeRubberBand = new HashSet<HLedControl>();

        // Menu Thème
        private readonly Dictionary<MetroThemeStyle, ToolStripMenuItem> _themeMenuItems = new Dictionary<MetroThemeStyle, ToolStripMenuItem>();
        private readonly Dictionary<MetroColorStyle, ToolStripMenuItem> _styleMenuItems = new Dictionary<MetroColorStyle, ToolStripMenuItem>();

        public ControlForm() : this(null)
        {
        }

        /// <param name="startupFile">Show à ouvrir (double-clic sur un fichier .hlight), ou null.</param>
        public ControlForm(string startupFile)
        {
            InitializeComponent();

            buildFileMenu();
            buildEditMenu();
            buildHelpMenu();
            buildToolsMenu();
            buildThemeMenu();
            // Appliqué avant de créer les contrôles dynamiques : ceux ajoutés ensuite prennent le thème automatiquement
            ThemeManager.Apply(this);
            ThemeManager.ThemeChanged += ThemeManager_ThemeChanged;
            // Le focus ne reste que dans un champ de saisie cliqué (sinon il bloque les raccourcis)
            FocusManager.ReleaseFocusOnClick(this);
            // Au démarrage, aucun champ (ex. nom du 1er groupe) ne doit avoir le focus
            this.Shown += (s, e) => FocusManager.ClearFocus(this);
            this.FormClosed += (s, e) => ThemeManager.ThemeChanged -= ThemeManager_ThemeChanged;

            buildMasterAndStatusBar();
            setupEffects();
            setupMainLights();
            setupGroupMenu();
            setupTempo();
            setupShowLock();
            applyMainHints();

            _dmxConnection = new DmxConnection(this, DmxConnection.SavedBaudRate);
            _dmxConnection.StateChanged += DmxConnection_StateChanged;
            _dmxConnection.PortsChanged += (s, e) => refreshPortList();
            refreshPortList();

            this.KeyPreview = true;
            // Fermeture : on coupe la liaison sans oublier la reconnexion automatique au prochain démarrage
            this.FormClosed += (s, e) => _dmxConnection.Dispose();
            // Fenêtre quittée pendant un flash : la touche relâchée ailleurs ne serait jamais vue
            this.Deactivate += (s, e) => releaseAllFlashes();

            _ledRepository = LedRepository.GetInstance();
            _storeLedRepository = StoreLedRepository.GetInstance();
            _groupRepository = GroupRepository.GetInstance();

            _channelControl = new HChannelControl(_ledControls, _selectedLedControls, _groupControls);
            _channelControl.ModeChangeRequested += ChannelControl_ModeChangeRequested;
            // Toujours affiché (message tant qu'aucune LED n'est sélectionnée)
            _channelControl.Visible = true;
            _channelControl.Dock = DockStyle.Bottom;
            UniversePanel.Controls.Add(_channelControl);

            _globalAnimationsPanel = new HGlobalAnimationsPanel(() => _groupControls) { Dock = DockStyle.Bottom };
            UniversePanel.Controls.Add(_globalAnimationsPanel);

            // Double buffering pour éviter le scintillement du rectangle de sélection
            typeof(Panel).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(UniversePanel, true, null);
            UniversePanel.MouseDown += UniversePanel_MouseDown;
            UniversePanel.MouseMove += UniversePanel_MouseMove;
            UniversePanel.MouseUp += UniversePanel_MouseUp;
            UniversePanel.Paint += UniversePanel_Paint;

            // Panneaux redimensionnables et détachables (groupes, faders et couleur)
            setupPanelLayout();

            // Show : dernier fichier ouvert (ou celui passé en argument), sinon show neuf
            openStartupShow(startupFile);
            loadShowUi();
            startUndoHistory();
            ShowStore.Current.DocumentReplaced += ShowStore_DocumentReplaced;
            ShowStore.Current.StateChanged += ShowStore_StateChanged;
            this.FormClosed += (s, e) =>
            {
                ShowStore.Current.DocumentReplaced -= ShowStore_DocumentReplaced;
                ShowStore.Current.StateChanged -= ShowStore_StateChanged;
            };
            this.FormClosing += ControlForm_FormClosing;
            updateTitle();
            startAutosave();

            // Sortie (fondus + envoi DMX) calculée en continu, connectée ou non : l'aperçu reste juste
            TimerSerial.Start();

            // Dernier port utilisé : connexion dès qu'il est disponible
            var rememberedPort = DmxConnection.RememberedPort;
            if (rememberedPort != null)
            {
                selectPort(rememberedPort);
                _dmxConnection.ConnectWhenAvailable(rememberedPort);
            }
        }

        private void buildMasterAndStatusBar()
        {
            _masterPanel = new HMasterPanel { Dock = DockStyle.Right };
            _masterPanel.SpeedBar.ChannelTrackBar.ValueChanged += (s, e) =>
            {
                foreach (var groupControl in _groupControls.SelectMany(x => x.Parts))
                {
                    groupControl.TimerSpeed.Interval = autoSceneInterval(groupControl.Tempo);
                }
            };
            _masterPanel.FadeBar.ChannelTrackBar.ValueChanged += (s, e) =>
            {
                LiveOutput.FadeTimeMs = _masterPanel.FadeTimeMs;
                foreach (var ledControl in _ledControls)
                {
                    ledControl.FadeTimeMs = LiveOutput.FadeTimeMs;
                    ledControl.MoveFadeTimeMs = LiveOutput.FadeTimeMs;
                }
            };
            LiveOutput.FadeTimeMs = _masterPanel.FadeTimeMs;

            _statusBar = new HStatusBar { Dock = DockStyle.Bottom };

            // Ordre d'ancrage (du dernier au premier de la collection) : menu en haut, statut en bas
            // sur toute la largeur, puis palette de LED à gauche, Master à droite, univers au centre
            Controls.Add(_masterPanel);
            Controls.Add(_statusBar);
            Controls.SetChildIndex(_statusBar, Controls.GetChildIndex(MenuStrip));
            Controls.SetChildIndex(_masterPanel, Controls.GetChildIndex(LedPanel));
        }

        /// <summary>Intervalle des scènes auto selon le fader Vitesse (vers le haut = plus rapide).</summary>
        /// <param name="clock">Horloge de la partie (Couleurs par défaut)</param>
        private int autoSceneInterval(TempoClock clock = null)
        {
            // Synchro tempo : un pas = la division choisie du temps (ControlForm.Tempo.cs)
            clock = clock ?? LiveTempo.Colors;
            if (clock.IsDriving) return clock.StepMs;
            var trackBar = _masterPanel.SpeedBar.ChannelTrackBar;
            return Math.Abs(trackBar.Value - trackBar.Maximum - trackBar.Minimum);
        }

        private void buildThemeMenu()
        {
            var themeMenu = new ToolStripMenuItem("Thème");

            foreach (var theme in new[] { MetroThemeStyle.Light, MetroThemeStyle.Dark })
            {
                var item = new ToolStripMenuItem(ThemeManager.GetThemeName(theme));
                item.Click += (s, e) => ThemeManager.SetTheme(theme);
                _themeMenuItems[theme] = item;
                themeMenu.DropDownItems.Add(item);
            }

            themeMenu.DropDownItems.Add(new ToolStripSeparator());

            var colorMenu = new ToolStripMenuItem("Couleur d'accent");
            foreach (var style in ThemeManager.AccentStyles)
            {
                var item = new ToolStripMenuItem(ThemeManager.GetStyleName(style), createColorSwatch(style));
                item.Click += (s, e) => ThemeManager.SetStyle(style);
                _styleMenuItems[style] = item;
                colorMenu.DropDownItems.Add(item);
            }
            themeMenu.DropDownItems.Add(colorMenu);

            MenuStrip.Items.Insert(MenuStrip.Items.IndexOf(aProposToolStripMenuItem), themeMenu);
        }

        private static Image createColorSwatch(MetroColorStyle style)
        {
            var swatch = new Bitmap(16, 16);
            using (var graphics = Graphics.FromImage(swatch))
            using (var brush = new SolidBrush(MetroFramework.Drawing.MetroPaint.GetStyleColor(style)))
            using (var pen = new Pen(Color.Gray))
            {
                graphics.FillRectangle(brush, 0, 0, 15, 15);
                graphics.DrawRectangle(pen, 0, 0, 15, 15);
            }
            return swatch;
        }

        private void ThemeManager_ThemeChanged(object sender, EventArgs e)
        {
            SuspendLayout();
            ThemeManager.Apply(this);
            ResumeLayout();
            Refresh();
        }

        public void ApplyTheme()
        {
            UniversePanel.BackColor = ThemeManager.Palette.Canvas;
            PausePicture.Image = ThemeManager.Icon(AppImages.Pause);

            foreach (var entry in _themeMenuItems)
            {
                entry.Value.Checked = entry.Key == ThemeManager.Theme;
            }
            foreach (var entry in _styleMenuItems)
            {
                entry.Value.Checked = entry.Key == ThemeManager.Style;
            }
        }

        private void ledBox_Click(object sender, MouseEventArgs e)
        {
            if (ShowLock.Refuse("ajouter un projecteur")) return;
            var ledControl = (HStoreLedControl) sender;
            var existLedControls = this.UniversePanel.Controls.OfType<HLedControl>().Where(x => x.Led.StoreLed.Type == ledControl.Led.Type);
            var newLed = new Led()
            {
                Key = Guid.NewGuid(),
                ChannelBegin = 1,
                Name = $"{ledControl.Led.Name} {existLedControls.Count() + 1}",
                StoreLed = ledControl.Led,
                StoreLedId = ledControl.Led.Id,
                UniverseId = _universe.Id,
                Channels = new List<LedChannel>()
            };

            foreach (var channel in ledControl.Led.Channels)
            {
                var newChannel = new LedChannel()
                {
                    ChannelNumber = channel.ChannelNumber,
                    Value = defaultValue(channel.Type),
                    Type = channel.Type
                };
                newLed.Channels.Add(newChannel);
            }

            _ledRepository.InsertLed(newLed);

            insertLedInUniverseControl(newLed);
        }

        /// <summary>Valeur d'un canal d'une LED qu'on vient d'ajouter : allumée, lyre au centre.</summary>
        private static int defaultValue(ChannelType type)
        {
            switch (type)
            {
                case ChannelType.Dimmer: return 255;
                case ChannelType.Pan:
                case ChannelType.Tilt: return 128;
                default: return 0;
            }
        }

        private void insertLedInUniverseControl(Led led)
        {
            var controlCount = this.UniversePanel.Controls.Count;

            var newLedControl = new HLedControl(led);
            newLedControl.Size = new Size(80, 120);
            newLedControl.Cursor = Cursors.Hand;
            newLedControl.Location = new Point(led.PositionX, led.PositionY);
            // La LED et ses enfants (labels, image) : cliquer n'importe où dessus permet de la prendre
            hookLedMouse(newLedControl);
            setLedHint(newLedControl);

            _ledControls.Add(newLedControl);
            this.UniversePanel.Controls.Add(newLedControl);
        }

        private void hookLedMouse(Control control)
        {
            control.MouseDown += NewLedControl_MouseDown;
            control.MouseMove += NewLedControl_MouseMove;
            control.MouseUp += NewLedControl_MouseUp;
            // Capture perdue (Alt+Tab pendant le glisser...) : on termine proprement
            control.MouseCaptureChanged += (s, e) => endLedDrag();
            foreach (Control child in control.Controls)
            {
                hookLedMouse(child);
            }
        }

        private static HLedControl findLedControl(object sender)
        {
            for (var control = sender as Control; control != null; control = control.Parent)
            {
                if (control is HLedControl ledControl) return ledControl;
            }
            return null;
        }

        private bool isCtrlDown()
        {
            return _ctrlPressed || (Control.ModifierKeys & Keys.Control) == Keys.Control;
        }

        private void NewLedControl_MouseDown(object sender, MouseEventArgs e)
        {
            var currentLed = findLedControl(sender);
            if (currentLed == null) return;
            var ctrl = isCtrlDown();

            if (e.Button == MouseButtons.Right)
            {
                if (ctrl && currentLed.IsSelected)
                {
                    currentLed.SetSelected(false);
                }
                else
                {
                    currentLed.SetSelected(true);
                }
                // Verrouillé : le menu (groupes, lumière principale, supprimer) ne sert qu'à modifier le show
                if (!ShowLock.Refuse("modifier les LED")) LedContextMenu.Show((Control)sender, e.X, e.Y);
                if (_selectedLedControls.Count < 2)
                {
                    this.unselectOtherLeds(currentLed);
                }
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            _dragLeaderWasSelected = currentLed.IsSelected;
            _clickedLed = currentLed;
            _lastDragMoved = false;
            if (ctrl)
            {
                // Ctrl + clic : ajoute / retire la LED de la sélection
                currentLed.SetSelected(!currentLed.IsSelected);
            }
            else if (!currentLed.IsSelected)
            {
                currentLed.SetSelected(true);
                this.unselectOtherLeds(currentLed);
            }
            // LED déjà sélectionnée sans Ctrl : on garde toute la sélection pour pouvoir la déplacer.
            // Si on relâche sans avoir bougé, seule cette LED reste sélectionnée (NewLedControl_MouseUp).

            initChannel();
            showChannelControl();

            if (currentLed.IsSelected)
            {
                beginLedDrag(currentLed);
            }
        }

        private void beginLedDrag(HLedControl leader)
        {
            _dragLeader = leader;
            _dragStartCursor = Cursor.Position;
            _isDraggingLeds = false;
            _dragOrigins = _ledControls.Where(x => x.IsSelected).ToDictionary(x => x, x => x.Location);
        }

        private void NewLedControl_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragLeader == null || (Control.MouseButtons & MouseButtons.Left) == 0) return;

            var dx = Cursor.Position.X - _dragStartCursor.X;
            var dy = Cursor.Position.Y - _dragStartCursor.Y;

            // Petit seuil : un simple clic ne déplace pas les LED
            if (!_isDraggingLeds)
            {
                if (Math.Abs(dx) < SystemInformation.DragSize.Width
                    && Math.Abs(dy) < SystemInformation.DragSize.Height) return;
                if (ShowLock.Refuse("déplacer les LED"))
                {
                    _dragLeader = null;
                    _dragOrigins = null;
                    return;
                }
                _isDraggingLeds = true;
            }

            // Le lot reste entier dans la zone de l'univers (même écart entre les LED)
            dx = clampDragOffset(dx, _dragOrigins.Values.Min(p => p.X),
                _dragOrigins.Max(x => x.Value.X + x.Key.Width), UniversePanel.ClientSize.Width);
            dy = clampDragOffset(dy, _dragOrigins.Values.Min(p => p.Y),
                _dragOrigins.Max(x => x.Value.Y + x.Key.Height), UniversePanel.ClientSize.Height);

            UniversePanel.SuspendLayout();
            foreach (var origin in _dragOrigins)
            {
                origin.Key.Location = new Point(origin.Value.X + dx, origin.Value.Y + dy);
            }
            UniversePanel.ResumeLayout(false);
            UniversePanel.Update();
        }

        private static int clampDragOffset(int offset, int minStart, int maxEnd, int limit)
        {
            var low = -minStart;
            var high = limit - maxEnd;
            // LED déjà hors zone (fenêtre réduite) : on ne bloque que le bord gauche / haut
            if (high < low) high = Math.Max(low, offset);
            return Math.Min(Math.Max(offset, low), high);
        }

        private void NewLedControl_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _clickedLed == null) return;

            var leader = _clickedLed;
            _clickedLed = null;
            endLedDrag();
            // La fin du glisser a pu déjà avoir lieu (perte de capture avant le MouseUp)
            var moved = _lastDragMoved;

            // Clic simple sur une LED d'une sélection multiple : elle seule reste sélectionnée
            if (!moved && _dragLeaderWasSelected && !isCtrlDown() && _ledControls.Count(x => x.IsSelected) > 1)
            {
                this.unselectOtherLeds(leader);
                initChannel();
                showChannelControl();
            }
        }

        /// <summary>Fin du glisser : enregistre la position des LED déplacées.</summary>
        private void endLedDrag()
        {
            if (_dragLeader == null) return;
            var moved = _isDraggingLeds;
            var origins = _dragOrigins;
            _dragLeader = null;
            _dragOrigins = null;
            _isDraggingLeds = false;
            _lastDragMoved = moved;

            if (!moved || origins == null) return;
            // Toutes les LED déplacées ensemble = une seule étape d'annulation
            var description = origins.Count > 1 ? $"Déplacer {origins.Count} LED" : null;
            using (ShowStore.Current.BeginChange(description))
            {
                foreach (var origin in origins)
                {
                    var ledControl = origin.Key;
                    if (ledControl.IsDisposed || ledControl.Location == origin.Value) continue;
                    _ledRepository.UpdatePosition(ledControl.Led.Key, ledControl.Location.X, ledControl.Location.Y);
                }
            }
        }

        private void showChannelControl()
        {
            _channelControl.LedInfoPanel.Visible = _selectedLedControls.Count == 1;
            _channelControl.Visible = true;
            GroupParentPanel.Show();
        }

        private void initChannel()
        {
            _selectedLedControls = _ledControls.Where(x => x.IsSelected).ToList();
            this.setSelectedGroups(_selectedLedControls);
            if (_channelControl == null || _channelControl.IsDisposed)
            {
                _channelControl = new HChannelControl(_ledControls, _selectedLedControls, _groupControls);
                _channelControl.ModeChangeRequested += ChannelControl_ModeChangeRequested;
            }
            else
            {
                _channelControl.Init(_ledControls, _selectedLedControls, _groupControls);
            }
        }

        private void unselectOtherLeds(HLedControl currentLed)
        {
            foreach (var ledControl in _ledControls)
            {
                if (ledControl.Led.Key != currentLed.Led.Key)
                {
                    ledControl.SetSelected(false);
                }
            }
        }

        private void selectAllLeds()
        {
            foreach (var ledControl in _ledControls)
            {
                ledControl.SetSelected(true);
            }
            _selectedLedControls = _ledControls;
            initChannel();
        }

        private void AddGroupButton_Click(object sender, EventArgs e)
        {
            if (ShowLock.Refuse("ajouter un groupe")) return;
            var group = new Group()
            {
                Key = Guid.NewGuid(),
                Name = "Groupe " + (this._groupControls.Count + 1)
            };

            // Groupe et LED sélectionnées enregistrés ensemble (une étape d'Annuler) ; avant, les LED
            // n'étaient qu'affichées dans le groupe et disparaissaient au rechargement du show
            HGroupControl newGroupControl;
            using (ShowStore.Current.BeginChange($"Ajouter le groupe « {group.Name} »"))
            {
                group.Id = this._groupRepository.InsertGroup(group);
                insertGroupInGroupPanel(new List<HLedControl>(), group);
                newGroupControl = _groupControls.Last();
                newGroupControl.AddLeds(_selectedLedControls);
            }
            // Le nouveau groupe devient le groupe actif
            newGroupControl.SelectGroup(true);
            GroupPanel.ScrollControlIntoView(newGroupControl);
        }

        private void insertGroupInGroupPanel(List<HLedControl> ledControls, Group group)
        {
            var groupPanel = new HGroupControl(group,
                ledControls,
                this._groupControls,
                _masterPanel.SpeedBar,
                _masterPanel.FadeBar);
            groupPanel.TimerSpeed.Interval = autoSceneInterval();
            groupPanel.GroupCommandPanel = this.GroupCommandPanel;
            groupPanel.NameGroupText.Text = group.Name;
            groupPanel.Group = group;
            this._groupControls.Add(groupPanel);
            this.GroupPanel.Controls.Add(groupPanel);
            refreshGroupShortcuts();
        }

        private void setSelectedGroups(List<HLedControl> selectedLeds)
        {
            foreach (var groupControl in _groupControls.SelectMany(x => x.Parts))
            {
                groupControl.SelectedLedControls = selectedLeds;
            }
        }

        /// <summary>
        /// Autre mode DMX pour la LED (lyre standard ↔ HSI) : le show convertit ses valeurs et ses scènes,
        /// son contrôle est recréé avec les nouveaux canaux (même place, même sélection).
        /// </summary>
        private void ChannelControl_ModeChangeRequested(HLedControl ledControl, LedType mode)
        {
            if (ShowLock.Refuse("changer le mode DMX")) return;
            var fixture = ShowStore.Current.Document.Fixtures.FirstOrDefault(x => x.Type == mode.ToString());
            if (fixture == null || ledControl.IsDisposed) return;

            // LED liées (même modèle, même adresse) : mêmes canaux, donc forcément le même mode.
            // Sinon elles écriraient deux mises en page différentes sur les mêmes canaux.
            var linked = _ledControls.Where(x => x == ledControl
                || (x.Led.StoreLed?.Id == ledControl.Led.StoreLed?.Id && x.Led.ChannelBegin == ledControl.Led.ChannelBegin)).ToList();
            var description = linked.Count > 1
                ? $"Mode {LedModes.Name(mode)} pour {linked.Count} LED à l'adresse {ledControl.Led.ChannelBegin}"
                : $"Mode {LedModes.Name(mode)} pour « {ledControl.Led.Name} »";
            var changed = false;
            using (ShowStore.Current.BeginChange(description))
            {
                foreach (var target in linked)
                {
                    changed |= _ledRepository.ChangeFixture(target.Led.Key, fixture.Id, description);
                }
            }
            if (!changed) return;

            using (new DrawingFreeze(UniversePanel))
            {
                var replaced = refreshLedControls(_ledRepository.GetLedsByUniverseId(_universe.Id));
                removeDeletedLedsFromGroups(replaced);
                initChannel();
            }
            StatusNotifier.Show(linked.Count > 1
                ? $"{linked.Count} LED de l'adresse {ledControl.Led.ChannelBegin} en mode {LedModes.Name(mode)}"
                : $"« {ledControl.Led.Name} » en mode {LedModes.Name(mode)}");
        }

        private void DeleteLedMenuItem_Click(object sender, EventArgs e)
        {
            if (ShowLock.Refuse("supprimer des LED")) return;
            _selectedLedControls = _ledControls.Where(x => x.IsSelected).ToList();
            if (_selectedLedControls.Count == 0) return;

            var question = _selectedLedControls.Count == 1
                ? $"Supprimer la LED « {_selectedLedControls[0].Led.Name} » ?\nElle sera aussi retirée de ses groupes et de ses scènes."
                : $"Supprimer les {_selectedLedControls.Count} LED sélectionnées ?\nElles seront aussi retirées de leurs groupes et de leurs scènes.";
            if (!UserPrompts.ConfirmDelete(this, question)) return;

            var deleted = _selectedLedControls.ToList();
            var description = deleted.Count > 1 ? $"Supprimer {deleted.Count} LED" : null;
            using (new DrawingFreeze(UniversePanel))
            {
                using (ShowStore.Current.BeginChange(description))
                {
                    foreach (var ledControl in deleted)
                    {
                        UniversePanel.Controls.Remove(ledControl);
                        _ledControls.Remove(ledControl); // sinon la LED supprimée continue d'être envoyée en DMX
                        _ledRepository.DeleteLed(ledControl.Led.Key);
                    }
                }
                removeDeletedLedsFromGroups(deleted);
                foreach (var ledControl in deleted)
                {
                    ledControl.Dispose();
                }

                // Le panneau des canaux montrait les LED supprimées
                initChannel();
                if (_selectedLedControls.Count == 0) _channelControl.LedInfoPanel.Visible = false;
            }
        }

        private void UniversePanel_Click(object sender, EventArgs e)
        {
            // Le Click est aussi déclenché à la fin d'un glisser : ne pas effacer la sélection rectangulaire
            if (_rubberBandMoved) return;

            foreach (var ledControl in _ledControls)
            {
                ledControl.SetSelected(false);
            }
            // Panneau des faders : plus de LED pilotée
            initChannel();
            _channelControl.LedInfoPanel.Visible = false;
        }

        private void UniversePanel_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            _isRubberBandSelecting = true;
            _rubberBandMoved = false;
            _rubberBandStart = e.Location;
            _rubberBandRect = Rectangle.Empty;

            // Avec Ctrl : on ajoute à la sélection existante
            var addToSelection = (Control.ModifierKeys & Keys.Control) == Keys.Control;
            _selectionBeforeRubberBand = addToSelection
                ? new HashSet<HLedControl>(_ledControls.Where(x => x.IsSelected))
                : new HashSet<HLedControl>();
        }

        private void UniversePanel_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isRubberBandSelecting) return;

            var newRect = new Rectangle(
                Math.Min(_rubberBandStart.X, e.X),
                Math.Min(_rubberBandStart.Y, e.Y),
                Math.Abs(e.X - _rubberBandStart.X),
                Math.Abs(e.Y - _rubberBandStart.Y));

            // Petit seuil pour ne pas confondre un simple clic avec un glisser
            if (!_rubberBandMoved
                && newRect.Width < SystemInformation.DragSize.Width
                && newRect.Height < SystemInformation.DragSize.Height)
            {
                return;
            }
            _rubberBandMoved = true;

            var invalidRect = Rectangle.Union(_rubberBandRect, newRect);
            invalidRect.Inflate(2, 2);
            _rubberBandRect = newRect;
            UniversePanel.Invalidate(invalidRect);

            foreach (var ledControl in UniversePanel.Controls.OfType<HLedControl>())
            {
                var selected = _selectionBeforeRubberBand.Contains(ledControl)
                    || ledControl.Bounds.IntersectsWith(_rubberBandRect);
                if (ledControl.IsSelected != selected)
                {
                    ledControl.SetSelected(selected);
                }
            }
        }

        private void UniversePanel_MouseUp(object sender, MouseEventArgs e)
        {
            if (!_isRubberBandSelecting) return;
            _isRubberBandSelecting = false;

            if (!_rubberBandMoved) return;

            var invalidRect = _rubberBandRect;
            invalidRect.Inflate(2, 2);
            _rubberBandRect = Rectangle.Empty;
            UniversePanel.Invalidate(invalidRect);

            initChannel();
            if (_selectedLedControls.Count > 0)
            {
                showChannelControl();
            }
        }

        private void UniversePanel_Paint(object sender, PaintEventArgs e)
        {
            if (!_isRubberBandSelecting || !_rubberBandMoved || _rubberBandRect.IsEmpty) return;

            var accent = ThemeManager.Accent;
            using (var brush = new SolidBrush(Color.FromArgb(50, accent)))
            using (var pen = new Pen(accent) { DashStyle = DashStyle.Dash })
            {
                e.Graphics.FillRectangle(brush, _rubberBandRect);
                e.Graphics.DrawRectangle(pen, _rubberBandRect);
            }
        }

        private void PauseAllButton_Click(object sender, EventArgs e)
        {
            GroupCommandPanel.Visible = false;
            foreach (var groupControl in _groupControls.SelectMany(x => x.Parts).ToList())
            {
                groupControl.StopAnimation();
                groupControl.PauseAutoScene();
            }
        }

        private void ControlForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control)
            {
                _ctrlPressed = true;
                // Ctrl+1 … Ctrl+0 : animations globales
                var globalIndex = Array.IndexOf(KeyboardShortcuts.GlobalAnimationKeys, e.KeyCode);
                if (globalIndex >= 0 && !e.Alt && !isEditingText() && _keysDown.Add(e.KeyCode))
                {
                    // Ctrl+Maj+chiffre : sans fondu
                    if (!_globalAnimationsPanel.Recall(globalIndex, instant: e.Shift))
                    {
                        StatusNotifier.Show($"Pas d'animation globale n° {globalIndex + 1}");
                    }
                    e.Handled = true;
                }
                return;
            }

            // Saisie en cours (nom de groupe, de LED, adresse...) : les lettres ne sont pas des raccourcis
            if (isEditingText()) return;

            // Touche maintenue : Windows répète KeyDown, on ne réagit qu'au premier appui
            if (!_keysDown.Add(e.KeyCode)) return;

            if (e.KeyCode == BlackoutKey)
            {
                LiveOutput.Blackout = !LiveOutput.Blackout;
                e.Handled = true;
                return;
            }
            if (e.KeyCode == KeyboardShortcuts.Rest)
            {
                LiveOutput.Rest = !LiveOutput.Rest;
                e.Handled = true;
                return;
            }
            if (e.KeyCode == PanicBlackoutKey)
            {
                LiveOutput.Blackout = true;
                e.Handled = true;
                return;
            }
            // Conducteur : Fin = GO (Maj : sans fondu), Début = ligne précédente
            if (e.KeyCode == KeyboardShortcuts.CueGo)
            {
                CueList.Go(instant: e.Shift);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == KeyboardShortcuts.CueBack)
            {
                CueList.Back(instant: e.Shift);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == KeyboardShortcuts.PauseAll)
            {
                PauseAllButton_Click(sender, e);
            }
            if (e.KeyCode == KeyboardShortcuts.SelectAllLeds)
            {
                selectAllLeds();
            }
            // Enregistrement d'une animation : Entrée valide, Retour arrière retire le dernier pas
            var capturingGroup = _groupControls.SelectMany(x => x.Parts).FirstOrDefault(x => x.IsCapturingAnimation);
            if (capturingGroup != null && e.KeyCode == Keys.Enter && !e.Shift)
            {
                capturingGroup.ValidateAnimationCapture();
                e.Handled = true;
                return;
            }
            if (capturingGroup != null && e.KeyCode == Keys.Back)
            {
                capturingGroup.RemoveLastCaptureStep();
                e.Handled = true;
                return;
            }
            // Entrée : tap tempo, Maj+Entrée : synchro
            if (handleTempoKey(e))
            {
                e.Handled = true;
                return;
            }
            // F2 à F4, Page ↑ / ↓ : lumière principale
            if (handleMainLightKey(e.KeyCode))
            {
                e.Handled = true;
                return;
            }
            // F5 à F8 : effets, F9 : arrêter les effets
            if (handleEffectKey(e.KeyCode))
            {
                e.Handled = true;
                return;
            }
            if (_groupControls.Count == 0) return;

            // Suppr : scènes et animations sélectionnées (Ctrl + clic), confirmées partie par partie
            if (e.KeyCode == KeyboardShortcuts.DeleteMarked)
            {
                if (_groupControls.SelectMany(x => x.Parts).Any(x => x.HasMarks) && ShowLock.Refuse("supprimer des scènes ou des animations"))
                {
                    e.Handled = true;
                    return;
                }
                foreach (var markedPart in _groupControls.SelectMany(x => x.Parts).Where(x => x.HasMarks).ToList())
                {
                    markedPart.DeleteMarked();
                }
                e.Handled = true;
                return;
            }

            var groupIndex = Array.IndexOf(GroupKeys, e.KeyCode);
            if (groupIndex >= 0 && groupIndex < _groupControls.Count)
            {
                _groupControls[groupIndex].SelectGroup(true);
                // Le groupe choisi au clavier peut être hors de la zone visible
                GroupPanel.ScrollControlIntoView(_groupControls[groupIndex]);
            }

            // Maj + C : éteindre tous les groupes
            if (e.KeyCode == GroupOffKey && e.Shift)
            {
                turnOffAllGroups();
                return;
            }

            var currentSelectedGroup = _groupControls.FirstOrDefault(x => x.IsSelected);
            if (currentSelectedGroup == null)
            {
                if (e.KeyCode == GroupOffKey || e.KeyCode == GroupFlashKey)
                {
                    StatusNotifier.Show($"Sélectionnez d'abord un groupe (touches {KeyboardShortcuts.KeyName(GroupKeys[0])} à {KeyboardShortcuts.KeyName(GroupKeys[GroupKeys.Length - 1])}) · Maj+{KeyboardShortcuts.KeyName(GroupOffKey)} : éteindre tous les groupes", isError: true);
                }
                return;
            }

            if (e.KeyCode == GroupFlashKey)
            {
                currentSelectedGroup.BeginGroupFlash();
                _keyFlashReleases[e.KeyCode] = currentSelectedGroup.EndGroupFlash;
                return;
            }
            if (e.KeyCode == GroupOffKey)
            {
                currentSelectedGroup.TurnOff();
                StatusNotifier.Show($"Groupe « {currentSelectedGroup.Group.Name} » éteint");
                return;
            }

            // Groupe avec lyres : A…P pour les Couleurs, Q…M pour les Lyres, scènes ou animations
            // selon l'onglet affiché (scènes pendant l'enregistrement d'une animation)
            if (currentSelectedGroup.HasLyreKeys)
            {
                var colorIndex = Array.IndexOf(KeyboardShortcuts.ColorKeys, e.KeyCode);
                var lyreIndex = Array.IndexOf(KeyboardShortcuts.LyreKeys, e.KeyCode);
                if (colorIndex < 0 && lyreIndex < 0) return;
                var keyPart = colorIndex >= 0 ? currentSelectedGroup : currentSelectedGroup.LyrePart;
                var keyIndex = colorIndex >= 0 ? colorIndex : lyreIndex;
                currentSelectedGroup.ActivatePart(keyPart);
                if (currentSelectedGroup.ShowsAnimationTab && !keyPart.IsCapturingAnimation)
                {
                    if (keyIndex < keyPart.Animations.Count) keyPart.LaunchAnimation(keyPart.Animations[keyIndex]);
                }
                else
                {
                    triggerSceneKey(keyPart, keyIndex, e);
                }
                return;
            }

            var part = currentSelectedGroup;
            var sceneIndex = Array.IndexOf(SceneKeys, e.KeyCode);
            if (sceneIndex >= 0)
            {
                triggerSceneKey(part, sceneIndex, e);
                return;
            }

            var animationIndex = Array.IndexOf(AnimationKeys, e.KeyCode);
            if (animationIndex >= 0 && animationIndex < part.Animations.Count)
            {
                // Toujours depuis le pas 1, avec la vitesse et le fondu par défaut
                part.LaunchAnimation(part.Animations[animationIndex]);
            }
        }

        /// <summary>Scène n° <paramref name="sceneIndex"/> de la page affichée ; Maj : flash.</summary>
        private void triggerSceneKey(HGroupControl part, int sceneIndex, KeyEventArgs e)
        {
            var selectedTabName = part.SceneTabControl.SelectedTab.Name;
            var scenePage = part.Group.ScenePages.FirstOrDefault(x => x.Name == selectedTabName);
            if (scenePage != null && sceneIndex < scenePage.Scenes.Count)
            {
                var scene = scenePage.Scenes[sceneIndex];
                if (e.Shift)
                {
                    // Maj + touche de scène : flash tant que la touche est maintenue
                    part.BeginSceneFlash(scene);
                    _keyFlashReleases[e.KeyCode] = () => part.EndSceneFlash(scene);
                }
                else
                {
                    // Ajoutée aussi à l'animation si un enregistrement est en cours
                    part.TriggerScene(scene);
                }
            }
        }

        private void ControlForm_KeyUp(object sender, KeyEventArgs e)
        {
            _keysDown.Remove(e.KeyCode);

            if (_keyFlashReleases.TryGetValue(e.KeyCode, out var release))
            {
                _keyFlashReleases.Remove(e.KeyCode);
                release();
            }

            if (_ctrlPressed)
            {
                _ctrlPressed = false;
            }
        }

        private void releaseAllFlashes()
        {
            _keyFlashReleases.Clear();
            _keysDown.Clear();
            foreach (var groupControl in _groupControls.SelectMany(x => x.Parts).ToList())
            {
                groupControl.EndAllFlashes();
            }
            foreach (var ledControl in _ledControls)
            {
                ledControl.EndAllFlashes();
            }
        }

        private bool isEditingText()
        {
            // Fenêtre principale ou panneau détaché (ControlForm.Layout.cs)
            var focused = focusedControlAnywhere();
            return focused is TextBoxBase || focused is UpDownBase;
        }

        private static Control findFocusedControl(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child.Focused) return child;
                if (child.ContainsFocus) return findFocusedControl(child) ?? child;
            }
            return null;
        }

        private void ComButton_Click(object sender, EventArgs e)
        {
            if (_dmxConnection.State != DmxConnectionState.Disconnected)
            {
                // Connecté, ou en attente de reconnexion (bouton « Annuler »)
                _dmxConnection.Disconnect();
                return;
            }

            if (ComComboBox.SelectedItem == null)
            {
                StatusNotifier.Show("Aucun port COM disponible : branchez l'interface DMX (Arduino)", isError: true);
                return;
            }

            _dmxConnection.Connect(ComComboBox.SelectedItem.ToString());
        }

        private void DmxConnection_StateChanged(object sender, EventArgs e)
        {
            DmxLog.Note($"Interface DMX : {_dmxConnection.StatusMessage}");
            AppLog.Info($"Interface DMX : {_dmxConnection.StatusMessage} ({_dmxConnection.BaudRate} bauds)");
            switch (_dmxConnection.State)
            {
                case DmxConnectionState.Connected:
                    ComButton.Text = "Se déconnecter";
                    selectPort(_dmxConnection.PortName);
                    break;
                case DmxConnectionState.Reconnecting:
                    ComButton.Text = "Annuler";
                    break;
                default:
                    ComButton.Text = "Se connecter";
                    break;
            }
            ComComboBox.Enabled = _dmxConnection.State == DmxConnectionState.Disconnected;
            _statusBar.SetDmxState(_dmxConnection.State, _dmxConnection.PortName);
            StatusNotifier.Show(_dmxConnection.StatusMessage, _dmxConnection.StatusIsError);
        }

        /// <summary>Met à jour la liste des ports (Arduino branché / débranché) en gardant la sélection.</summary>
        private void refreshPortList()
        {
            var selected = ComComboBox.SelectedItem as string;
            ComComboBox.BeginUpdate();
            ComComboBox.Items.Clear();
            foreach (var port in _dmxConnection.AvailablePorts)
            {
                ComComboBox.Items.Add(port);
            }
            ComComboBox.EndUpdate();

            if (selected == null || !selectPort(selected))
            {
                if (ComComboBox.Items.Count > 0) ComComboBox.SelectedIndex = 0;
            }
        }

        private bool selectPort(string portName)
        {
            var index = ComComboBox.Items.IndexOf(portName);
            if (index < 0) return false;
            ComComboBox.SelectedIndex = index;
            return true;
        }

        /// <summary>
        /// Boucle de sortie (25 ms) : fait avancer les fondus de chaque LED, puis envoie l'univers DMX
        /// si l'interface est connectée.
        /// </summary>
        private void TimerSerial_Tick(object sender, EventArgs e)
        {
            var now = _outputClock.ElapsedMilliseconds;
            // Chaque étape est isolée : une erreur (notée dans le journal) n'empêche pas les suivantes,
            // la sortie DMX continue en plein show
            // Tempo : pas des scènes auto et animations calés sur la musique
            ErrorHandler.Run("Sortie : tempo", () => LiveTempo.Update(now));
            // Fondu au noir (bouton du Master, touche V)
            ErrorHandler.Run("Sortie : fondu au noir", () => LiveOutput.Update(now));
            // Effets (chenillard, arc-en-ciel...) posés par-dessus la sortie des LED
            ErrorHandler.Run("Sortie : effets", () => LiveEffects.Apply(now));
            // Lumière principale (au-dessus des effets) : suit la liste des LED du show
            ErrorHandler.Run("Sortie : lumière principale", () => LiveMainLights.Apply(_ledControls, ShowStore.Current.Document.MainLights, now));
            // Après effets et lumière principale : la LED qui en a un donne la sortie de son adresse
            ErrorHandler.Run("Sortie : LED liées", () => _linkedLeds.Apply(_ledControls));
            foreach (var ledControl in _ledControls)
            {
                // Une LED en erreur ne bloque pas les autres
                try
                {
                    ledControl.UpdateOutput(now);
                }
                catch (Exception ex)
                {
                    ErrorHandler.Report($"Sortie de la LED « {ledControl.Led?.Name} »", ex);
                }
            }

            // Univers DMX construit à partir de l'adresse (ChannelBegin) de chaque LED, même sans interface :
            // le moniteur DMX montre ce qui partirait
            Array.Clear(_dmxUniverse, 0, _dmxUniverse.Length);
            // LED de modèles différents sur les mêmes canaux : la dernière modifiée écrit en dernier,
            // c'est elle qui part vers l'interface (et non celle qui est la dernière de la liste)
            foreach (var ledControl in _ledControls.OrderBy(x => x.LastChangeMs))
            {
                try
                {
                    ledControl.WriteDmx(_dmxUniverse);
                }
                catch (Exception ex)
                {
                    ErrorHandler.Report($"Univers DMX de la LED « {ledControl.Led?.Name} »", ex);
                }
            }
            if (_dmxConnection.State == DmxConnectionState.Connected)
            {
                ErrorHandler.Run("Envoi DMX", () => _dmxConnection.Update(_dmxUniverse));
            }
        }
    }
}
