using HLight.Enums;
using HLight.Models;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Groupe avec « Une liste par lyre » : mode de lecture des animations des lyres
    /// (<see cref="LyreAnimationMode"/>). Hors du mode « Indépendantes », lancer une animation dans
    /// une liste de lyre lance l'animation du même numéro sur toutes les lyres, avec la vitesse et
    /// le fondu de celle qui a été lancée ; chaque lyre est décalée d'une fraction de pas (vague,
    /// alternance). Le décalage est gardé quand les animations suivent le tempo tapé.
    /// </summary>
    public partial class HGroupControl
    {
        // Lyre liée : la lyre meneuse dont elle reprend chaque pas, son décalage en fraction de pas,
        // et la minuterie de ce pas décalé (avec le pas à montrer)
        private HGroupControl _followLead;
        private double _stepOffset;
        private Timer _offsetStepTimer;
        private int _pendingLeadStep = -1;

        /// <summary>Mode du groupe (seulement avec « Une liste par lyre »).</summary>
        private LyreAnimationMode lyreMode
        {
            get
            {
                var owner = _owner ?? this;
                return owner.splitMovers ? owner.Group?.LyreMode ?? LyreAnimationMode.Independent : LyreAnimationMode.Independent;
            }
        }

        /// <summary>
        /// Lyre liée aux autres : mode autre que « Indépendantes ». Ses animations, sa vitesse, son fondu,
        /// son tempo et sa pause sont alors ceux de toutes les lyres du groupe.
        /// </summary>
        private bool lyresLinked => _owner != null && _owner.lyreMode != LyreAnimationMode.Independent
            && _owner.shownMovementParts.Count >= 2 && _owner.shownMovementParts.Contains(this);

        /// <summary>Lyres liées à celle-ci (elle comprise), ou elle seule.</summary>
        private List<HGroupControl> linkedLyres => lyresLinked ? _owner.shownMovementParts : new List<HGroupControl> { this };

        /// <summary>
        /// Lance une animation (clic, touche, Play) depuis le pas 1 : seule, ou sur toutes les lyres
        /// selon le mode du groupe.
        /// </summary>
        public void LaunchAnimation(Animation animation)
        {
            if (!lyresLinked)
            {
                _owner?.cancelLyreLaunches();
                PlayAnimation(animation);
                return;
            }
            _owner.launchOnLyres(this, animation, 0, animation.Speed, animation.Fader, followsTempo: false, announce: true);
        }

        /// <summary>
        /// Lance l'animation de <paramref name="source"/> (même numéro) sur toutes les lyres, au pas
        /// <paramref name="startStep"/>, avec les mêmes vitesse, fondu et tempo. Une lyre meneuse compte
        /// les pas ; les autres reprennent chacun de ses pas après leur décalage (mode) : elles ne peuvent
        /// pas se décaler d'un pas entier.
        /// </summary>
        private void launchOnLyres(HGroupControl source, Animation animation, int startStep, int speed, int fader, bool followsTempo, bool announce)
        {
            cancelLyreLaunches();
            var parts = shownMovementParts;
            var mode = lyreMode;
            var index = source.Animations.IndexOf(animation);
            var targets = parts
                .Select((part, i) => new
                {
                    Part = part,
                    Animation = part == source ? animation : matchingAnimation(part, animation, index),
                    Offset = mode.Offset(i, parts.Count)
                })
                .Where(x => x.Animation != null && x.Animation.Scenes != null && x.Animation.Scenes.Count > 0)
                .ToList();
            if (targets.Count == 0)
            {
                source.PlayAnimation(animation);
                return;
            }
            // Meneuse : la première sans décalage ; les décalages des autres comptés depuis elle
            var lead = targets.OrderBy(x => x.Offset).First();
            foreach (var target in targets.Where(x => x != lead))
            {
                var offset = target.Offset - lead.Offset;
                if (offset < 0) offset += 1;
                target.Part.playLyreAnimation(target.Animation, startStep, speed, fader, followsTempo, offset, lead.Part);
            }
            // La meneuse en dernier : son 1er pas part tout de suite vers les autres
            lead.Part.playLyreAnimation(lead.Animation, startStep, speed, fader, followsTempo, 0, null);
            // Les faders du Master montrent la partie active
            var active = ActivePart;
            if (IsSelected && active.isAnimationActive) active.syncMasterFaders();
            if (announce) StatusNotifier.Show($"{Group.Name} : animation {animation.Name} sur {targets.Count} lyre(s) · {mode.Name().ToLowerInvariant()}");
        }

        /// <summary>
        /// Animation d'une autre lyre qui va avec <paramref name="animation"/> : le même mouvement généré
        /// (même lien), sinon celle du même numéro.
        /// </summary>
        private static Animation matchingAnimation(HGroupControl part, Animation animation, int index)
        {
            var link = animation.Movement?.Link ?? Guid.Empty;
            if (link != Guid.Empty)
            {
                var linked = part.Animations.FirstOrDefault(x => x.Movement != null && x.Movement.Link == link);
                if (linked != null) return linked;
            }
            return index >= 0 && index < part.Animations.Count ? part.Animations[index] : null;
        }

        /// <summary>
        /// Animation d'une lyre dans un lancement commun : pas, vitesse, fondu et tempo communs. Avec
        /// <paramref name="lead"/>, ses pas sont ceux de la meneuse, <paramref name="offset"/> pas plus tard
        /// (elle garde son mouvement actuel jusque-là).
        /// </summary>
        private void playLyreAnimation(Animation animation, int startStep, int speed, int fader, bool followsTempo, double offset, HGroupControl lead)
        {
            PlayAnimation(animation, startStep, showFirstStep: false);
            if (_currentAnimation != animation) return;
            _followLead = lead;
            _stepOffset = offset;
            _followsTempo = followsTempo;
            _liveSpeed = speed;
            _liveFader = fader;
            applyAnimationTiming();
            if (isMasterTarget) syncMasterFaders();
            if (lead == null) TimerAnimation_Tick(null, EventArgs.Empty);
            refreshAnimationEditor();
        }

        /// <summary>
        /// Lyre qui reprend les pas d'une meneuse. Meneuse arrêtée ou mode « Indépendantes » : la lyre
        /// reprend son propre rythme.
        /// </summary>
        private bool followingLyreLead()
        {
            if (_followLead == null) return false;
            if (!_followLead.IsDisposed && _followLead._isPlayAnimation && _followLead._owner == _owner && lyresLinked) return true;
            _followLead = null;
            _stepOffset = 0;
            return false;
        }

        /// <summary>Meneuse : son pas <see cref="_lastAnimationStep"/> part vers les lyres qui la suivent, décalé.</summary>
        private void leadLyreFollowers()
        {
            if (_owner == null || _lastAnimationStep < 0) return;
            var stepMs = animationFollowsTempo && Tempo.StepMs > 0 ? Tempo.StepMs : TimerAnimation.Interval;
            foreach (var part in _owner._movementParts)
            {
                if (part == this || part._followLead != this || !part._isPlayAnimation) continue;
                part.followLeadStep(_lastAnimationStep, (int)Math.Round(part._stepOffset * stepMs));
            }
        }

        /// <summary>Montre le pas <paramref name="step"/> de la meneuse, tout de suite ou <paramref name="delay"/> ms plus tard.</summary>
        private void followLeadStep(int step, int delay)
        {
            _offsetStepTimer?.Stop();
            _pendingLeadStep = -1;
            if (delay <= 0)
            {
                showAnimationStep(step);
                return;
            }
            if (_offsetStepTimer == null)
            {
                _offsetStepTimer = new Timer();
                _offsetStepTimer.Tick += (s, e) =>
                {
                    _offsetStepTimer.Stop();
                    var pending = _pendingLeadStep;
                    _pendingLeadStep = -1;
                    if (!IsDisposed && _isPlayAnimation && pending >= 0 && !LiveOutput.AnimationsFrozen) showAnimationStep(pending);
                };
                Disposed += (s, e) => _offsetStepTimer.Dispose();
            }
            _pendingLeadStep = step;
            _offsetStepTimer.Interval = delay;
            _offsetStepTimer.Start();
        }

        /// <summary>Montre le pas <paramref name="step"/> de l'animation en cours (pas de la meneuse).</summary>
        private void showAnimationStep(int step)
        {
            if (_currentAnimation?.Scenes == null || _currentAnimation.Scenes.Count == 0) return;
            _iAutoAnimation = step % _currentAnimation.Scenes.Count;
            showNextAnimationStep();
        }

        /// <summary>Annule les pas décalés en attente des lyres du groupe.</summary>
        private void cancelLyreLaunches()
        {
            foreach (var part in _movementParts)
            {
                part._offsetStepTimer?.Stop();
                part._pendingLeadStep = -1;
            }
        }

        /// <summary>Arrêt d'une lyre liée : toutes les lyres liées s'arrêtent.</summary>
        private void stopLinkedAnimations()
        {
            if (!lyresLinked)
            {
                StopAnimation();
                return;
            }
            _owner.cancelLyreLaunches();
            foreach (var lyre in linkedLyres.Where(x => x.isAnimationActive)) lyre.StopAnimation();
        }

        // Groupe : recalage des lyres liées après un réglage (fader glissé : une seule fois, à la fin)
        private Timer _lyreResyncTimer;
        private HGroupControl _lyreResyncSource;

        /// <summary>
        /// Relance les lyres liées sur l'animation de <paramref name="source"/>, au pas où elle en est, avec
        /// ses vitesse, fondu et tempo : même rythme pour toutes, décalages du mode rétablis.
        /// </summary>
        private void resyncLyres(HGroupControl source)
        {
            if (source == null || source.IsDisposed || !source.lyresLinked || !source._isPlayAnimation || source._currentAnimation == null) return;
            // Pas montré par les lyres : celui de la meneuse
            var shown = source.followingLyreLead() ? source._followLead : source;
            var step = Math.Max(0, shown._lastAnimationStep);
            launchOnLyres(source, source._currentAnimation, step, source._liveSpeed, source._liveFader, source._followsTempo, announce: false);
        }

        /// <summary>Recalage différé (150 ms) : un fader glissé ne relance les lyres qu'une fois relâché.</summary>
        private void scheduleLyreResync(HGroupControl source)
        {
            if (_owner != null)
            {
                _owner.scheduleLyreResync(source);
                return;
            }
            _lyreResyncSource = source;
            if (_lyreResyncTimer == null)
            {
                _lyreResyncTimer = new Timer { Interval = 150 };
                _lyreResyncTimer.Tick += (s, e) =>
                {
                    _lyreResyncTimer.Stop();
                    if (!IsDisposed) resyncLyres(_lyreResyncSource);
                };
                Disposed += (s, e) => _lyreResyncTimer.Dispose();
            }
            _lyreResyncTimer.Stop();
            _lyreResyncTimer.Start();
        }

        /// <summary>Lyre liée en lecture qui sert de référence : la partie active, sinon la première qui joue.</summary>
        private HGroupControl playingLyreReference()
        {
            var parts = shownMovementParts;
            if (_activeMovement != null && parts.Contains(_activeMovement) && _activeMovement._isPlayAnimation) return _activeMovement;
            if (_lastMovement != null && parts.Contains(_lastMovement) && _lastMovement._isPlayAnimation) return _lastMovement;
            return parts.FirstOrDefault(x => x._isPlayAnimation && x._currentAnimation != null);
        }

        /// <summary>Lecture / Pause d'une lyre liée : toutes les lyres en pause, ou toutes reprises ensemble.</summary>
        private void toggleLinkedPause()
        {
            var lyres = linkedLyres;
            if (_isPlayAnimation)
            {
                _owner.cancelLyreLaunches();
                foreach (var lyre in lyres.Where(x => x._isPlayAnimation)) lyre.toggleAnimationPause();
                return;
            }
            toggleAnimationPause();
            _owner.resyncLyres(this);
        }

        /// <summary>Fondu réglé sur une lyre liée : le même pour toutes (sans toucher à leur rythme).</summary>
        private void shareLinkedFade()
        {
            foreach (var lyre in linkedLyres.Where(x => x != this && x.isAnimationActive))
            {
                lyre._liveFader = _liveFader;
                lyre.applyAnimationFade();
                lyre.refreshAnimationEditor();
            }
        }

        /// <summary>Pas au tempo : la lyre qui suit une meneuse attend le pas de celle-ci.</summary>
        private void tempoAnimationStep()
        {
            if (followingLyreLead()) return;
            TimerAnimation_Tick(null, EventArgs.Empty);
        }

        // Groupe : « Lecture des lyres : … ▾ » sur le trait au-dessus des listes de lyres (onglet Animations)
        private Label _lyreModeLabel;
        private ContextMenuStrip _lyreModeMenu;

        /// <summary>
        /// Place le sélecteur du mode, centré sur le trait au-dessus de la 1re liste de lyre
        /// (<paramref name="separatorTop"/> &lt; 0 : caché). Visible avec « Une liste par lyre » et deux lyres.
        /// </summary>
        private void placeLyreModeLabel(int separatorTop, int width)
        {
            if (_owner != null) return;
            var shown = separatorTop >= 0 && splitMovers && shownMovementParts.Count >= 2;
            if (!shown)
            {
                if (_lyreModeLabel != null) _lyreModeLabel.Visible = false;
                return;
            }
            if (_lyreModeLabel == null)
            {
                _lyreModeLabel = new Label
                {
                    AutoSize = true,
                    Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    Padding = new Padding(4, 1, 4, 1)
                };
                _lyreModeLabel.Click += (s, e) => showLyreModeMenu();
                AnimationTabPage.Controls.Add(_lyreModeLabel);
            }
            updateLyreModeLabel();
            var location = new System.Drawing.Point(Math.Max(0, width - _lyreModeLabel.Width - PartSeparatorGap - 4),
                separatorTop - _lyreModeLabel.Height / 2);
            if (_lyreModeLabel.Location != location) _lyreModeLabel.Location = location;
            _lyreModeLabel.Visible = true;
            _lyreModeLabel.BringToFront();
        }

        private void updateLyreModeLabel()
        {
            if (_lyreModeLabel == null) return;
            var mode = lyreMode;
            _lyreModeLabel.Text = $"Lecture des lyres : {mode.Name()} ▾";
            // Fond de l'onglet (transparent) : masque le trait sous le texte, suit la sélection du groupe
            _lyreModeLabel.BackColor = System.Drawing.Color.Transparent;
            _lyreModeLabel.ForeColor = mode == LyreAnimationMode.Independent ? ThemeManager.Palette.MutedText : ThemeManager.Accent;
            Hints.Set(_lyreModeLabel, $"{mode.Name()} : {mode.Description()}\nCliquer pour changer : indépendantes, ensemble, en cascade, alternée");
        }

        private void showLyreModeMenu()
        {
            if (_lyreModeMenu == null) _lyreModeMenu = new ContextMenuStrip();
            _lyreModeMenu.Items.Clear();
            var current = lyreMode;
            foreach (var mode in LyreAnimationModes.All)
            {
                var value = mode;
                var item = new ToolStripMenuItem(mode.Name()) { Checked = mode == current, ToolTipText = mode.Description() };
                item.Click += (s, e) => setLyreMode(value);
                _lyreModeMenu.Items.Add(item);
            }
            ThemeManager.Apply(_lyreModeMenu);
            _lyreModeMenu.Show(_lyreModeLabel, new System.Drawing.Point(0, _lyreModeLabel.Height));
        }

        private void setLyreMode(LyreAnimationMode mode)
        {
            if (changeLyreMode(mode, persist: true)) StatusNotifier.Show($"{Group.Name} : animations des lyres {mode.Name().ToLowerInvariant()}");
        }

        /// <summary>
        /// Change le mode des lyres et l'applique tout de suite aux animations en cours. Sans
        /// <paramref name="persist"/> (rappel d'une animation globale), la configuration du groupe enregistrée
        /// dans le show ne change pas.
        /// </summary>
        private bool changeLyreMode(LyreAnimationMode mode, bool persist)
        {
            if (_owner != null || Group == null || Group.LyreMode == mode) return false;
            cancelLyreLaunches();
            var reference = playingLyreReference();
            // Verrouillé : le mode change en direct, sans être enregistré dans le show
            if (persist && !ShowLock.IsLocked) _groupRepository.SetLyreMode(Group.Key, mode);
            Group.LyreMode = mode;
            foreach (var part in _movementParts) part.refreshLyreModeHints();
            if (mode == LyreAnimationMode.Independent)
            {
                // Chaque lyre continue seule, sans décalage
                foreach (var part in _movementParts)
                {
                    part._followLead = null;
                    part._stepOffset = 0;
                }
            }
            else
            {
                // Tout de suite : l'animation en cours passe sur toutes les lyres avec le nouveau mode
                resyncLyres(reference);
            }
            updateLyreModeLabel();
            AnimationTabPage.PerformLayout();
            return true;
        }

        /// <summary>Sous-menu « Animations des lyres » (option « Une liste par lyre » et au moins deux lyres).</summary>
        private ToolStripMenuItem createLyreModeMenuItem()
        {
            var owner = _owner ?? this;
            if (!owner.splitMovers || owner.shownMovementParts.Count < 2) return null;
            var current = owner.lyreMode;
            var menu = new ToolStripMenuItem($"Animations des lyres : {current.Name()}");
            foreach (var mode in LyreAnimationModes.All)
            {
                var value = mode;
                var item = new ToolStripMenuItem(mode.Name())
                {
                    Checked = mode == current,
                    ToolTipText = mode.Description()
                };
                item.Click += (s, e) => owner.setLyreMode(value);
                menu.DropDownItems.Add(item);
            }
            return menu;
        }

        /// <summary>Info-bulle des animations d'une lyre : rappelle le mode du groupe.</summary>
        private void refreshLyreModeHints()
        {
            if (_owner == null) return;
            var mode = _owner.lyreMode;
            if (mode == LyreAnimationMode.Independent) return;
            Hints.Set(AnimationLabel, $"Animations des mouvements de {lyreNames}\n" +
                $"Mode {mode.Name()} : {mode.Description().ToLowerInvariant()}");
        }
    }
}
