using HLight.Enums;
using HLight.Models;
using HLight.Repositories;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    public partial class HGroupControl : UserControl, IThemeable
    {
        public List<HLedControl> SelectedLedControls { get; set; }
        public List<HLedControl> LedControls { get; set; }
        public Group Group { get; set; }
        private MetroFramework.Controls.MetroPanel _groupCommandPanel;
        public MetroFramework.Controls.MetroPanel GroupCommandPanel
        {
            get => _groupCommandPanel;
            set
            {
                _groupCommandPanel = value;
                foreach (var part in _movementParts) part.GroupCommandPanel = value;
            }
        }
        public bool IsSelected { get; set; }

        public List<Animation> Animations { get; set; }

        private List<HGroupControl> _groupControls;
        private Animation _currentAnimation;
        private FlowLayoutPanel _currentPanel;
        private HSceneButton _currentSceneButton;
        private HAnimationButton _currentAnimationButton;
        private HLedLabel _currentLedLabel;
        private bool _isPlay = false;
        private bool _isPlayAnimation = false;
        private int _iAuto = 0;
        private int _iAutoAnimation = 0;
        private HTrackBar _channelMasterSpeedBar;
        private HTrackBar _channelFaderBar;

        private GroupRepository _groupRepository;
        private SceneRepository _sceneRepository;
        private ScenePageRepository _scenePageRepository;
        private AnimationRepository _animationRepository;

        // Flash du groupe : intensité et couleur au maximum (blanc plein)
        private static readonly IDictionary<ChannelType, int> FullFlashValues = new Dictionary<ChannelType, int>
        {
            { ChannelType.Dimmer, 255 },
            { ChannelType.Red, 255 },
            { ChannelType.Green, 255 },
            { ChannelType.Blue, 255 },
            { ChannelType.White, 255 },
            { ChannelType.Saturation, 0 },   // mode HSI : saturation nulle = blanc
        };
        private readonly object _groupFlashSource = new object();
        // Flashs en cours (source → LED concernées), pour toujours les relâcher sur les bonnes LED
        private readonly Dictionary<object, List<HLedControl>> _activeFlashes = new Dictionary<object, List<HLedControl>>();
        private HSceneButton _flashingSceneButton;

        private const int SelectionBorderWidth = 3;

        public HGroupControl()
        {
            InitializeComponent();
            setupParts();
            setupShortcuts();
            setupTempo();
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
            // Un clic n'importe où dans le groupe (scènes, boutons, champs...) le sélectionne
            hookSelection(this);
            LedControls = new List<HLedControl>();
            Group = new Group();
            Group.Leds = new List<Led>();
            Group.ScenePages = new List<ScenePage>();
            Animations = new List<Animation>();
            setupAnimations();
            setupSelection();
            setupResize();
            setupShowLock();
        }

        public HGroupControl(Group group,
            List<HLedControl> selectedLedControls,
            List<HGroupControl> groupControls,
            HTrackBar channelMasterSpeedBar,
            HTrackBar channelFaderBar) : this()
        {
            Group = group;
            if (Group.ScenePages == null)
            {
                Group.ScenePages = new List<ScenePage>();
            }
            if (Group.Leds == null)
            {
                Group.Leds = new List<Led>();
            }
            SelectedLedControls = selectedLedControls;
            _groupControls = groupControls;
            _channelMasterSpeedBar = channelMasterSpeedBar;
            _channelFaderBar = channelFaderBar;
            hookMasterFaders();

            _groupRepository = GroupRepository.GetInstance();
            _sceneRepository = SceneRepository.GetInstance();
            _scenePageRepository = ScenePageRepository.GetInstance();
            _animationRepository = AnimationRepository.GetInstance();
            populateContent(selectedLedControls);
            applyGroupSize();
        }

        /// <summary>Scènes, animations et LED du groupe (voir aussi ReloadContent).</summary>
        private void populateContent(List<HLedControl> ledControls)
        {
            Animations = _animationRepository.GetAnimationsByGroupId(Group.Id);

            foreach (var scenePage in Group.ScenePages)
            {
                var scenes = _sceneRepository.GetScenesByScenePageKey(scenePage.Key);
                scenePage.Scenes = scenes;

                // Chaque page va dans l'onglet de même nom (Bank1, Bank2...), pas selon sa position
                // dans la liste : sinon les scènes de Bank2 s'affichaient dans l'onglet 1
                var panel = getScenePanel(scenePage.Name);
                if (panel == null) continue;
                foreach (var scene in scenes)
                {
                    insertSceneInScenePagePanel(scene, panel);
                }
            }

            linkAnimationScenes();
            foreach (var animation in Animations)
            {
                insertAnimationInGroupPanel(animation);
            }

            foreach (var led in ledControls)
            {
                insertLedInLedPanel(led);
            }
            RefreshShortcuts();
            refreshAnimationEditor();
            // Lyres du groupe : leurs scènes et animations de mouvement, sous celles des couleurs
            syncMovementPart();
        }

        public void ChangeSceneChannel(Scene scene)
        {
            foreach (var ledControl in LedControls)
            {
                var currentLed = scene.Leds.Where(x => x.Key == ledControl.Led.Key).FirstOrDefault();
                if (currentLed != null)
                {
                    foreach (var currentChannel in currentLed.Channels)
                    {
                        // Groupe Couleurs / Mouvements : les autres canaux restent à l'autre groupe
                        if (!includes(currentChannel.Type)) continue;
                        var channel = ledControl.Led.Channels.Where(x => x.Type == currentChannel.Type).FirstOrDefault();
                        if (channel == null) continue;
                        // Valeur enregistrée telle quelle : le Grand Master est appliqué à la sortie
                        // (HLedControl.WriteDmx). L'appliquer ici aussi le comptait deux fois.
                        // Le passage à cette valeur se fait en fondu (HLedControl.FadeTimeMs).
                        channel.Value = currentChannel.Value;
                    }
                }
                else
                {
                    // LED absente de la scène : éteinte, une lyre garde sa position
                    foreach (var channel in ledControl.Led.Channels)
                    {
                        if (!includes(channel.Type) || keepsWhenOff(channel.Type)) continue;
                        channel.Value = 0;
                    }
                }
            }
        }

        /// <summary>Flash du groupe : toutes ses LED au maximum (blanc plein) tant que c'est maintenu.</summary>
        public void BeginGroupFlash()
        {
            beginFlash(_groupFlashSource, LedControls.Select(x => new KeyValuePair<HLedControl, IDictionary<ChannelType, int>>(x, FullFlashValues)));
        }

        public void EndGroupFlash()
        {
            endFlash(_groupFlashSource);
        }

        /// <summary>
        /// Flash d'une scène : ses LED prennent les valeurs de la scène tant que c'est maintenu,
        /// puis reviennent à leur état précédent. Les LED absentes de la scène ne bougent pas.
        /// </summary>
        public void BeginSceneFlash(Scene scene)
        {
            var flashes = new List<KeyValuePair<HLedControl, IDictionary<ChannelType, int>>>();
            foreach (var ledControl in LedControls)
            {
                var sceneLed = scene.Leds.FirstOrDefault(x => x.Key == ledControl.Led.Key);
                if (sceneLed == null) continue;

                var values = new Dictionary<ChannelType, int>();
                foreach (var channel in sceneLed.Channels)
                {
                    if (includes(channel.Type)) values[channel.Type] = channel.Value;
                }
                if (values.Count == 0) continue;
                flashes.Add(new KeyValuePair<HLedControl, IDictionary<ChannelType, int>>(ledControl, values));
            }
            beginFlash(scene, flashes);
        }

        public void EndSceneFlash(Scene scene)
        {
            endFlash(scene);
        }

        /// <summary>Relâche tous les flashs du groupe (perte du focus, touche relâchée hors fenêtre...).</summary>
        public void EndAllFlashes()
        {
            foreach (var source in _activeFlashes.Keys.ToList())
            {
                endFlash(source);
            }
            _flashingSceneButton = null;
        }

        private void beginFlash(object source, IEnumerable<KeyValuePair<HLedControl, IDictionary<ChannelType, int>>> flashes)
        {
            endFlash(source);
            var leds = new List<HLedControl>();
            foreach (var flash in flashes)
            {
                flash.Key.BeginFlash(source, flash.Value);
                leds.Add(flash.Key);
            }
            _activeFlashes[source] = leds;
        }

        private void endFlash(object source)
        {
            if (!_activeFlashes.TryGetValue(source, out var leds)) return;
            foreach (var led in leds)
            {
                led.EndFlash(source);
            }
            _activeFlashes.Remove(source);
        }

        private void FlashButton_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            SelectGroup(true);
            BeginGroupFlash();
        }

        private void FlashButton_MouseUp(object sender, MouseEventArgs e)
        {
            EndGroupFlash();
        }

        private void AddLedButton_Click(object sender, EventArgs e)
        {
            if (ShowLock.Refuse("ajouter des LED au groupe")) return;
            if (SelectedLedControls.Count == 0)
            {
                StatusNotifier.Show($"{Group.Name} : sélectionnez au moins une LED pour l'ajouter au groupe", isError: true);
            }
            else
            {
                AddLeds(SelectedLedControls);
            }
        }

        /// <summary>
        /// Ajoute des LED au groupe (celles qui y sont déjà sont ignorées), en une seule étape d'annulation,
        /// et affiche la liste des LED du groupe. Renvoie le nombre de LED ajoutées.
        /// </summary>
        public int AddLeds(IEnumerable<HLedControl> leds)
        {
            LedGroupTabControl.SelectedIndex = 0;
            var newLeds = leds.Where(x => !x.IsDisposed && !LedControls.Contains(x)).Distinct().ToList();
            if (newLeds.Count == 0) return 0;

            var description = newLeds.Count > 1 ? $"Ajouter {newLeds.Count} LED au groupe « {Group.Name} »" : null;
            using (ShowStore.Current.BeginChange(description))
            {
                foreach (var led in newLeds)
                {
                    insertLedInLedPanel(led);
                    _groupRepository.AddLed(Group.Key, led.Led.Key);
                }
            }
            // Lyres ajoutées : partie Mouvements créée ou complétée
            syncMovementPart();
            return newLeds.Count;
        }

        private void insertLedInLedPanel(HLedControl led)
        {
            var ledLabel = new HLedLabel();
            ledLabel.AutoSize = true;
            ledLabel.FontSize = MetroFramework.MetroLabelSize.Small;
            ledLabel.Name = led.Led.Name;
            ledLabel.Size = new System.Drawing.Size(39, 15);
            ledLabel.TabIndex = 4;
            ledLabel.Text = led.Led.Name;
            ledLabel.UseCustomBackColor = true;
            ledLabel.LedControl = led;
            ledLabel.MouseDown += LedLabel_Click;
            this.LedPanel.Controls.Add(ledLabel);
            LedControls.Add(led);
            Group.Leds.Add(led.Led);
        }

        private void LedLabel_Click(object sender, MouseEventArgs e)
        {
            var ledLabel = (HLedLabel)sender;
            if (e.Button == MouseButtons.Right)
            {
                LedContextMenu.Show(ledLabel, e.X, e.Y);
                _currentLedLabel = ledLabel;
            }
        }

        private void AddSceneButton_Click(object sender, EventArgs e)
        {
            if (ShowLock.Refuse("enregistrer une scène")) return;
            // Groupe avec lyres : scène des couleurs ou des mouvements
            if (_partsShown)
            {
                ThemeManager.Apply(_addSceneMenu);
                _addSceneMenu.Show(AddSceneButton, new Point(0, AddSceneButton.Height));
                return;
            }
            addScene();
        }

        private void addScene()
        {
            if (ShowLock.Refuse("enregistrer une scène")) return;
            if (LedControls.Count == 0)
            {
                StatusNotifier.Show($"{Group.Name} : ajoutez au moins une LED au groupe", isError: true);
            }
            else
            {
                (_owner ?? this).LedGroupTabControl.SelectedIndex = 1;
                // La partie où la scène est ajoutée devient la partie active
                _owner?.setActivePart(this);
                if (_owner == null) setActivePart(null);
                // Page de scènes éventuellement créée + scène = une seule étape d'annulation
                using (ShowStore.Current.BeginChange())
                {
                    insertNewScene();
                }
            }
        }

        private void insertNewScene()
        {
            if (!LedControls.Any(x => x.Led.Channels.Any(c => includes(c.Type))))
            {
                StatusNotifier.Show($"{Group.Name} : aucune LED du groupe n'a de canal {ChannelFilter.Name(groupChannels).ToLower()}", isError: true);
                return;
            }

            ScenePage scenePage;
            if (Group.ScenePages.Any(x => x.Name == SceneTabControl.SelectedTab.Name))
            {
                scenePage = Group.ScenePages.Where(x => x.Name == SceneTabControl.SelectedTab.Name).FirstOrDefault();
            }
            else
            {
                scenePage = new ScenePage()
                {
                    Name = SceneTabControl.SelectedTab.Name,
                    Scenes = new List<Scene>(),
                    GroupId = Group.Id,
                    Key = Guid.NewGuid(),
                };

                scenePage.Id = _scenePageRepository.InsertScenePage(scenePage);
            }

            var index = nextSceneNumber(SceneTabControl.SelectedTab.Name);
            var scene = new Scene()
            {
                Order = index,
                Name = index.ToString(),
                Leds = new List<Led>(),
                ScenePageId = scenePage.Id,
                Key = Guid.NewGuid()
            };

            foreach (var led in LedControls)
            {
                var newLed = new Led()
                {
                    Id = led.Led.Id,
                    Key = led.Led.Key,
                    Name = led.Led.Name,
                    ChannelBegin = led.Led.ChannelBegin,
                    Channels = new List<LedChannel>(),
                    StoreLedId = led.Led.StoreLedId,
                    StoreLed = led.Led.StoreLed
                };
                foreach (var channel in led.Led.Channels)
                {
                    // Groupe Couleurs / Mouvements : la scène ne garde que ses canaux
                    if (!includes(channel.Type)) continue;
                    var newChannel = new LedChannel()
                    {
                        ChannelNumber = channel.ChannelNumber,
                        Id = channel.Id,
                        Type = channel.Type,
                        Value = channel.Value
                    };
                    newLed.Channels.Add(newChannel);
                }
                if (newLed.Channels.Count > 0) scene.Leds.Add(newLed);
            }

            _sceneRepository.InsertScene(scene);
            var pannel = SceneTabControl.SelectedTab.Controls.OfType<Control>().Where(x => x is FlowLayoutPanel).FirstOrDefault();
            insertSceneInScenePagePanel(scene, (FlowLayoutPanel)pannel);

            scenePage.Scenes.Add(scene);

            if (!Group.ScenePages.Contains(scenePage))
            {
                Group.ScenePages.Add(scenePage);
            }
            RefreshShortcuts();
        }

        private FlowLayoutPanel getScenePanel(string scenePageName)
        {
            var tab = SceneTabControl.TabPages.Cast<TabPage>().FirstOrDefault(x => x.Name == scenePageName);
            return tab?.Controls.OfType<FlowLayoutPanel>().FirstOrDefault();
        }

        /// <summary>
        /// Numéro de la prochaine scène de la page : le plus grand numéro déjà affiché + 1.
        /// Calculé sur les scènes visibles de l'onglet (ordre et nom), pour ne jamais réutiliser
        /// un numéro existant, même avec des données anciennes incohérentes.
        /// </summary>
        private int nextSceneNumber(string scenePageName)
        {
            var max = 0;
            var panel = getScenePanel(scenePageName);
            if (panel == null) return 1;
            foreach (var button in panel.Controls.OfType<HSceneButton>())
            {
                if (button.Scene == null) continue;
                max = Math.Max(max, button.Scene.Order);
                if (int.TryParse(button.Scene.Name, out var number))
                {
                    max = Math.Max(max, number);
                }
            }
            return max + 1;
        }

        private void insertSceneInScenePagePanel(Scene scene, FlowLayoutPanel panel)
        {
            var buttonScene = new HSceneButton();
            buttonScene.Name = scene.Name;
            buttonScene.Text = scene.Name;
            buttonScene.MouseDown += ButtonScene_Click;
            buttonScene.MouseUp += ButtonScene_MouseUp;
            buttonScene.Scene = scene;
            panel.Controls.Add(buttonScene);
        }

        private void ButtonScene_Click(object sender, MouseEventArgs e)
        {
            var buttonScene = (HSceneButton)sender; 
            if (e.Button == MouseButtons.Right)
            {
                // Avant Show : le menu s'adapte à la scène cliquée (ou à la sélection)
                _currentSceneButton = buttonScene;
                SceneContextMenu.Show(buttonScene, 10, 10);
            }
            else if (e.Button == MouseButtons.Left && (Control.ModifierKeys & Keys.Control) == Keys.Control)
            {
                // Ctrl + clic : sélection de plusieurs scènes (à supprimer ensemble)
                toggleMark(buttonScene);
            }
            else if (e.Button == MouseButtons.Left && _markedScenes.Count > 0)
            {
                ClearMarks();
                TriggerScene(buttonScene.Scene);
            }
            else if ((Control.ModifierKeys & Keys.Shift) == Keys.Shift)
            {
                // Maj + clic maintenu : flash de la scène
                _flashingSceneButton = buttonScene;
                BeginSceneFlash(buttonScene.Scene);
            }
            else
            {
                // Jouée, et ajoutée à l'animation si un enregistrement est en cours
                TriggerScene(buttonScene.Scene);
            }
        }

        private void ButtonScene_MouseUp(object sender, MouseEventArgs e)
        {
            if (_flashingSceneButton == sender)
            {
                EndSceneFlash(_flashingSceneButton.Scene);
                _flashingSceneButton = null;
            }
        }

        private void startAutoScene()
        {
            GroupCommandPanel.Visible = true;
            TimerSpeed.Start();
            updatePlayPauseIcon();
        }

        public void PauseAutoScene()
        {
            TimerSpeed.Stop();
            updatePlayPauseIcon();
        }

        /// <summary>
        /// Éteint le groupe (en fondu), sans avoir à créer une scène noire :
        /// couleurs, stroboscope, programme... à 0. Le Dimmer est conservé pour qu'un fader
        /// de couleur ou une scène rallume la LED normalement ; une LED sans couleur passe son Dimmer à 0.
        /// La lecture auto et l'animation du groupe sont arrêtées, sinon elles le rallumeraient.
        /// </summary>
        public void TurnOff()
        {
            // Un effet (arc-en-ciel, chenillard...) rallumerait les LED
            // Effets = couleurs : un groupe Mouvements les laisse au groupe Couleurs
            if (groupChannels != GroupChannels.Movements) LiveEffects.Stop(LedControls);
            StopAnimation();
            PauseAutoScene();
            _isPlay = false;

            foreach (var ledControl in LedControls)
            {
                var hasColor = ledControl.Led.Channels.Any(x => x.Type == ChannelType.Red
                    || x.Type == ChannelType.Green
                    || x.Type == ChannelType.Blue);
                foreach (var channel in ledControl.Led.Channels)
                {
                    if (!includes(channel.Type)) continue;
                    if (channel.Type == ChannelType.Dimmer && hasColor) continue;
                    // Une lyre éteinte reste où elle est : ne pas la renvoyer en position 0
                    if (keepsWhenOff(channel.Type)) continue;
                    channel.Value = 0;
                }
            }
        }

        private static bool keepsWhenOff(ChannelType type)
        {
            return type == ChannelType.Pan || type == ChannelType.PanFine
                || type == ChannelType.Tilt || type == ChannelType.TiltFine
                || type == ChannelType.PanTiltSpeed || type == ChannelType.Zoom;
        }

        private void OffButton_Click(object sender, EventArgs e)
        {
            SelectGroup(true);
            TurnOff();
        }

        public void ApplyTheme()
        {
            // Icônes noires illisibles sur fond sombre : version recolorée selon le thème
            updatePlayPauseIcon();
            updateAddAnimationButton();
            updateSelectionVisual();
            if (_sceneSeparator != null) _sceneSeparator.BackColor = ThemeManager.Palette.Border;
            if (_animationSeparator != null) _animationSeparator.BackColor = ThemeManager.Palette.Border;
            foreach (var part in _movementParts) part.ApplyTheme();
            updateLyreModeLabel();
        }

        public void SelectGroup(bool select)
        {
            this.IsSelected = select;
            if (this.IsSelected && _groupControls != null)
            {
                foreach (var groupControl in _groupControls)
                {
                    if (this != groupControl && groupControl.IsSelected)
                    {
                        groupControl.SelectGroup(false);
                    }
                }
            }
            // Les faders Vitesse et Fondu du Master montrent (et règlent) l'animation du groupe sélectionné
            var active = ActivePart;
            if (this.IsSelected && active.isAnimationActive) active.syncMasterFaders();
            targetActiveTempo();
            updateSelectionVisual();
        }

        private void hookSelection(Control parent)
        {
            parent.MouseDown += SelectionTarget_MouseDown;
            foreach (Control child in parent.Controls)
            {
                hookSelectionChild(child);
            }
            // Scènes, animations et LED ajoutées plus tard
            parent.ControlAdded += (s, e) => hookSelectionChild(e.Control);
        }

        private void hookSelectionChild(Control child)
        {
            if (child == DeleteGroupButton) return;
            hookSelection(child);
        }

        private void SelectionTarget_MouseDown(object sender, MouseEventArgs e)
        {
            // Partie Mouvements : son groupe reçoit les mêmes clics (ses listes sont dans ses onglets)
            if (_owner != null) return;
            if (!IsSelected) SelectGroup(true);
            var part = partAt(sender as Control);
            if (part != null) setActivePart(part == this ? null : part);
        }

        /// <summary>
        /// Groupe sélectionné : fond teinté et bordure à la couleur d'accent.
        /// (Plus de BorderStyle.Fixed3D : peu visible et il décalait le contenu.)
        /// </summary>
        private void updateSelectionVisual()
        {
            this.BorderStyle = BorderStyle.None;
            var surface = ThemeManager.Palette.Surface;
            this.BackColor = IsSelected ? blend(surface, ThemeManager.Accent, 0.15) : surface;
            // Sinon l'icône garde un carré de la couleur de fond précédente
            this.DeleteGroupButton.BackColor = Color.Transparent;
            Invalidate();
        }

        private static Color blend(Color background, Color color, double amount)
        {
            return Color.FromArgb(
                (int)(background.R + (color.R - background.R) * amount),
                (int)(background.G + (color.G - background.G) * amount),
                (int)(background.B + (color.B - background.B) * amount));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            // Les onglets débordaient du groupe (1191 x 861) et masquaient la bordure de sélection.
            // Recalculé à chaque mise en page : reste juste après la mise à l'échelle DPI.
            var margin = SelectionBorderWidth;
            var bounds = new Rectangle(margin, LedGroupTabControl.Top,
                Math.Max(0, ClientSize.Width - 2 * margin),
                Math.Max(0, ClientSize.Height - LedGroupTabControl.Top - margin));
            if (LedGroupTabControl.Bounds != bounds)
            {
                LedGroupTabControl.Bounds = bounds;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (IsSelected || IsCapturingAnimation)
            {
                // Rouge : enregistrement d'une animation en cours
                var color = IsCapturingAnimation ? HSceneButton.CaptureColor : ThemeManager.Accent;
                using (var pen = new Pen(color, SelectionBorderWidth))
                {
                    var offset = SelectionBorderWidth / 2f;
                    e.Graphics.DrawRectangle(pen, offset, offset,
                        ClientSize.Width - SelectionBorderWidth, ClientSize.Height - SelectionBorderWidth);
                }
            }
            else
            {
                // Séparation discrète entre les groupes
                using (var pen = new Pen(ThemeManager.Palette.Border))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
                }
            }
        }

        private void PlayPauseButton_Click(object sender, EventArgs e)
        {
            // Animation en cours : pause / reprise (la lecture auto reprend après « Arrêter l'animation » ou OFF)
            if (isAnimationActive)
            {
                toggleAnimationPause();
                return;
            }

            _currentPanel = (FlowLayoutPanel) SceneTabControl.SelectedTab.Controls.OfType<Control>()
                .Where(x => x is FlowLayoutPanel).First();
            if (LedControls.Count == 0)
            {
                StatusNotifier.Show($"{Group.Name} : ajoutez au moins une LED au groupe", isError: true);
            }
            else if (_currentPanel.Controls.Count < 2)
            {
                StatusNotifier.Show($"{Group.Name} : ajoutez au moins deux scènes dans cette page pour la lecture auto", isError: true);
            }
            else
            {
                _isPlay = !_isPlay;
                if (_isPlay)
                {
                    startAutoScene();
                }
                else
                {
                    PauseAutoScene();
                }
            }
        }

        private void TimerSpeed_Tick(object sender, EventArgs e)
        {
            // Synchro tempo : les pas viennent de LiveTempo (HGroupControl.Tempo.cs)
            if (sender is Timer && Tempo.IsDriving) return;
            // Fondu au noir : lecture auto figée
            if (sender is Timer && LiveOutput.AnimationsFrozen) return;
            if (_currentPanel == null || _currentPanel.Controls.Count == 0) return;
            if (_iAuto >= _currentPanel.Controls.Count) _iAuto = 0;
            var sceneControl = (HSceneButton)_currentPanel.Controls[_iAuto];
            ChangeSceneChannel(sceneControl.Scene);
            _iAuto++;
        }

        /// <summary>
        /// « + » : nouvelle animation (mode enregistrement, voir HGroupControl.Animations.cs) ;
        /// pendant l'enregistrement : valider.
        /// </summary>
        private void AddAnimationButton_Click(object sender, EventArgs e)
        {
            if (!IsCapturingAnimation && ShowLock.Refuse("créer une animation")) return;
            if (IsCapturingAnimation) ValidateAnimationCapture();
            // Liste Lyres : mouvement généré ou animation pas à pas
            else if (!showAddAnimationMenu()) startAnimationCapture(null);
        }

        private void insertAnimationInGroupPanel(Animation animation)
        {
            var buttonAnimation = new HAnimationButton();
            buttonAnimation.Location = new System.Drawing.Point((buttonAnimation.Width + 5) * (AnimationPanel.Controls.Count), 0);
            buttonAnimation.Name = animation.Name;
            buttonAnimation.Text = animation.Name;
            buttonAnimation.MouseDown += ButtonAnimation_Click;
            buttonAnimation.Animation = animation;
            AnimationPanel.Controls.Add(buttonAnimation);
        }

        private void ButtonAnimation_Click(object sender, MouseEventArgs e)
        {
            var buttonAnimation = (HAnimationButton)sender;
            if (e.Button == MouseButtons.Right)
            {
                _currentAnimationButton = buttonAnimation;
                // Clic droit : l'animation s'affiche aussi dans l'éditeur, sans la lancer
                _editedAnimation = buttonAnimation.Animation;
                refreshAnimationEditor();
                _stopAnimationMenuItem.Visible = buttonAnimation.Animation == _currentAnimation && isAnimationActive;
                AnimationContextMenu.Show(buttonAnimation, 10, 10);
            }
            else if (e.Button == MouseButtons.Left && (Control.ModifierKeys & Keys.Control) == Keys.Control)
            {
                // Ctrl + clic : sélection de plusieurs animations (à supprimer ensemble)
                toggleMark(buttonAnimation);
            }
            else if (e.Button == MouseButtons.Left)
            {
                ClearMarks();
                // Toujours depuis le pas 1, avec la vitesse et le fondu par défaut
                LaunchAnimation(buttonAnimation.Animation);
            }
        }

        private void DeleteLedMenuItem_Click(object sender, EventArgs e)
        {
            if (ShowLock.Refuse("retirer une LED du groupe")) return;
            if (!UserPrompts.ConfirmDelete(FindForm(),
                $"Retirer « {_currentLedLabel.LedControl.Led.Name} » du groupe « {Group.Name} » ?\n" +
                "La LED reste dans l'univers.")) return;

            _groupRepository.RemoveLedInGroup(_currentLedLabel.LedControl.Led.Id, Group.Id);
            this.LedPanel.Controls.Remove(_currentLedLabel);
            LedControls.Remove(_currentLedLabel.LedControl);
            Group.Leds.Remove(_currentLedLabel.LedControl.Led);
            syncMovementPart();
        }

        private void DeleteGroupButton_Click(object sender, EventArgs e)
        {
            if (ShowLock.Refuse("supprimer le groupe")) return;
            var sceneCount = Group.ScenePages?.Sum(x => x.Scenes?.Count ?? 0) ?? 0;
            var animationCount = Animations?.Count ?? 0;
            if (!UserPrompts.ConfirmDelete(FindForm(),
                $"Supprimer le groupe « {Group.Name} » ?\n" +
                $"Ses {sceneCount} scène(s) et {animationCount} animation(s) seront supprimées. " +
                "Les LED restent dans l'univers.")) return;

            EndAllFlashes();
            // Sinon la lecture auto ou l'animation du groupe supprimé continuait sur ses LED
            TimerAnimation.Stop();
            TimerSpeed.Stop();
            this._groupRepository.DeleteGroup(Group.Key);
            this.Parent.Controls.Remove(this);
            this._groupControls.Remove(this);
            // Les groupes suivants changent de numéro (touches 1 à 0)
            refreshAllGroupShortcuts();
        }

        private void HGroupControl_Click(object sender, EventArgs e)
        {
            SelectGroup(true);
        }

        private void LedGroupTabControl_Click(object sender, EventArgs e)
        {
            HGroupControl_Click(sender, e);
        }

        private void LedTabPage_Click(object sender, EventArgs e)
        {
            HGroupControl_Click(sender, e);
        }

        private void NameGroupText_TextChanged(object sender, EventArgs e)
        {
            _groupRepository.UpdateName(Group.Key, NameGroupText.Text);
            if (_owner == null) refreshMovementPartNames();
        }

        private void SceneTabControl_SelectedIndexChanged(object sender, EventArgs e)
        {
            PauseAutoScene();
        }
    }
}
