using HLight.Enums;
using HLight.Models;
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
    /// Un groupe qui contient des lyres a plusieurs parties, chacune avec ses scènes, ses animations,
    /// sa lecture, sa vitesse et son fondu :
    /// - Couleurs : le groupe lui-même, qui ne pilote plus Pan / Tilt / Zoom ;
    /// - Lyres : un HGroupControl caché par partie (groupe lié dans le show, voir MovementGroups),
    ///   dont les listes de scènes et d'animations s'affichent sous celles des couleurs. Une seule
    ///   partie pour toutes les lyres, ou une par lyre avec l'option « Une liste par lyre ».
    /// Le contenu de chaque onglet est dans un panneau (hôte) : celui des parties Lyres est placé
    /// dans les onglets du groupe. Un clic dans une partie la rend active : faders Vitesse / Fondu
    /// du Master, tempo et touches Q…M (la dernière partie Lyres cliquée).
    /// </summary>
    public partial class HGroupControl
    {
        private const int PartSeparatorGap = 6;

        private Panel _sceneHost, _animationHost;
        // Partie Lyres : traits au-dessus de ses listes, dans les onglets du groupe
        private Panel _sceneSeparator, _animationSeparator;
        private HGroupControl _owner;
        private readonly List<HGroupControl> _movementParts = new List<HGroupControl>();
        // Partie Lyres active (null : Couleurs) ; dernière partie Lyres cliquée (touches Q…M)
        private HGroupControl _activeMovement, _lastMovement;
        private bool _partsShown;
        private int _shownPartCount;
        private string _sceneLabelText, _animationLabelText;
        private ContextMenuStrip _addSceneMenu;

        /// <summary>Partie Lyres d'un groupe (pas affichée elle-même).</summary>
        public bool IsMovementPart => _owner != null;

        /// <summary>Parties Lyres affichées (avec au moins une lyre).</summary>
        private List<HGroupControl> shownMovementParts => _partsShown
            ? _movementParts.Where(x => x.LedControls.Count > 0).ToList()
            : new List<HGroupControl>();

        /// <summary>Partie visée par les faders Master et les touches des scènes et animations.</summary>
        public HGroupControl ActivePart => _partsShown && _activeMovement != null ? _activeMovement : this;

        /// <summary>Le groupe et ses parties Lyres.</summary>
        public IEnumerable<HGroupControl> Parts
        {
            get
            {
                yield return this;
                foreach (var part in _movementParts) yield return part;
            }
        }

        private GroupChannels groupChannels => _owner != null ? GroupChannels.Movements : GroupChannels.Colors;

        private bool includes(ChannelType type) => groupChannels.Includes(type);

        /// <summary>Les faders Vitesse / Fondu du Master règlent l'animation de cette partie.</summary>
        private bool isMasterTarget => _owner != null
            ? _owner.IsSelected && _owner.ActivePart == this
            : IsSelected && ActivePart == this;

        /// <summary>Le groupe affiche ses parties : A…P pour les Couleurs, Q…M pour une partie Lyres.</summary>
        public bool HasLyreKeys => _owner == null && _partsShown;

        /// <summary>Partie Lyres des touches Q…M : la dernière cliquée (sinon la première), null sans lyre.</summary>
        public HGroupControl LyrePart
        {
            get
            {
                var shown = shownMovementParts;
                if (shown.Count == 0) return null;
                return shown.Contains(_lastMovement) ? _lastMovement : shown[0];
            }
        }

        /// <summary>Option « Une liste par lyre » du groupe.</summary>
        private bool splitMovers => (_owner ?? this).Group?.SplitMovers == true;

        /// <summary>L'onglet Animations est affiché : les touches lancent les animations des parties.</summary>
        public bool ShowsAnimationTab => (_owner ?? this).LedGroupTabControl.SelectedTab == (_owner ?? this).AnimationTabPage;

        /// <summary>Touches des scènes de cette partie.</summary>
        private Keys[] sceneKeys => _owner != null ? KeyboardShortcuts.LyreKeys : KeyboardShortcuts.ColorKeys;

        /// <summary>Touches des animations : rangée de la partie si le groupe a des lyres, sinon Q…M.</summary>
        private Keys[] animationKeys => _owner != null ? KeyboardShortcuts.LyreKeys
            : _partsShown ? KeyboardShortcuts.ColorKeys : KeyboardShortcuts.AnimationKeys;

        /// <summary>Touches affichées : Couleurs, et la partie Lyres des touches Q…M.</summary>
        private bool showsKeys => _owner == null || (_owner._partsShown && _owner.LyrePart == this);

        /// <summary>Touche du clavier sur une partie : elle devient active (Master, tempo).</summary>
        public void ActivatePart(HGroupControl part)
        {
            setActivePart(_movementParts.Contains(part) ? part : null);
        }

        /// <summary>Nom court d'une partie : « Couleurs », « Lyres », ou la lyre (option « Une liste par lyre »).</summary>
        private string partTitle
        {
            get
            {
                if (_owner == null) return "Couleurs";
                if (!_owner.splitMovers) return "Lyres";
                var names = LedControls.Select(x => x.Led.Name).Distinct().ToList();
                if (names.Count == 1 && names[0].Length <= 12) return names[0];
                return $"Lyre {_owner._movementParts.IndexOf(this) + 1}";
            }
        }

        /// <summary>Noms complets des lyres de la partie (info-bulles, messages).</summary>
        private string lyreNames => string.Join(" / ", LedControls.Select(x => x.Led.Name).Distinct());

        /// <summary>À appeler juste après InitializeComponent : contenu des onglets dans des hôtes.</summary>
        private void setupParts()
        {
            _sceneHost = moveIntoHost(SceneTabPage);
            _animationHost = moveIntoHost(AnimationTabPage);
            _sceneLabelText = SceneLabel.Text;
            _animationLabelText = AnimationLabel.Text;
            SceneTabPage.Layout += (s, e) => layoutParts(SceneTabPage, _sceneHost, x => x._sceneHost, x => x._sceneSeparator);
            AnimationTabPage.Layout += (s, e) => layoutParts(AnimationTabPage, _animationHost, x => x._animationHost, x => x._animationSeparator);

            // « + » : scène des couleurs ou d'une partie Lyres, et option « Une liste par lyre »
            _addSceneMenu = new ContextMenuStrip();
            _addSceneMenu.Opening += (s, e) => buildAddSceneMenu();
        }

        private void buildAddSceneMenu()
        {
            _addSceneMenu.Items.Clear();
            _addSceneMenu.Items.Add("Scène couleurs", null, (s, e) => addScene());
            foreach (var part in shownMovementParts)
            {
                var target = part;
                var item = _addSceneMenu.Items.Add(splitMovers ? $"Scène mouvements · {part.partTitle}" : "Scène mouvements (lyres)",
                    null, (s, e) => target.addScene());
                item.ToolTipText = part.lyreNames;
            }
            var split = createSplitMenuItem();
            if (split != null)
            {
                _addSceneMenu.Items.Add(new ToolStripSeparator());
                _addSceneMenu.Items.Add(split);
                var modes = createLyreModeMenuItem();
                if (modes != null) _addSceneMenu.Items.Add(modes);
            }
            ThemeManager.Apply(_addSceneMenu);
        }

        /// <summary>Entrée « Une liste par lyre » (cochée si active), null si le groupe a moins de deux lyres.</summary>
        private ToolStripMenuItem createSplitMenuItem()
        {
            var owner = _owner ?? this;
            var lyreCount = owner.lyreCount();
            if (lyreCount < 2 && !owner.splitMovers) return null;
            var item = new ToolStripMenuItem("Une liste par lyre")
            {
                Checked = owner.splitMovers,
                ToolTipText = owner.splitMovers
                    ? "Décocher : une seule liste pilote toutes les lyres du groupe ensemble"
                    : "Chaque lyre du groupe a sa propre liste : scènes, animations, vitesse, lecture\n(les scènes et animations actuelles sont copiées pour chaque lyre)"
            };
            item.Click += (s, e) => owner.setSplitMovers(!owner.splitMovers);
            return item;
        }

        /// <summary>Nombre de lyres du groupe (LED à la même adresse et du même modèle : une seule).</summary>
        private int lyreCount()
        {
            return LedControls
                .Where(x => x.Led?.Channels != null && x.Led.Channels.Any(c => c.Type == ChannelType.Pan || c.Type == ChannelType.Tilt))
                .Select(x => $"{x.Led.StoreLedId}:{x.Led.UniverseId}:{x.Led.ChannelBegin}")
                .Distinct()
                .Count();
        }

        private void setSplitMovers(bool split)
        {
            if (ShowLock.Refuse("changer « une liste par lyre »")) return;
            if (_owner != null || Group == null) return;
            if (!split)
            {
                // Les parties des autres lyres partent avec leurs scènes et animations
                var lost = _movementParts.Skip(1).ToList();
                var scenes = lost.Sum(x => x.Group.ScenePages?.Sum(p => p.Scenes?.Count ?? 0) ?? 0);
                var animations = lost.Sum(x => x.Animations?.Count ?? 0);
                if ((scenes > 0 || animations > 0) && !UserPrompts.ConfirmDelete(FindForm(),
                    $"Une seule liste pour toutes les lyres de « {Group.Name} » ?\n" +
                    $"La liste de {_movementParts.FirstOrDefault()?.partTitle ?? "la première lyre"} est gardée pour toutes les lyres ; " +
                    $"celles des autres lyres sont supprimées ({scenes} scène(s), {animations} animation(s)).")) return;
            }
            cancelLyreLaunches();
            foreach (var part in _movementParts)
            {
                part.EndAllFlashes();
                part.StopAnimation();
                part.PauseAutoScene();
            }
            _groupRepository.SetSplitMovers(Group.Key, split);
            Group.SplitMovers = split;
            syncMovementPart();
            StatusNotifier.Show(split
                ? $"{Group.Name} : une liste par lyre ({_movementParts.Count})"
                : $"{Group.Name} : une seule liste pour toutes les lyres");
        }

        private static Panel moveIntoHost(Control page)
        {
            var host = new Panel
            {
                BackColor = Color.Transparent,
                Margin = Padding.Empty,
                Bounds = new Rectangle(Point.Empty, page.ClientSize)
            };
            // Les barres de défilement internes de l'onglet Metro restent à l'onglet
            var controls = page.Controls.Cast<Control>().Where(x => !(x is MetroScrollBar)).ToList();
            page.SuspendLayout();
            foreach (var control in controls)
            {
                host.Controls.Add(control);
            }
            page.Controls.Add(host);
            page.ResumeLayout(false);
            return host;
        }

        private static Panel createSeparator(Control page)
        {
            var separator = new Panel { Height = 1, Visible = false, BackColor = ThemeManager.Palette.Border };
            page.Controls.Add(separator);
            return separator;
        }

        /// <summary>Couleurs en haut, puis chaque partie Lyres, séparées d'un trait, à hauteurs égales.</summary>
        private void layoutParts(Control page, Panel own, Func<HGroupControl, Panel> hostOf, Func<HGroupControl, Panel> separatorOf)
        {
            var size = page.ClientSize;
            var parts = shownMovementParts;
            if (parts.Count == 0)
            {
                setBounds(own, 0, 0, size.Width, size.Height);
                if (page == AnimationTabPage) placeLyreModeLabel(-1, size.Width);
                return;
            }
            var section = (size.Height - parts.Count * 3) / (parts.Count + 1);
            setBounds(own, 0, 0, size.Width, section - 1);
            var top = section;
            foreach (var part in parts)
            {
                setBounds(separatorOf(part), PartSeparatorGap, top, size.Width - 2 * PartSeparatorGap, 1);
                var height = part == parts[parts.Count - 1] ? size.Height - top - 2 : section;
                setBounds(hostOf(part), 0, top + 2, size.Width, height);
                top += section + 3;
            }
            // Onglet Animations : mode de lecture des lyres, sur le trait au-dessus de leurs listes
            if (page == AnimationTabPage) placeLyreModeLabel(section, size.Width);
        }

        #region Création et mise à jour des parties Lyres

        /// <summary>Crée, recharge ou retire les parties Lyres selon le show (après chaque chargement du contenu).</summary>
        private void syncMovementPart()
        {
            if (_owner != null || _groupRepository == null || Group == null) return;
            var groups = _groupRepository.GetMovementGroups(Group.Key);
            var parts = new List<HGroupControl>();
            foreach (var group in groups)
            {
                var keys = new HashSet<Guid>(_groupRepository.GetLedInGroup(group.Key).Select(x => x.Key));
                var leds = LedControls.Where(x => keys.Contains(x.Led.Key)).ToList();
                var part = _movementParts.FirstOrDefault(x => x.Group.Key == group.Key);
                if (part == null)
                {
                    part = createMovementPart(group, leds);
                }
                else
                {
                    part.ReloadContent(group, leds);
                }
                parts.Add(part);
            }
            foreach (var part in _movementParts.Except(parts).ToList())
            {
                removeMovementPart(part);
            }
            _movementParts.Clear();
            _movementParts.AddRange(parts);
            if (!_movementParts.Contains(_activeMovement)) _activeMovement = null;
            if (!_movementParts.Contains(_lastMovement)) _lastMovement = null;
            updatePartsVisibility();
        }

        private HGroupControl createMovementPart(Group group, List<HLedControl> leds)
        {
            var part = new HGroupControl(group, leds, _groupControls, _channelMasterSpeedBar, _channelFaderBar)
            {
                Visible = false
            };
            part._owner = this;
            part.GroupCommandPanel = _groupCommandPanel;
            part.SelectedLedControls = SelectedLedControls;
            part.TimerSpeed.Interval = TimerSpeed.Interval;

            // Le contrôle reste dans le groupe (mise à l'échelle, thème, BeginInvoke), caché ;
            // ses listes s'affichent dans les onglets du groupe, sous un trait
            Controls.Add(part);
            part._sceneSeparator = createSeparator(SceneTabPage);
            part._animationSeparator = createSeparator(AnimationTabPage);
            part._sceneHost.Visible = false;
            part._animationHost.Visible = false;
            SceneTabPage.Controls.Add(part._sceneHost);
            AnimationTabPage.Controls.Add(part._animationHost);
            matchMovementScale(part);
            part.RefreshShortcuts();
            part.ApplyTheme();
            return part;
        }

        /// <summary>
        /// Partie Lyres créée après l'affichage du groupe (lyre ajoutée, option changée) : WinForms a déjà
        /// mis le groupe à l'échelle de la police, pas ses listes ; elles prennent la même échelle.
        /// </summary>
        private void matchMovementScale(HGroupControl part = null)
        {
            var parts = part != null ? new List<HGroupControl> { part } : _movementParts;
            var reference = PlayPauseButton.Size;
            var scaled = false;
            foreach (var p in parts)
            {
                var current = p.PlayPauseButton.Size;
                if (current.Width <= 0 || current.Height <= 0) continue;
                var factor = new SizeF(reference.Width / (float)current.Width, reference.Height / (float)current.Height);
                if (Math.Abs(factor.Width - 1) < 0.02f && Math.Abs(factor.Height - 1) < 0.02f) continue;
                p._sceneHost.Scale(factor);
                p._animationHost.Scale(factor);
                scaled = true;
            }
            if (!scaled) return;
            SceneTabPage.PerformLayout();
            AnimationTabPage.PerformLayout();
        }

        private void removeMovementPart(HGroupControl part)
        {
            if (_activeMovement == part) _activeMovement = null;
            if (_lastMovement == part) _lastMovement = null;
            part.EndAllFlashes();
            part.StopAnimation();
            part.PauseAutoScene();
            foreach (var control in new Control[] { part._sceneHost, part._animationHost, part._sceneSeparator, part._animationSeparator })
            {
                if (control == null) continue;
                control.Parent?.Controls.Remove(control);
                control.Dispose();
            }
            Controls.Remove(part);
            part.Dispose();
        }

        /// <summary>Les parties Lyres ne s'affichent que si le groupe contient des lyres.</summary>
        private void updatePartsVisibility()
        {
            var shown = _movementParts.Any(x => x.LedControls.Count > 0);
            var visible = shown ? _movementParts.Where(x => x.LedControls.Count > 0).ToList() : new List<HGroupControl>();
            foreach (var part in _movementParts)
            {
                var partShown = visible.Contains(part);
                part._sceneHost.Visible = partShown;
                part._animationHost.Visible = partShown;
                part._sceneSeparator.Visible = partShown;
                part._animationSeparator.Visible = partShown;
            }
            var countChanged = visible.Count != _shownPartCount;
            if (shown != _partsShown || countChanged)
            {
                _partsShown = shown;
                _shownPartCount = visible.Count;
                if (!shown) _activeMovement = null;
                targetActiveTempo();
                // Une liste de plus par partie Lyres : le groupe grandit (s'il a sa taille par défaut)
                applyGroupSize();
            }
            RefreshShortcuts();
            updatePartLabels();
            SceneTabPage.PerformLayout();
            AnimationTabPage.PerformLayout();
        }

        /// <summary>« Couleurs : » / « Lyres : » (ou le nom de chaque lyre), la partie active en gras.</summary>
        private void updatePartLabels()
        {
            setPartLabels(_partsShown ? "Couleurs :" : null, ActivePart == this);
            foreach (var part in _movementParts)
            {
                part.setPartLabels(part.partTitle + " :", _partsShown && _activeMovement == part);
                part.refreshLyreModeHints();
            }
            // Les pages de scènes de toutes les listes s'alignent sur le libellé le plus large
            _sceneHost.PerformLayout();
            foreach (var part in _movementParts) part._sceneHost.PerformLayout();
        }

        private void setPartLabels(string text, bool active)
        {
            var weight = active && text != null ? MetroLabelWeight.Bold : MetroLabelWeight.Light;
            setLabel(SceneLabel, text ?? _sceneLabelText, weight);
            setLabel(AnimationLabel, text ?? _animationLabelText, weight);
            _sceneHost.PerformLayout();
            var who = _owner == null ? null : _owner.splitMovers ? $" de {lyreNames}" : " des lyres";
            Hints.Set(SceneLabel, text == null ? null : _owner != null
                ? $"Scènes des mouvements{who} (Pan, Tilt, vitesse moteurs, Zoom)\nCliquez dans cette partie : touches Q…M et faders Master pour elle"
                : "Scènes des couleurs (les lyres ne bougent pas)\nCliquez dans cette partie : touches et faders Master pour elle");
            Hints.Set(AnimationLabel, text == null ? null : _owner != null
                ? $"Animations des mouvements{who} : leur propre vitesse et fondu par défaut"
                : "Animations des couleurs : leur propre vitesse et fondu par défaut");
        }

        /// <summary>Bord droit des libellés de scènes : toutes les listes commencent au même endroit.</summary>
        private int sceneLabelsRight
        {
            get
            {
                var owner = _owner ?? this;
                var right = owner.SceneLabel.Right;
                foreach (var part in owner.shownMovementParts) right = Math.Max(right, part.SceneLabel.Right);
                return right;
            }
        }

        /// <summary>MetroLabel ne recalcule sa largeur qu'au changement de texte (pas de la graisse).</summary>
        private static void setLabel(MetroLabel label, string text, MetroLabelWeight weight)
        {
            if (label.Text == text && label.FontWeight == weight) return;
            label.FontWeight = weight;
            // Texte changé deux fois : largeur recalculée avec la nouvelle graisse
            label.Text = text + " ";
            label.Text = text;
        }

        /// <summary>Le groupe a été renommé : les parties Lyres reprennent leur nom du show.</summary>
        private void refreshMovementPartNames()
        {
            foreach (var part in _movementParts)
            {
                var name = _groupRepository.GetName(part.Group.Key);
                if (name != null) part.Group.Name = name;
            }
        }

        #endregion

        #region Partie active

        /// <summary>Partie cliquée (le groupe pour les Couleurs), null ailleurs (en-tête, LED).</summary>
        private HGroupControl partAt(Control control)
        {
            for (var c = control; c != null && c != this; c = c.Parent)
            {
                foreach (var part in _movementParts)
                {
                    if (c == part._sceneHost || c == part._animationHost) return part;
                }
                if (c == _sceneHost || c == _animationHost) return this;
            }
            return null;
        }

        /// <summary>Partie active : une partie Lyres, ou null pour les Couleurs.</summary>
        private void setActivePart(HGroupControl movement)
        {
            if (!_partsShown || !_movementParts.Contains(movement)) movement = null;
            if (movement != null) _lastMovement = movement;
            if (movement == _activeMovement)
            {
                RefreshShortcuts();
                return;
            }
            _activeMovement = movement;
            updatePartLabels();
            RefreshShortcuts();
            // Les faders du Master montrent l'animation de la partie active
            var active = ActivePart;
            if (IsSelected && active.isAnimationActive) active.syncMasterFaders();
            targetActiveTempo();
        }

        #endregion

        /// <summary>Fondu des canaux de la partie seulement (l'autre partie garde le sien).</summary>
        private void setGroupFadeTime(HLedControl ledControl, int fadeTimeMs)
        {
            if (groupChannels == GroupChannels.Movements) ledControl.MoveFadeTimeMs = fadeTimeMs;
            else ledControl.FadeTimeMs = fadeTimeMs;
        }
    }
}
