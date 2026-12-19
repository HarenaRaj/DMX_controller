using HLight.Models;
using HLight.Enums;
using HLight.Services;
using MetroFramework;
using MetroFramework.Controls;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Animations du groupe : suite de scènes choisies (de n'importe quelle page, répétitions permises)
    /// jouée en boucle, avec une vitesse et un fondu par défaut.
    /// <list type="bullet">
    /// <item>Création : « + » (onglet des scènes) puis clic sur les scènes dans l'ordre ; « + » ou Entrée : valider.</item>
    /// <item>Lecture : clic (ou touche) = départ au pas 1 avec les valeurs par défaut, même si elle tourne déjà.</item>
    /// <item>En direct : les faders Vitesse et Fondu du Master règlent l'animation du groupe sélectionné,
    /// sans toucher aux valeurs par défaut (clic droit → « Enregistrer comme défaut » pour les garder).</item>
    /// <item>Onglet « Liste des animations » : pas de l'animation choisie (glisser pour réordonner, clic droit pour retirer).</item>
    /// </list>
    /// </summary>
    public partial class HGroupControl
    {
        private static readonly Color LiveColor = Color.FromArgb(255, 140, 0);

        // Valeurs en direct de l'animation en cours : jamais enregistrées
        private int _liveSpeed;
        private int _liveFader;
        private bool _isAnimationPaused;
        private int _lastAnimationStep = -1;
        // Un groupe recale les faders du Master sur son animation : aucun groupe ne le prend pour un réglage en direct
        private static bool s_syncingMasterFaders;

        // Animation affichée dans l'éditeur (dernière lancée ou clic droit)
        private Animation _editedAnimation;
        private string _chipsSignature;

        // Mode enregistrement : null = inactif ; cible null = nouvelle animation, sinon ajout de pas
        private List<Scene> _captureScenes;
        private Animation _captureTarget;

        private MetroLabel _stepsLabel, _animationInfoLabel, _liveInfoLabel, _captureLabel, _movementLabel;
        private FlowLayoutPanel _stepsPanel;
        private MetroButton _animationPlayPauseButton, _addStepsButton, _resetLiveButton, _saveDefaultButton, _captureValidateButton, _captureCancelButton;
        private Panel _capturePanel;
        private ToolStripMenuItem _stopAnimationMenuItem, _saveDefaultMenuItem, _addStepsMenuItem;

        // Ligne « en direct » affichée / valeurs modifiées (Visible est faux quand l'onglet est caché)
        private bool _liveRowShown, _liveModified;

        private HStepChip _dragChip;
        private Point _dragStart;

        public bool IsCapturingAnimation => _captureScenes != null;

        // L'animation suit le tempo tapé seulement après un tap (ou la synchro) sur sa partie :
        // lancée d'un clic, elle part toujours à sa vitesse par défaut
        private bool _followsTempo;

        private bool animationFollowsTempo => _followsTempo && Tempo.IsDriving;

        private bool isAnimationActive => _currentAnimation != null && (_isPlayAnimation || _isAnimationPaused);

        private bool isLiveModified => isAnimationActive
            && (_liveSpeed != _currentAnimation.Speed || (_currentAnimation.Movement == null && _liveFader != _currentAnimation.Fader));

        #region Mise en place

        /// <summary>À appeler après InitializeComponent (contrôles de l'éditeur et du mode enregistrement).</summary>
        private void setupAnimations()
        {
            AnimationPanel.WrapContents = true;
            // Hauteur selon le nombre de rangées : pas de barre de défilement forcée
            AnimationPanel.AutoScrollMinSize = Size.Empty;

            _stepsLabel = new MetroLabel { Text = "Pas :", FontSize = MetroLabelSize.Small, AutoSize = true };
            _stepsPanel = new FlowLayoutPanel
            {
                WrapContents = false,
                AutoScroll = true,
                AllowDrop = true,
                BackColor = Color.Transparent,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _stepsPanel.DragOver += StepChip_DragOver;
            _stepsPanel.DragDrop += StepChip_DragDrop;
            _addStepsButton = createSmallButton("+ Pas", 54);
            // Mouvement généré : « Modifier… » ouvre ses réglages (startAnimationCapture)
            _addStepsButton.Click += (s, e) => startAnimationCapture(_editedAnimation);
            _movementLabel = new MetroLabel { FontSize = MetroLabelSize.Small, AutoSize = false, Visible = false };
            _movementLabel.Click += (s, e) => { if (_editedAnimation?.Movement != null) editMovement(_editedAnimation); };
            _animationInfoLabel = new MetroLabel { FontSize = MetroLabelSize.Small, AutoSize = false };
            _liveInfoLabel = new MetroLabel
            {
                FontSize = MetroLabelSize.Small,
                FontWeight = MetroLabelWeight.Bold,
                AutoSize = false,
                UseCustomForeColor = true,
                ForeColor = LiveColor
            };
            _resetLiveButton = createSmallButton("Défaut", 60);
            _resetLiveButton.Click += (s, e) => resetLiveToDefault();
            _saveDefaultButton = createSmallButton("Enregistrer", 80);
            _saveDefaultButton.Click += (s, e) => { if (_currentAnimation != null) saveLiveAsDefault(_currentAnimation); };
            // Lecture / Pause aussi dans l'onglet des animations (même icône que celui des scènes)
            _animationPlayPauseButton = new MetroButton
            {
                BackgroundImage = PlayPauseButton.BackgroundImage,
                BackgroundImageLayout = ImageLayout.Zoom,
                Size = PlayPauseButton.Size,
                UseSelectable = true
            };
            _animationPlayPauseButton.Click += (s, e) => animationPlayPause();
            _animationHost.Controls.AddRange(new Control[]
            {
                _animationPlayPauseButton, _stepsLabel, _stepsPanel, _movementLabel, _addStepsButton, _animationInfoLabel, _liveInfoLabel, _resetLiveButton, _saveDefaultButton
            });
            _animationHost.Layout += (s, e) => layoutAnimationTab();

            _capturePanel = new Panel { BackColor = Color.Transparent, Visible = false };
            _captureLabel = new MetroLabel
            {
                FontSize = MetroLabelSize.Small,
                FontWeight = MetroLabelWeight.Bold,
                AutoSize = false,
                UseCustomForeColor = true,
                ForeColor = HSceneButton.CaptureColor
            };
            _captureValidateButton = createSmallButton("Valider", 60);
            _captureValidateButton.Click += (s, e) => ValidateAnimationCapture();
            _captureCancelButton = createSmallButton("Annuler", 60);
            _captureCancelButton.Click += (s, e) => CancelAnimationCapture();
            _capturePanel.Controls.AddRange(new Control[] { _captureLabel, _captureValidateButton, _captureCancelButton });
            _sceneHost.Controls.Add(_capturePanel);
            _capturePanel.BringToFront();
            _sceneHost.Layout += (s, e) => layoutCapturePanel();

            _stopAnimationMenuItem = new ToolStripMenuItem("Arrêter l'animation");
            _stopAnimationMenuItem.Click += (s, e) => stopLinkedAnimations();
            _saveDefaultMenuItem = new ToolStripMenuItem("Enregistrer vitesse et fondu actuels comme défaut");
            _saveDefaultMenuItem.Click += (s, e) => { if (_currentAnimationButton != null) saveLiveAsDefault(_currentAnimationButton.Animation); };
            _addStepsMenuItem = new ToolStripMenuItem("Ajouter des pas…");
            _addStepsMenuItem.Click += (s, e) => { if (_currentAnimationButton != null) startAnimationCapture(_currentAnimationButton.Animation); };
            AnimationContextMenu.Opening += (s, e) =>
            {
                var movement = _currentAnimationButton?.Animation?.Movement != null;
                _addStepsMenuItem.Text = movement ? "Modifier le mouvement…" : "Ajouter des pas…";
            };
            AnimationContextMenu.Items.Insert(0, _stopAnimationMenuItem);
            AnimationContextMenu.Items.Insert(1, _saveDefaultMenuItem);
            AnimationContextMenu.Items.Insert(2, _addStepsMenuItem);
            AnimationContextMenu.Items.Insert(3, createRenameAnimationMenuItem());

            Hints.Set(_animationPlayPauseButton, "Pause / reprise de l'animation en cours\n" +
                "Sans animation en cours : lance l'animation affichée dans l'éditeur");
            Hints.Set(_addStepsButton, "Ajouter des pas à la fin de cette animation\n(cliquez ensuite les scènes dans l'ordre)");
            Hints.Set(_resetLiveButton, "Revenir à la vitesse et au fondu par défaut (sans relancer)");
            Hints.Set(_saveDefaultButton, "Garder la vitesse et le fondu en direct comme valeurs par défaut\n(pendant la synchro tempo : le pas du tempo)");
            Hints.Set(_captureValidateButton, "Créer l'animation avec les scènes choisies (ou « + », Entrée)");
            Hints.Set(_captureCancelButton, "Abandonner l'enregistrement de l'animation");
            Hints.Set(_captureLabel, "Enregistrement d'une animation : cliquez les scènes dans l'ordre voulu\n" +
                "(toutes pages, une scène peut revenir plusieurs fois)\nRetour arrière : retirer le dernier pas");

            refreshAnimationEditor();
        }

        private static MetroButton createSmallButton(string text, int width)
        {
            return new MetroButton { Text = text, Size = new Size(width, HStepChip.ChipHeight), UseSelectable = true };
        }

        /// <summary>Faders Vitesse et Fondu du Master : réglage en direct de l'animation du groupe sélectionné.</summary>
        private void hookMasterFaders()
        {
            if (_channelMasterSpeedBar == null || _channelFaderBar == null) return;
            var speedBar = _channelMasterSpeedBar.ChannelTrackBar;
            var fadeBar = _channelFaderBar.ChannelTrackBar;
            EventHandler speedChanged = (s, e) => masterSpeed_Changed();
            EventHandler fadeChanged = (s, e) => masterFade_Changed();
            speedBar.ValueChanged += speedChanged;
            fadeBar.ValueChanged += fadeChanged;
            // Les faders du Master survivent au groupe
            Disposed += (s, e) =>
            {
                speedBar.ValueChanged -= speedChanged;
                fadeBar.ValueChanged -= fadeChanged;
            };
        }

        #endregion

        #region Lecture

        /// <summary>
        /// Lance l'animation au pas 1 avec sa vitesse et son fondu par défaut, qu'elle tourne déjà ou non.
        /// </summary>
        public void PlayAnimation(Animation animation, int startStep = 0, bool showFirstStep = true)
        {
            if (animation == null) return;
            _editedAnimation = animation;
            if (animation.Scenes == null || animation.Scenes.Count == 0)
            {
                StatusNotifier.Show($"{Group.Name} : l'animation {animation.Name} n'a aucun pas · « + Pas » pour en ajouter", isError: true);
                refreshAnimationEditor();
                return;
            }

            _currentAnimation = animation;
            _isPlayAnimation = true;
            _isAnimationPaused = false;
            // Sa vitesse par défaut, pas le tempo tapé (un nouveau tap l'y recale)
            _followsTempo = false;
            // Lancée seule : pas de meneuse ni de décalage (un lancement commun des lyres les règle ensuite)
            _followLead = null;
            _stepOffset = 0;
            _offsetStepTimer?.Stop();
            _pendingLeadStep = -1;
            _liveSpeed = animation.Speed;
            _liveFader = animation.Fader;
            _iAutoAnimation = animation.Scenes.Count > 0 ? Math.Max(0, startStep) % animation.Scenes.Count : 0;
            _lastAnimationStep = -1;

            PauseAutoScene();
            _isPlay = false;
            applyAnimationTiming();
            // Les faders du Master suivent la partie qu'ils règlent (une lyre liée lancée par une autre ne les change pas)
            if (isMasterTarget || _owner == null) syncMasterFaders();
            if (GroupCommandPanel != null) GroupCommandPanel.Visible = true;

            TimerAnimation.Stop();
            TimerAnimation.Start();
            // Pas 1 tout de suite, puis au rythme de la vitesse (ou du tempo)
            if (showFirstStep) TimerAnimation_Tick(null, EventArgs.Empty);
            refreshAnimationEditor();
        }

        /// <summary>Arrête l'animation du groupe ; ses LED reprennent le fondu du fader Fondu.</summary>
        public void StopAnimation()
        {
            var wasActive = _currentAnimation != null;
            TimerAnimation.Stop();
            _isPlayAnimation = false;
            _isAnimationPaused = false;
            _currentAnimation = null;
            _lastAnimationStep = -1;
            if (wasActive)
            {
                foreach (var ledControl in LedControls)
                {
                    setGroupFadeTime(ledControl, LiveOutput.FadeTimeMs);
                }
            }
            refreshAnimationEditor();
        }

        /// <summary>
        /// Lecture / Pause de l'onglet des animations : pause ou reprise de l'animation en cours,
        /// sinon lance celle affichée dans l'éditeur (dernière cliquée).
        /// </summary>
        private void animationPlayPause()
        {
            if (isAnimationActive)
            {
                // Lyres liées : pause / reprise de toutes ensemble
                if (lyresLinked) toggleLinkedPause();
                else toggleAnimationPause();
            }
            else if (_editedAnimation != null)
            {
                LaunchAnimation(_editedAnimation);
            }
            else
            {
                StatusNotifier.Show(Animations.Count == 0
                    ? $"{Group.Name} : créez d'abord une animation avec « + »"
                    : $"{Group.Name} : cliquez une animation pour la lancer", isError: true);
            }
        }

        /// <summary>Bouton Lecture / Pause pendant une animation : pause, puis reprise là où elle en était.</summary>
        private void toggleAnimationPause()
        {
            if (_isPlayAnimation)
            {
                TimerAnimation.Stop();
                _isPlayAnimation = false;
                _isAnimationPaused = true;
            }
            else
            {
                _isPlayAnimation = true;
                _isAnimationPaused = false;
                applyAnimationTiming();
                syncMasterFaders();
                TimerAnimation.Start();
            }
            refreshAnimationEditor();
        }

        private void TimerAnimation_Tick(object sender, EventArgs e)
        {
            // Synchro tempo : les pas viennent de LiveTempo (HGroupControl.Tempo.cs)
            if (sender is Timer && animationFollowsTempo) return;
            // Lyre liée : ses pas viennent de la lyre meneuse (HGroupControl.LyreModes.cs)
            if (sender is Timer && followingLyreLead()) return;
            // Fondu au noir : animation figée, elle reprend au pas suivant
            if (sender is Timer && LiveOutput.AnimationsFrozen) return;
            showNextAnimationStep();
            leadLyreFollowers();
        }

        /// <summary>Montre le pas <see cref="_iAutoAnimation"/> puis passe au suivant.</summary>
        private void showNextAnimationStep()
        {
            if (_currentAnimation == null || _currentAnimation.Scenes == null || _currentAnimation.Scenes.Count == 0) return;
            if (_iAutoAnimation >= _currentAnimation.Scenes.Count) _iAutoAnimation = 0;
            // Mouvement généré : le fondu suit la durée du pas (vitesse, tempo)
            if (_currentAnimation.Movement != null) applyAnimationFade();
            ChangeSceneChannel(_currentAnimation.Scenes[_iAutoAnimation]);
            _lastAnimationStep = _iAutoAnimation;
            _stepClock.Restart();
            _iAutoAnimation++;
            updateStepHighlight();
        }

        private void applyAnimationTiming()
        {
            TimerAnimation.Interval = Math.Max(1, speedToInterval(_liveSpeed));
            applyAnimationFade();
        }

        private void applyAnimationFade()
        {
            // Mouvement généré : glissement continu d'un pas au suivant (le fader Fondu ne s'applique pas)
            var fadeTimeMs = _currentAnimation?.Movement != null ? movementFadeMs() : LiveOutput.FadeTimeFromFader(_liveFader);
            foreach (var ledControl in LedControls)
            {
                setGroupFadeTime(ledControl, fadeTimeMs);
            }
        }

        /// <summary>Valeur du fader Vitesse (en haut = plus rapide) → durée d'un pas, comme la lecture auto.</summary>
        private int speedToInterval(int speed)
        {
            var bar = _channelMasterSpeedBar?.ChannelTrackBar;
            if (bar == null) return Math.Max(1, speed);
            return Math.Abs(speed - bar.Maximum - bar.Minimum);
        }

        /// <summary>
        /// Position du fader Vitesse qui donne le pas du tempo actuel : « Enregistrer » pendant la synchro
        /// garde ce rythme comme vitesse par défaut. Limitée à la course du fader.
        /// </summary>
        private int tempoSpeed(out bool clamped)
        {
            var bar = _channelMasterSpeedBar?.ChannelTrackBar;
            var stepMs = Tempo.StepMs;
            if (bar == null)
            {
                clamped = false;
                return stepMs;
            }
            var speed = bar.Maximum + bar.Minimum - stepMs;
            var limited = Math.Max(bar.Minimum, Math.Min(bar.Maximum, speed));
            clamped = limited != speed;
            return limited;
        }

        /// <summary>Faders Vitesse et Fondu du Master placés sur les valeurs en direct de l'animation.</summary>
        private void syncMasterFaders()
        {
            if (_channelMasterSpeedBar == null || _channelFaderBar == null) return;
            s_syncingMasterFaders = true;
            try
            {
                setTrackBarValue(_channelMasterSpeedBar.ChannelTrackBar, _liveSpeed);
                setTrackBarValue(_channelFaderBar.ChannelTrackBar, _liveFader);
            }
            finally
            {
                s_syncingMasterFaders = false;
            }
        }

        private static void setTrackBarValue(TrackBar bar, int value)
        {
            value = Math.Max(bar.Minimum, Math.Min(bar.Maximum, value));
            if (bar.Value != value) bar.Value = value;
        }

        private void masterSpeed_Changed()
        {
            if (!isAnimationActive || s_syncingMasterFaders || !isMasterTarget) return;
            // Synchro tempo : le fader Vitesse est sans effet ; il ne doit pas non plus devenir la vitesse
            // de l'animation quand la synchro s'arrête (elle reprend la sienne)
            if (animationFollowsTempo) return;
            _liveSpeed = _channelMasterSpeedBar.ChannelTrackBar.Value;
            TimerAnimation.Interval = Math.Max(1, speedToInterval(_liveSpeed));
            refreshAnimationEditor();
            // Lyres liées : même vitesse pour toutes, décalages rétablis une fois le fader relâché
            if (lyresLinked) scheduleLyreResync(this);
        }

        private void masterFade_Changed()
        {
            if (!isAnimationActive) return;
            if (!s_syncingMasterFaders && isMasterTarget)
            {
                _liveFader = _channelFaderBar.ChannelTrackBar.Value;
                refreshAnimationEditor();
                if (lyresLinked) shareLinkedFade();
            }
            // Le fader Fondu vient d'être appliqué à toutes les LED (ControlForm) : chaque animation garde le sien
            applyAnimationFade();
        }

        private void resetLiveToDefault()
        {
            if (!isAnimationActive) return;
            _liveSpeed = _currentAnimation.Speed;
            _liveFader = _currentAnimation.Fader;
            applyAnimationTiming();
            syncMasterFaders();
            refreshAnimationEditor();
            // Lyres liées : toutes reprennent cette vitesse et ce fondu
            if (lyresLinked) _owner.resyncLyres(this);
            StatusNotifier.Show($"Animation {_currentAnimation.Name} : vitesse et fondu par défaut");
        }

        /// <summary>
        /// Valeurs en direct (animation en cours) ou, sinon, position des faders du Master → valeurs par défaut.
        /// </summary>
        private void saveLiveAsDefault(Animation animation)
        {
            if (ShowLock.Refuse("changer la vitesse par défaut")) return;
            if (animation == null) return;
            int speed, fader;
            if (animation == _currentAnimation && isAnimationActive)
            {
                speed = _liveSpeed;
                fader = _liveFader;
            }
            else if (_channelMasterSpeedBar != null && _channelFaderBar != null)
            {
                speed = _channelMasterSpeedBar.ChannelTrackBar.Value;
                fader = _channelFaderBar.ChannelTrackBar.Value;
            }
            else return;

            // Synchro tempo : c'est le tempo qu'on entend, pas la position du fader Vitesse (sans effet)
            var clamped = false;
            if (animationFollowsTempo) speed = tempoSpeed(out clamped);

            if (animation.Speed == speed && animation.Fader == fader)
            {
                StatusNotifier.Show($"Animation {animation.Name} : ce sont déjà ses valeurs par défaut");
                return;
            }
            animation.Speed = speed;
            animation.Fader = fader;
            _animationRepository.UpdateAnimation(animation,
                $"Vitesse et fondu par défaut de l'animation {animation.Name} (« {Group.Name} »)");
            StatusNotifier.Show($"Animation {animation.Name} : nouvelles valeurs par défaut ({describeDefault(speed, fader)})"
                + (clamped ? " · tempo hors de la course du fader Vitesse, pas arrondi" : ""));
            refreshAnimationEditor();
        }

        #endregion

        #region Enregistrement (choix des scènes)

        /// <summary>
        /// Scène choisie (clic ou touche) : elle remplace ce qui tourne sur le groupe (animation, lecture auto,
        /// effets sur ses LED), puis elle est jouée et, si un enregistrement est en cours, ajoutée à l'animation.
        /// </summary>
        public void TriggerScene(Scene scene)
        {
            if (scene == null) return;
            stopRunningOnGroup(scene);
            if (IsCapturingAnimation)
            {
                _captureScenes.Add(scene);
                refreshCaptureVisuals();
            }
            ChangeSceneChannel(scene);
        }

        /// <summary>Arrête l'animation (même en pause), la lecture auto et les effets des LED du groupe.</summary>
        private void stopRunningOnGroup(Scene scene)
        {
            var stopped = new List<string>();
            if (_currentAnimation != null)
            {
                stopped.Add($"animation {_currentAnimation.Name}");
                StopAnimation();
            }
            if (TimerSpeed.Enabled || _isPlay)
            {
                stopped.Add("lecture auto");
                PauseAutoScene();
                _isPlay = false;
            }
            // Effets = couleurs : une scène de mouvement les laisse tourner
            if (groupChannels != GroupChannels.Movements && LedControls.Any(x => x.HasEffect))
            {
                stopped.Add("effets");
                // Seulement sur les LED du groupe : un effet lancé sur d'autres LED continue chez elles
                LiveEffects.Stop(LedControls);
            }
            if (stopped.Count > 0)
            {
                StatusNotifier.Show($"{Group.Name} : scène {scene.Name}, {string.Join(", ", stopped)} arrêté(s)");
            }
        }

        private void startAnimationCapture(Animation target)
        {
            if (ShowLock.Refuse(target == null ? "créer une animation" : "modifier l'animation")) return;
            // Mouvement généré : pas de pas à choisir, on règle sa forme
            if (target?.Movement != null)
            {
                editMovement(target);
                return;
            }
            if (IsCapturingAnimation && _captureTarget == target)
            {
                ValidateAnimationCapture();
                return;
            }
            if (LedControls.Count == 0)
            {
                StatusNotifier.Show($"{Group.Name} : ajoutez au moins une LED au groupe", isError: true);
                return;
            }
            if (!Group.ScenePages.Any(x => x.Scenes != null && x.Scenes.Count > 0))
            {
                StatusNotifier.Show($"{Group.Name} : créez d'abord des scènes (« Ajout Scène »)", isError: true);
                return;
            }
            // Un seul enregistrement à la fois : Entrée et les touches de scène ne visent qu'un groupe
            foreach (var groupControl in _groupControls ?? new List<HGroupControl>())
            {
                if (groupControl != this && groupControl.IsCapturingAnimation) groupControl.CancelAnimationCapture();
            }

            _captureScenes = new List<Scene>();
            _captureTarget = target;
            SelectGroup(true);
            (_owner ?? this).LedGroupTabControl.SelectedIndex = 1;
            refreshCaptureVisuals();
            StatusNotifier.Show(target == null
                ? $"{Group.Name} : nouvelle animation, cliquez les scènes dans l'ordre (toutes pages) · « + » ou Entrée : valider · Retour arrière : retirer le dernier pas"
                : $"{Group.Name} : pas à ajouter à l'animation {target.Name}, cliquez les scènes dans l'ordre · Entrée : valider");
        }

        public void ValidateAnimationCapture()
        {
            if (!IsCapturingAnimation) return;
            var steps = _captureScenes;
            var target = _captureTarget;
            endCapture();

            if (steps.Count == 0)
            {
                StatusNotifier.Show($"{Group.Name} : aucune scène choisie, rien n'a été enregistré", isError: true);
                return;
            }

            if (target == null)
            {
                var index = Animations.Count == 0 ? 1 : Animations.Max(x => x.Order) + 1;
                var animation = new Animation
                {
                    Name = index.ToString(),
                    Order = index,
                    Scenes = steps,
                    // Valeurs par défaut : position actuelle des faders du Master
                    Speed = _channelMasterSpeedBar?.ChannelTrackBar.Value ?? 0,
                    Fader = _channelFaderBar?.ChannelTrackBar.Value ?? 1,
                    Key = Guid.NewGuid(),
                    GroupId = Group.Id
                };
                insertAnimationInGroupPanel(animation);
                Animations.Add(animation);
                _animationRepository.InsertAnimation(animation);
                _editedAnimation = animation;
                RefreshShortcuts();
                StatusNotifier.Show($"Animation {animation.Name} créée : {steps.Count} pas ({describeTiming(animation.Speed, animation.Fader)}) · clic pour la lancer");
            }
            else if (Animations.Contains(target))
            {
                target.Scenes.AddRange(steps);
                _animationRepository.UpdateAnimation(target, $"Ajouter {steps.Count} pas à l'animation {target.Name} (« {Group.Name} »)");
                _editedAnimation = target;
                StatusNotifier.Show($"Animation {target.Name} : {steps.Count} pas ajouté(s), {target.Scenes.Count} au total");
            }
            (_owner ?? this).LedGroupTabControl.SelectedIndex = 2;
            refreshAnimationEditor();
        }

        public void CancelAnimationCapture()
        {
            if (!IsCapturingAnimation) return;
            endCapture();
            StatusNotifier.Show($"{Group.Name} : enregistrement de l'animation annulé");
        }

        public void RemoveLastCaptureStep()
        {
            if (!IsCapturingAnimation || _captureScenes.Count == 0) return;
            _captureScenes.RemoveAt(_captureScenes.Count - 1);
            refreshCaptureVisuals();
        }

        private void endCapture()
        {
            _captureScenes = null;
            _captureTarget = null;
            refreshCaptureVisuals();
        }

        private IEnumerable<HSceneButton> allSceneButtons()
        {
            return SceneTabControl.TabPages.Cast<TabPage>()
                .SelectMany(x => x.Controls.OfType<FlowLayoutPanel>())
                .SelectMany(x => x.Controls.OfType<HSceneButton>());
        }

        private void refreshCaptureVisuals()
        {
            if (_capturePanel == null) return;
            var capturing = IsCapturingAnimation;
            foreach (var button in allSceneButtons())
            {
                if (!capturing)
                {
                    button.StepText = null;
                    continue;
                }
                var steps = new List<int>();
                for (int i = 0; i < _captureScenes.Count; i++)
                {
                    if (_captureScenes[i] == button.Scene) steps.Add(i + 1);
                }
                button.StepText = steps.Count == 0 ? null : string.Join(",", steps);
            }

            _capturePanel.Visible = capturing;
            SceneLabel.Visible = !capturing;
            if (capturing)
            {
                _captureLabel.Text = $"● REC\n{_captureScenes.Count} pas";
            }
            updateAddAnimationButton();
            _sceneHost.PerformLayout();
            // Bordure du groupe en rouge pendant l'enregistrement (OnPaint)
            Invalidate();
        }

        private void layoutCapturePanel()
        {
            if (_capturePanel == null) return;
            var width = Math.Max(40, SceneTabControl.Left - 4);
            setBounds(_capturePanel, 2, SceneTabControl.Top, width, Math.Max(90, SceneTabControl.Height));
            setBounds(_captureLabel, 0, 0, width, 32);
            setBounds(_captureValidateButton, 0, 34, width, HStepChip.ChipHeight);
            setBounds(_captureCancelButton, 0, 34 + HStepChip.ChipHeight + 4, width, HStepChip.ChipHeight);
        }

        #endregion

        #region Éditeur (onglet « Liste des animations »)

        private void refreshAnimationEditor()
        {
            if (_stepsPanel == null) return;
            if (_editedAnimation != null && !Animations.Contains(_editedAnimation)) _editedAnimation = null;

            var animation = _editedAnimation;
            var hasAnimation = animation != null;
            var movement = animation?.Movement;
            _stepsLabel.Visible = hasAnimation;
            _stepsPanel.Visible = hasAnimation && movement == null;
            _movementLabel.Visible = movement != null;
            _addStepsButton.Visible = hasAnimation;
            // Mouvement généré : sa forme au lieu des pas, « Régler » au lieu de « + Pas »
            setLabelText(_stepsLabel, movement != null ? "Forme :" : "Pas :");
            var stepsButtonText = movement != null ? "Régler" : "+ Pas";
            if (_addStepsButton.Text != stepsButtonText) _addStepsButton.Text = stepsButtonText;
            if (movement != null)
            {
                _movementLabel.Text = MovementGenerator.Describe(movement, withSpread: true);
                Hints.Set(_movementLabel, "Mouvement généré · clic ou « Régler » : forme, amplitude, centre, vitesse");
            }
            Hints.Set(_addStepsButton, movement != null
                ? "Régler ce mouvement : forme, amplitude, centre, vitesse"
                : "Ajouter des pas à la fin de cette animation\n(cliquez ensuite les scènes dans l'ordre)");
            rebuildStepChips();

            var modified = hasAnimation && animation == _currentAnimation && isLiveModified;
            // Synchro tempo : le rythme entendu (tempo) peut être gardé comme vitesse par défaut
            var tempoDiffers = hasAnimation && animation == _currentAnimation && isAnimationActive && animationFollowsTempo
                && (tempoSpeed(out _) != animation.Speed || _liveFader != animation.Fader);
            _liveRowShown = modified || tempoDiffers;
            _liveModified = modified;
            _liveInfoLabel.Visible = modified || tempoDiffers;
            _resetLiveButton.Visible = modified;
            _saveDefaultButton.Visible = modified || tempoDiffers;

            if (hasAnimation)
            {
                var state = animation != _currentAnimation ? "" : _isAnimationPaused ? " · en pause" : _isPlayAnimation ? " · en lecture" : "";
                _animationInfoLabel.Text = movement != null
                    ? $"Mouvement {animation.Name}{state} · défaut : 1 tour = {describeCycle(animation)}"
                    : $"Animation {animation.Name} · {animation.Scenes.Count} pas{state} · " +
                      $"défaut : {describeDefault(animation.Speed, animation.Fader)}";
                if (movement != null)
                {
                    var points = MovementGenerator.Normalize(movement).Points;
                    _liveInfoLabel.Text = tempoDiffers
                        ? $"Au tempo : 1 tour = {points} temps ({points * Tempo.StepMs / 1000.0:0.0} s)"
                        : modified ? $"En direct : 1 tour = {points * speedToInterval(_liveSpeed) / 1000.0:0.0} s" : "";
                }
                else
                {
                    _liveInfoLabel.Text = tempoDiffers
                        ? $"Au tempo : pas {Tempo.StepMs / 1000.0:0.00} s · fondu {LiveOutput.FormatFadeTime(LiveOutput.FadeTimeFromFader(_liveFader))}"
                        : modified ? $"En direct : {describeTiming(_liveSpeed, _liveFader)}" : "";
                }
            }
            else
            {
                _animationInfoLabel.Text = Animations.Count == 0
                    ? "Aucune animation : « + » dans « Liste des scènes », puis cliquez les scènes dans l'ordre"
                    : "Clic sur une animation : la lancer et voir ses pas · Clic droit : options";
            }

            refreshAnimationButtons();
            _animationHost.PerformLayout();
        }

        private void refreshAnimationButtons()
        {
            var modified = isLiveModified;
            foreach (var button in AnimationPanel.Controls.OfType<HAnimationButton>())
            {
                var isCurrent = button.Animation == _currentAnimation;
                button.SetState(isCurrent && _isPlayAnimation, isCurrent && _isAnimationPaused,
                    isCurrent && modified, button.Animation == _editedAnimation);
            }
            updatePlayPauseIcon();
        }

        private void updatePlayPauseIcon()
        {
            var playing = TimerSpeed.Enabled || (_isPlayAnimation && TimerAnimation.Enabled);
            var icon = ThemeManager.Icon(playing ? AppImages.Pause : AppImages.Play);
            if (PlayPauseButton.BackgroundImage != icon) PlayPauseButton.BackgroundImage = icon;
            if (_animationPlayPauseButton == null) return;
            // Onglet des animations : l'icône ne suit que l'animation (pas la lecture auto des scènes)
            var animationIcon = ThemeManager.Icon(_isPlayAnimation && TimerAnimation.Enabled ? AppImages.Pause : AppImages.Play);
            if (_animationPlayPauseButton.BackgroundImage != animationIcon) _animationPlayPauseButton.BackgroundImage = animationIcon;
        }

        /// <summary>
        /// Valeurs par défaut : toujours en secondes (c'est le rythme de l'animation sans synchro),
        /// avec « au tempo » quand la synchro pilote les pas.
        /// </summary>
        private string describeDefault(int speed, int fader)
        {
            var step = $"pas {speedToInterval(speed) / 1000.0:0.00} s" + (animationFollowsTempo ? " (au tempo pendant la synchro)" : "");
            return $"{step} · fondu {LiveOutput.FormatFadeTime(LiveOutput.FadeTimeFromFader(fader))}";
        }

        /// <summary>« pas 0,40 s · fondu 0,20 s » (le pas suit le tempo quand la synchro est active).</summary>
        private string describeTiming(int speed, int fader)
        {
            var step = animationFollowsTempo ? "pas au tempo" : $"pas {speedToInterval(speed) / 1000.0:0.00} s";
            return $"{step} · fondu {LiveOutput.FormatFadeTime(LiveOutput.FadeTimeFromFader(fader))}";
        }

        private void rebuildStepChips()
        {
            var animation = _editedAnimation;
            var signature = animation == null ? ""
                : animation.Key + ":" + string.Join(",", animation.Scenes.Select(x => x.Key + "/" + x.Name));
            if (signature != _chipsSignature)
            {
                _chipsSignature = signature;
                _dragChip = null;
                _stepsPanel.SuspendLayout();
                foreach (var chip in _stepsPanel.Controls.OfType<HStepChip>().ToList())
                {
                    _stepsPanel.Controls.Remove(chip);
                    chip.Dispose();
                }
                // Mouvement généré : pas de pastilles (ses pas sont calculés)
                if (animation != null && animation.Movement == null)
                {
                    for (int i = 0; i < animation.Scenes.Count; i++)
                    {
                        var scene = animation.Scenes[i];
                        var page = pageTextOf(scene);
                        var chip = new HStepChip
                        {
                            Scene = scene,
                            StepIndex = i,
                            Text = page == null ? scene.Name : $"{page}·{scene.Name}"
                        };
                        chip.MouseDown += StepChip_MouseDown;
                        chip.MouseMove += StepChip_MouseMove;
                        chip.MouseUp += StepChip_MouseUp;
                        chip.DragOver += StepChip_DragOver;
                        chip.DragDrop += StepChip_DragDrop;
                        Hints.Set(chip, $"Pas {i + 1} : scène {scene.Name}" + (page != null ? $" de la page {page}" : "") +
                            "\nClic : jouer la scène (arrête l'animation) · Glisser : déplacer · Clic droit : retirer");
                        _stepsPanel.Controls.Add(chip);
                    }
                }
                _stepsPanel.ResumeLayout();
            }
            updateStepHighlight();
        }

        /// <summary>Numéro de la page (onglet 1 à 8) qui contient la scène.</summary>
        private string pageTextOf(Scene scene)
        {
            var page = Group.ScenePages.FirstOrDefault(x => x.Scenes != null && x.Scenes.Contains(scene))
                ?? Group.ScenePages.FirstOrDefault(x => x.Id == scene.ScenePageId);
            if (page == null) return null;
            var tab = SceneTabControl.TabPages.Cast<TabPage>().FirstOrDefault(x => x.Name == page.Name);
            return tab?.Text ?? page.Name;
        }

        private void updateStepHighlight()
        {
            if (_stepsPanel == null) return;
            var current = _editedAnimation != null && _editedAnimation == _currentAnimation && isAnimationActive
                ? _lastAnimationStep : -1;
            foreach (var chip in _stepsPanel.Controls.OfType<HStepChip>())
            {
                chip.IsCurrent = chip.StepIndex == current;
            }
        }

        private void StepChip_MouseDown(object sender, MouseEventArgs e)
        {
            var chip = (HStepChip)sender;
            if (e.Button == MouseButtons.Right)
            {
                // Après l'événement : les pastilles sont recréées (on ne libère pas un contrôle dans son propre clic)
                var index = chip.StepIndex;
                BeginInvoke((Action)(() => removeStep(index)));
            }
            else if (e.Button == MouseButtons.Left)
            {
                _dragChip = chip;
                _dragStart = e.Location;
            }
        }

        private void StepChip_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragChip != sender || (e.Button & MouseButtons.Left) == 0) return;
            var dragSize = SystemInformation.DragSize;
            if (Math.Abs(e.X - _dragStart.X) < dragSize.Width && Math.Abs(e.Y - _dragStart.Y) < dragSize.Height) return;
            var chip = _dragChip;
            _dragChip = null;
            chip.DoDragDrop(chip, DragDropEffects.Move);
        }

        private void StepChip_MouseUp(object sender, MouseEventArgs e)
        {
            // Simple clic (sans glisser) : la scène du pas est jouée, comme un clic sur son bouton
            // (mais sans l'ajouter à un enregistrement en cours)
            if (_dragChip != sender || e.Button != MouseButtons.Left) return;
            _dragChip = null;
            var scene = ((HStepChip)sender).Scene;
            stopRunningOnGroup(scene);
            ChangeSceneChannel(scene);
        }

        private void StepChip_DragOver(object sender, DragEventArgs e)
        {
            var chip = e.Data.GetData(typeof(HStepChip)) as HStepChip;
            e.Effect = chip != null && chip.Parent == _stepsPanel ? DragDropEffects.Move : DragDropEffects.None;
        }

        private void StepChip_DragDrop(object sender, DragEventArgs e)
        {
            var chip = e.Data.GetData(typeof(HStepChip)) as HStepChip;
            if (chip == null || chip.Parent != _stepsPanel || _editedAnimation == null) return;
            // Lâché sur un pas : prend sa place ; dans le vide : à la fin
            var target = sender is HStepChip targetChip ? targetChip.StepIndex : _editedAnimation.Scenes.Count - 1;
            var from = chip.StepIndex;
            BeginInvoke((Action)(() => moveStep(from, target)));
        }

        private void moveStep(int from, int to)
        {
            if (ShowLock.Refuse("réordonner les pas")) return;
            var animation = _editedAnimation;
            if (animation == null || from == to) return;
            if (from < 0 || from >= animation.Scenes.Count || to < 0 || to >= animation.Scenes.Count) return;
            var scene = animation.Scenes[from];
            animation.Scenes.RemoveAt(from);
            animation.Scenes.Insert(to, scene);
            _animationRepository.UpdateAnimation(animation, $"Réordonner les pas de l'animation {animation.Name} (« {Group.Name} »)");
            refreshAnimationEditor();
        }

        private void removeStep(int index)
        {
            if (ShowLock.Refuse("retirer un pas")) return;
            var animation = _editedAnimation;
            if (animation == null || index < 0 || index >= animation.Scenes.Count) return;
            animation.Scenes.RemoveAt(index);
            _animationRepository.UpdateAnimation(animation, $"Retirer le pas {index + 1} de l'animation {animation.Name} (« {Group.Name} »)");
            if (animation == _currentAnimation && animation.Scenes.Count == 0)
            {
                StopAnimation();
                return;
            }
            refreshAnimationEditor();
        }

        /// <summary>
        /// Animations l'une sous l'autre : boutons des animations, pas de l'animation choisie,
        /// puis ses valeurs (défaut et, si modifiées, en direct). Recalculé à chaque mise en page (DPI)
        /// et à chaque redimensionnement du groupe : animations et pas passent sur plusieurs lignes
        /// tant qu'il y a de la place, sinon ils défilent.
        /// </summary>
        private void layoutAnimationTab()
        {
            if (_stepsPanel == null) return;
            const int gap = 4;
            var page = _animationHost;
            var left = AnimationPanel.Left;
            var top = AnimationPanel.Top;
            var labelLeft = AnimationLabel.Left;
            var lineHeight = 18;
            var bottom = page.ClientSize.Height - 6;

            // Lecture / Pause en haut à droite, à la taille de celui des scènes (mis à l'échelle)
            var playSize = PlayPauseButton.Size;
            setBounds(_animationPlayPauseButton, page.ClientSize.Width - playSize.Width - 6, top, playSize.Width, playSize.Height);
            var width = Math.Max(120, _animationPlayPauseButton.Left - gap - left);

            var buttonRow = HMiniButton.ButtonSize + 6;
            var animationRows = flowRows(AnimationPanel.Controls.Cast<Control>(), width);

            if (_editedAnimation == null)
            {
                var info = lineHeight * 2;
                var maxRows = Math.Max(1, (bottom - top - gap - info) / buttonRow);
                var height = Math.Min(animationRows, maxRows) * buttonRow;
                setBounds(AnimationPanel, left, top, width, height);
                setLocation(AnimationLabel, labelLeft, top + (HMiniButton.ButtonSize - AnimationLabel.Height) / 2 + 3);
                setBounds(_animationInfoLabel, labelLeft, top + height + gap, left + width - labelLeft, info);
                return;
            }

            // Ligne « en direct » : texte à côté des boutons, ou au-dessus d'eux s'il n'y tient pas
            var buttonsWidth = _saveDefaultButton.Width + (_liveModified ? gap + _resetLiveButton.Width : 0);
            var liveTextWidth = _liveRowShown ? TextRenderer.MeasureText(_liveInfoLabel.Text ?? "", _liveInfoLabel.Font).Width + 8 : 0;
            var liveOwnLine = _liveRowShown && liveTextWidth > width - buttonsWidth - gap;
            var fixedHeight = gap + lineHeight + gap + HStepChip.ChipHeight + (liveOwnLine ? lineHeight + gap : 0);

            // Pas : autant de lignes que nécessaire, puis animations ; le reste défile
            var stepsWidth = width - _addStepsButton.Width - gap;
            var stepRow = HStepChip.ChipHeight + 3;
            var stepRows = _editedAnimation.Movement != null ? 1 : flowRows(_stepsPanel.Controls.Cast<Control>(), stepsWidth);
            var free = bottom - top - gap - fixedHeight;
            var shownAnimationRows = Math.Max(1, Math.Min(animationRows, (free - stepRow) / buttonRow));
            var shownStepRows = Math.Max(1, Math.Min(stepRows, (free - shownAnimationRows * buttonRow) / stepRow));
            var wrapSteps = shownStepRows > 1 || stepRows == 1;
            if (_stepsPanel.WrapContents != wrapSteps) _stepsPanel.WrapContents = wrapSteps;
            var stepsHeight = shownStepRows * stepRow
                + (!wrapSteps ? SystemInformation.HorizontalScrollBarHeight : 0);

            var animationsHeight = shownAnimationRows * buttonRow;
            setBounds(AnimationPanel, left, top, width, animationsHeight);
            setLocation(AnimationLabel, labelLeft, top + (HMiniButton.ButtonSize - AnimationLabel.Height) / 2 + 3);

            var y = top + animationsHeight + gap;
            setLocation(_stepsLabel, labelLeft, y + (HStepChip.ChipHeight - _stepsLabel.Height) / 2);
            setBounds(_stepsPanel, left, y, stepsWidth, stepsHeight);
            setBounds(_movementLabel, left, y + (HStepChip.ChipHeight - lineHeight) / 2, stepsWidth, lineHeight);
            setBounds(_addStepsButton, left + width - _addStepsButton.Width, y, _addStepsButton.Width, HStepChip.ChipHeight);
            y += stepsHeight + gap;

            setBounds(_animationInfoLabel, left, y, width, lineHeight);
            y += lineHeight + gap;

            if (liveOwnLine)
            {
                setBounds(_liveInfoLabel, left, y, width, lineHeight);
                y += lineHeight + gap;
            }
            var right = left + width;
            right -= _saveDefaultButton.Width;
            setBounds(_saveDefaultButton, right, y, _saveDefaultButton.Width, HStepChip.ChipHeight);
            right -= gap + _resetLiveButton.Width;
            setBounds(_resetLiveButton, right, y, _resetLiveButton.Width, HStepChip.ChipHeight);
            if (!liveOwnLine)
            {
                var labelRight = _liveModified ? right - gap : _saveDefaultButton.Left - gap;
                setBounds(_liveInfoLabel, left, y + (HStepChip.ChipHeight - lineHeight) / 2, Math.Max(40, labelRight - left), lineHeight);
            }
        }

        /// <summary>Nombre de lignes d'un FlowLayoutPanel qui passe à la ligne, pour cette largeur.</summary>
        private static int flowRows(IEnumerable<Control> controls, int width)
        {
            var rows = 1;
            var x = 0;
            foreach (var control in controls)
            {
                var w = control.Width + control.Margin.Horizontal;
                if (x > 0 && x + w > width)
                {
                    rows++;
                    x = 0;
                }
                x += w;
            }
            return rows;
        }

        private static void setLocation(Control control, int x, int y)
        {
            var location = new Point(x, y);
            if (control.Location != location) control.Location = location;
        }

        #endregion

        #region Rechargement (Annuler / Rétablir)

        private Dictionary<Guid, Scene> scenesByKey()
        {
            var scenes = new Dictionary<Guid, Scene>();
            foreach (var page in Group.ScenePages)
            {
                foreach (var scene in page.Scenes ?? new List<Scene>())
                {
                    if (!scenes.ContainsKey(scene.Key)) scenes[scene.Key] = scene;
                }
            }
            return scenes;
        }

        /// <summary>
        /// Les pas des animations pointent sur les scènes des pages (mêmes objets) : une scène
        /// modifiée ou supprimée l'est aussi dans les animations.
        /// </summary>
        private void linkAnimationScenes()
        {
            var scenes = scenesByKey();
            foreach (var animation in Animations)
            {
                animation.Scenes = (animation.Scenes ?? new List<Scene>())
                    .Select(x => scenes.TryGetValue(x.Key, out var scene) ? scene : x)
                    .ToList();
            }
        }

        /// <summary>Scène supprimée du groupe : retirée des animations et de l'enregistrement en cours.</summary>
        private void removeSceneFromAnimations(Scene scene)
        {
            foreach (var animation in Animations)
            {
                animation.Scenes?.RemoveAll(x => x == scene || x.Key == scene.Key);
            }
            _captureScenes?.RemoveAll(x => x == scene);
            if (_currentAnimation != null && _currentAnimation.Scenes.Count == 0)
            {
                StopAnimation();
            }
            refreshCaptureVisuals();
            refreshAnimationEditor();
        }

        private sealed class AnimationState
        {
            public Guid? ActiveKey, EditedKey, CaptureTargetKey;
            public bool WasPaused, Capturing;
            public List<Guid> CaptureKeys;
        }

        private AnimationState saveAnimationState()
        {
            return new AnimationState
            {
                ActiveKey = isAnimationActive ? _currentAnimation.Key : (Guid?)null,
                WasPaused = _isAnimationPaused,
                EditedKey = _editedAnimation?.Key,
                Capturing = IsCapturingAnimation,
                CaptureKeys = _captureScenes?.Select(x => x.Key).ToList(),
                CaptureTargetKey = _captureTarget?.Key
            };
        }

        /// <summary>
        /// Après rechargement : l'animation en cours continue (avec ses valeurs en direct) si elle existe toujours,
        /// l'éditeur et l'enregistrement en cours retrouvent leurs scènes.
        /// </summary>
        private void restoreAnimationState(AnimationState state)
        {
            _chipsSignature = null;
            _editedAnimation = state.EditedKey == null ? null : Animations.FirstOrDefault(x => x.Key == state.EditedKey.Value);

            if (state.Capturing)
            {
                var scenes = scenesByKey();
                _captureTarget = state.CaptureTargetKey == null ? null : Animations.FirstOrDefault(x => x.Key == state.CaptureTargetKey.Value);
                _captureScenes = state.CaptureKeys.Where(scenes.ContainsKey).Select(x => scenes[x]).ToList();
                // L'animation qui recevait les pas n'existe plus
                if (state.CaptureTargetKey != null && _captureTarget == null) _captureScenes = null;
            }

            _currentAnimation = state.ActiveKey == null ? null : Animations.FirstOrDefault(x => x.Key == state.ActiveKey.Value);
            if (_currentAnimation != null && _currentAnimation.Scenes != null && _currentAnimation.Scenes.Count > 0)
            {
                _isAnimationPaused = state.WasPaused;
                _isPlayAnimation = !state.WasPaused;
                if (_isPlayAnimation)
                {
                    applyAnimationTiming();
                    TimerAnimation.Start();
                }
            }
            else
            {
                _currentAnimation = null;
                _isPlayAnimation = false;
                _isAnimationPaused = false;
            }

            refreshCaptureVisuals();
            refreshAnimationEditor();
        }

        #endregion
    }
}
