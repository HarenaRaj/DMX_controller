using HLight.Enums;
using HLight.Forms;
using HLight.Models;
using HLight.Models.Show;
using HLight.Services;
using MetroFramework.Controls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    /// <summary>
    /// Mouvements générés des lyres (cercle, 8, balayages) : « + » d'une liste Lyres → « Mouvement généré… ».
    /// L'animation garde ses réglages (<see cref="Animation.Movement"/>) et ses pas sont calculés
    /// (<see cref="MovementGenerator"/>). Avec « Une liste par lyre », le mouvement est créé dans la liste de
    /// chaque lyre avec la même clé de lien : un lancement commun des lyres les joue ensemble.
    /// </summary>
    public partial class HGroupControl
    {
        private const int DefaultCycleMs = 6400;
        private ContextMenuStrip _addAnimationMenu;
        // Depuis le dernier pas joué : où en est la tête entre deux pas (aperçu calé sur les lyres)
        private readonly Stopwatch _stepClock = new Stopwatch();

        /// <summary>
        /// Où en est le mouvement généré joué par cette liste, en tours depuis le premier pas (0 à 2 en aller-retour) :
        /// la tête glisse vers le pas joué pendant son fondu. Null si aucun mouvement ne joue.
        /// </summary>
        private double? movementTimeline()
        {
            var animation = _currentAnimation;
            if (!isAnimationActive || animation?.Movement == null || animation.Scenes == null || animation.Scenes.Count == 0
                || _lastAnimationStep < 0) return null;
            var points = MovementGenerator.Normalize(animation.Movement).Points;
            var total = animation.Scenes.Count;
            var step = _lastAnimationStep - 1 + Math.Min(1, _stepClock.ElapsedMilliseconds / (double)movementFadeMs());
            step = (step % total + total) % total;
            return step / points;
        }

        /// <summary>Durée d'un pas de l'animation en cours (vitesse ou tempo).</summary>
        private int currentStepMs()
        {
            if (animationFollowsTempo && Tempo.StepMs > 0) return Tempo.StepMs;
            return Math.Max(1, TimerAnimation.Interval);
        }

        /// <summary>Fondu d'un mouvement généré : un peu plus que le pas, la tête glisse sans s'arrêter.</summary>
        private int movementFadeMs() => currentStepMs() + MovementGenerator.ContinuousFadeExtraMs;

        /// <summary>« 6,4 s (16 pas de 0,40 s) ».</summary>
        private string describeCycle(Animation animation)
        {
            var points = MovementGenerator.Normalize(animation.Movement).Points;
            var step = speedToInterval(animation.Speed);
            return $"{points * step / 1000.0:0.0} s ({points} pas de {step / 1000.0:0.00} s)";
        }

        private static void setLabelText(MetroLabel label, string text)
        {
            if (label.Text != text) label.Text = text;
        }

        /// <summary>
        /// « + » d'une liste Lyres : animation pas à pas (choisir les scènes) ou mouvement généré.
        /// Renvoie false hors d'une liste Lyres (le « + » garde son comportement).
        /// </summary>
        private bool showAddAnimationMenu()
        {
            if (_owner == null || IsCapturingAnimation) return false;
            if (_addAnimationMenu == null)
            {
                _addAnimationMenu = new ContextMenuStrip { ShowItemToolTips = true };
                _addAnimationMenu.Items.Add(new ToolStripLabel("Ajouter un mouvement aux lyres") { Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold) });
                _addAnimationMenu.Items.Add(new ToolStripMenuItem("○  Mouvement tout prêt…   (cercle, huit, ballyhoo, éventail, point commun…)", null, (s, e) => createMovement())
                {
                    ToolTipText = "On choisit une forme, sa taille, où elle vise et sa vitesse : l'appli calcule les pas.\nLe plus simple pour commencer."
                });
                _addAnimationMenu.Items.Add(new ToolStripMenuItem("▦  Pas à pas…   (enchaîner des scènes de position déjà enregistrées)", null, (s, e) => startAnimationCapture(null))
                {
                    ToolTipText = "Cliquez ensuite les scènes dans l'ordre voulu, puis « ✓ Valider »"
                });
                _addAnimationMenu.Items.Add(new ToolStripSeparator());
                _addAnimationMenu.Items.Add(new ToolStripMenuItem("⚙  Calibrer les lyres…   (où est « devant », place sur scène)", null, (s, e) => calibrateLyres(null))
                {
                    ToolTipText = "À faire une fois : pour que les formes soient justes et que « Point commun » vise au bon endroit"
                });
                Disposed += (s, e) => _addAnimationMenu.Dispose();
            }
            ThemeManager.Apply(_addAnimationMenu);
            _addAnimationMenu.Show(AddAnimationButton, new System.Drawing.Point(0, AddAnimationButton.Height));
            return true;
        }

        private void createMovement() => openMovementEditor(null);

        private void editMovement(Animation animation) => openMovementEditor(animation);

        /// <summary>
        /// Fenêtre de réglage d'un mouvement (nouveau ou existant), avec aperçu en direct sur les lyres.
        /// Annuler : les lyres reprennent ce qu'elles jouaient.
        /// </summary>
        private void openMovementEditor(Animation existing)
        {
            if (ShowLock.Refuse(existing == null ? "créer un mouvement" : "modifier le mouvement")) return;
            if (_owner == null) return;
            if (LedControls.Count == 0)
            {
                StatusNotifier.Show($"{Group.Name} : ajoutez au moins une lyre au groupe", isError: true);
                return;
            }
            var owner = _owner;
            var lyres = lyreNamesByRank(owner);
            var siblings = owner.shownMovementParts;
            var split = owner.splitMovers && siblings.Count >= 2;

            // Mouvement modifié : le même dans la liste des autres lyres (même lien)
            var linked = new Dictionary<HGroupControl, Animation>();
            if (existing != null)
            {
                linked[this] = existing;
                var link = existing.Movement.Link;
                if (link != Guid.Empty)
                {
                    foreach (var part in siblings.Where(x => x != this))
                    {
                        var animation = part.Animations.FirstOrDefault(x => x.Movement != null && x.Movement.Link == link);
                        if (animation != null) linked[part] = animation;
                    }
                }
            }

            var movement = existing?.Movement?.Clone() ?? new MovementData();
            var cycleMs = existing != null
                ? MovementGenerator.Normalize(existing.Movement).Points * speedToInterval(existing.Speed)
                : DefaultCycleMs;

            // Ce que jouaient les lyres : repris si on annule
            var before = owner._movementParts.ToDictionary(x => x, x => x.isAnimationActive ? x._currentAnimation : null);
            var previewed = new List<HGroupControl>();

            using (var form = new MovementForm(movement, cycleMs, existing?.Name, lyres,
                canApplyToAll: existing == null && split, isNew: existing == null,
                minStepMs: minStepMs, maxStepMs: maxStepMs, lowestElevation: lowestElevation(owner), calibrations: lyreCalibrationsByRank(owner)))
            {
                Func<List<HGroupControl>> targets = () => existing != null
                    ? linked.Keys.ToList()
                    : split && form.ApplyToAllLyres ? siblings : new List<HGroupControl> { this };
                Action preview = () =>
                {
                    if (!form.LivePreview)
                    {
                        stopMovementPreview(previewed);
                        return;
                    }
                    var parts = targets();
                    stopMovementPreview(previewed.Except(parts).ToList());
                    previewed.Clear();
                    previewed.AddRange(parts);
                    foreach (var part in parts) part.previewMovement(form.Movement, form.CycleMs, form.MovementName);
                };
                form.Changed += (s, e) => preview();
                // L'aperçu suit les lyres (en aller-retour, il montre le même sens qu'elles au même moment)
                form.LiveTimeline = () => form.LivePreview ? previewed.Select(x => x.movementTimeline()).FirstOrDefault(x => x != null) : null;
                form.Shown += (s, e) => preview();
                form.CalibrateRequested += (s, e) =>
                {
                    stopMovementPreview(previewed);
                    previewed.Clear();
                    calibrateLyres(form);
                };

                var ok = form.ShowDialog(FindForm()) == DialogResult.OK;
                stopMovementPreview(previewed);
                if (!ok)
                {
                    restorePlaying(before);
                    StatusNotifier.Show($"{Group.Name} : mouvement {(existing == null ? "non créé" : "inchangé")}");
                    return;
                }

                var result = MovementGenerator.Normalize(form.Movement);
                var speed = speedFor(form.CycleMs, result.Points);
                Animation launched;
                var played = new Dictionary<HGroupControl, Animation>();
                using (ShowStore.Current.BeginChange(existing == null
                    ? $"Mouvement {MovementGenerator.ShapeName(result.Shape)} des lyres de « {owner.Group.Name} »"
                    : $"Régler le mouvement {existing.Name} de « {owner.Group.Name} »"))
                {
                    if (existing == null)
                    {
                        result.Link = Guid.NewGuid();
                        launched = null;
                        foreach (var part in targets())
                        {
                            var created = part.addMovementAnimation(result, form.MovementName, speed);
                            played[part] = created;
                            if (part == this) launched = created;
                        }
                    }
                    else
                    {
                        result.Link = existing.Movement.Link;
                        foreach (var pair in linked)
                        {
                            pair.Key.updateMovementAnimation(pair.Value, result, form.MovementName, speed);
                            played[pair.Key] = pair.Value;
                        }
                        launched = existing;
                    }
                }
                if (launched == null) return;
                (_owner ?? this).LedGroupTabControl.SelectedIndex = 2;
                // Lyres liées : un lancement commun ; indépendantes : chaque lyre lance le sien
                if (lyresLinked) LaunchAnimation(launched);
                else foreach (var pair in played) pair.Key.LaunchAnimation(pair.Value);
                var where = played.Count > 1 ? $" dans la liste de {played.Count} lyres" : "";
                StatusNotifier.Show($"Mouvement {launched.Name} {(existing == null ? "créé" : "réglé")}{where} · " +
                    $"{MovementGenerator.Describe(result, lyres.Count > 1)} · 1 tour = {result.Points * speedToInterval(speed) / 1000.0:0.0} s");
            }
            FocusManager.ClearFocus(this);
        }

        /// <summary>Nouvelle animation « mouvement généré » à la fin de la liste de cette partie.</summary>
        /// <summary>
        /// Mouvement de clé <paramref name="key"/> dans cette liste : créé s'il n'y est pas, sinon remis à jour
        /// (versions moyenne et rapide des ambiances, qui ont leur copie élargie du mouvement).
        /// </summary>
        public void EnsureMovementAnimation(Guid key, MovementData movement, string name, int speed)
        {
            var existing = Animations.FirstOrDefault(x => x.Key == key);
            if (existing != null)
            {
                if (existing.Movement == null || !existing.Movement.SameAs(movement) || existing.Name != name)
                {
                    updateMovementAnimation(existing, movement, name, existing.Speed);
                }
                return;
            }
            var editing = _editedAnimation;
            addMovementAnimation(movement, name, speed, key, fader: 1);
            // Ajouté en arrière-plan : l'éditeur garde l'animation qu'il montrait
            _editedAnimation = editing;
            refreshAnimationEditor();
        }

        private Animation addMovementAnimation(MovementData movement, string name, int speed, Guid? key = null, int? fader = null)
        {
            var index = Animations.Count == 0 ? 1 : Animations.Max(x => x.Order) + 1;
            var animation = new Animation
            {
                Name = name,
                Order = index,
                Movement = movement.Clone(),
                Speed = speed,
                Fader = fader ?? _channelFaderBar?.ChannelTrackBar.Value ?? 1,
                Key = key ?? Guid.NewGuid(),
                GroupId = Group.Id
            };
            _animationRepository.InsertAnimation(animation);
            animation.Scenes = _animationRepository.BuildMovementScenes(Group.Id, animation.Movement);
            insertAnimationInGroupPanel(animation);
            Animations.Add(animation);
            _editedAnimation = animation;
            RefreshShortcuts();
            refreshAnimationEditor();
            return animation;
        }

        private void updateMovementAnimation(Animation animation, MovementData movement, string name, int speed)
        {
            animation.Movement = movement.Clone();
            animation.Name = name;
            animation.Speed = speed;
            animation.Scenes = _animationRepository.BuildMovementScenes(Group.Id, animation.Movement);
            _animationRepository.UpdateAnimation(animation, $"Régler le mouvement {name} (« {Group.Name} »)");
            foreach (var button in AnimationPanel.Controls.OfType<HAnimationButton>().Where(x => x.Animation == animation))
            {
                button.Name = name;
                button.Text = name;
            }
            _chipsSignature = null;
            RefreshShortcuts();
            refreshAnimationEditor();
        }

        /// <summary>Aperçu en direct : le mouvement en réglage tourne sur les lyres de cette partie (rien n'est enregistré).</summary>
        private void previewMovement(MovementData movement, int cycleMs, string name)
        {
            var m = MovementGenerator.Normalize(movement);
            // Même endroit du tour : l'aperçu ne repart pas au début à chaque réglage
            var progress = _currentAnimation?.Movement != null && _currentAnimation.Scenes.Count > 0 && _lastAnimationStep >= 0
                ? (_lastAnimationStep + 1) / (double)_currentAnimation.Scenes.Count
                : 0;
            var preview = new Animation
            {
                Key = Guid.NewGuid(),
                Name = name,
                Movement = m,
                Speed = speedFor(cycleMs, m.Points),
                Fader = 1,
                GroupId = Group.Id,
                Scenes = _animationRepository.BuildMovementScenes(Group.Id, m)
            };
            var steps = Math.Max(1, preview.Scenes.Count);
            PlayAnimation(preview, (int)Math.Round(progress * steps) % steps);
        }

        private static void stopMovementPreview(List<HGroupControl> parts)
        {
            foreach (var part in parts)
            {
                // Seulement un aperçu (une animation de la liste lancée entre-temps continue)
                if (part._currentAnimation != null && !part.Animations.Contains(part._currentAnimation)) part.StopAnimation();
            }
        }

        /// <summary>Annuler : chaque lyre reprend l'animation qu'elle jouait (depuis son début).</summary>
        private static void restorePlaying(Dictionary<HGroupControl, Animation> before)
        {
            var launched = new HashSet<HGroupControl>();
            foreach (var pair in before)
            {
                var part = pair.Key;
                var animation = pair.Value;
                if (animation == null || part.IsDisposed || launched.Contains(part) || !part.Animations.Contains(animation)) continue;
                part.LaunchAnimation(animation);
                // Lyres liées : un seul lancement les relance toutes
                foreach (var lyre in part.linkedLyres) launched.Add(lyre);
            }
        }

        // --- Calibration des lyres ---

        /// <summary>
        /// Fenêtre « Calibrer les lyres » pour toutes les lyres du groupe, positions de test envoyées en direct.
        /// Enregistrer : les mouvements générés de tous les groupes sont recalculés. Depuis la fenêtre d'un
        /// mouvement (<paramref name="movementForm"/>), son aperçu repart ensuite ; sinon, les lyres reprennent ce qu'elles jouaient.
        /// </summary>
        private void calibrateLyres(MovementForm movementForm)
        {
            if (ShowLock.Refuse("calibrer les lyres")) return;
            var owner = _owner ?? this;
            var document = ShowStore.Current.Document;
            var ownerData = document.Groups.FirstOrDefault(x => x.Key == owner.Group.Key);
            if (ownerData == null) return;
            var lyres = MovementGenerator.Lyres(document, ownerData, out _)
                .GroupBy(x => x.Rank)
                .OrderBy(x => x.Key)
                .Select(x => new LyreCalibrationForm.Lyre
                {
                    Name = string.Join(" / ", x.Select(l => l.Name).Distinct()),
                    LedKeys = x.Select(l => l.LedKey).ToList(),
                    Calibration = x.First().Calibration
                })
                .ToList();
            if (lyres.Count == 0)
            {
                StatusNotifier.Show($"{owner.Group.Name} : aucune lyre à calibrer", isError: true);
                return;
            }

            // Les lyres prennent les positions de test : ce qu'elles jouaient s'arrête le temps du réglage
            var before = owner._movementParts.ToDictionary(x => x, x => x.isAnimationActive ? x._currentAnimation : null);
            foreach (var part in owner._movementParts) part.StopAnimation();

            using (var form = new LyreCalibrationForm(lyres))
            {
                form.PoseRequested += (keys, calibration, azimuth, elevation) => owner.applyTestPose(keys, calibration, azimuth, elevation);
                var ok = form.ShowDialog((IWin32Window)movementForm ?? FindForm()) == DialogResult.OK;
                if (ok)
                {
                    using (ShowStore.Current.BeginChange($"Calibration des lyres de « {owner.Group.Name} »"))
                    {
                        foreach (var lyre in form.Result)
                        {
                            foreach (var key in lyre.LedKeys)
                            {
                                var led = document.Leds.FirstOrDefault(x => x.Key == key);
                                if (led == null || (led.Calibration != null && led.Calibration.SameAs(lyre.Calibration))) continue;
                                led.Calibration = lyre.Calibration.Clone();
                                ShowStore.Current.MarkChanged($"Calibration de la lyre {led.Name}");
                            }
                        }
                    }
                    // Une lyre peut être dans plusieurs groupes : tous leurs mouvements sont recalculés
                    foreach (var group in (_groupControls ?? new List<HGroupControl>()).Concat(new[] { owner }).Distinct())
                    {
                        foreach (var part in group.Parts) part.regenerateMovements();
                    }
                    StatusNotifier.Show($"Calibration enregistrée pour {lyres.Count} lyre(s) · mouvements recalculés");
                }
            }

            if (movementForm != null) movementForm.CalibrationChanged(lowestElevation(owner), lyreCalibrationsByRank(owner));
            else restorePlaying(before);
        }

        /// <summary>Position de test de la calibration : Pan / Tilt de ces LED tout de suite.</summary>
        private void applyTestPose(IReadOnlyList<Guid> keys, LyreCalibrationData calibration, double azimuth, double elevation)
        {
            LyreKinematics.PoseDmx(calibration, azimuth, elevation, out var pan, out var tilt);
            var values = new Dictionary<ChannelType, int>
            {
                { ChannelType.Pan, pan >> 8 },
                { ChannelType.PanFine, pan & 0xFF },
                { ChannelType.Tilt, tilt >> 8 },
                { ChannelType.TiltFine, tilt & 0xFF }
            };
            foreach (var ledControl in Parts.SelectMany(x => x.LedControls).Concat(LedControls).Distinct().Where(x => keys.Contains(x.Led.Key)))
            {
                foreach (var channel in ledControl.Led.Channels)
                {
                    if (values.TryGetValue(channel.Type, out var value)) channel.Value = value;
                }
            }
        }

        /// <summary>
        /// Lyres déplacées sur scène (visualiseur) : les mouvements générés de tous les groupes sont recalculés
        /// (« Point commun » vise depuis la place de chaque lyre).
        /// </summary>
        public static void RegenerateAllMovements(IEnumerable<HGroupControl> groups)
        {
            foreach (var group in groups.Where(x => x != null && !x.IsDisposed))
            {
                foreach (var part in group.Parts) part.regenerateMovements();
            }
        }

        /// <summary>Pas des mouvements générés recalculés (calibration changée), l'animation en cours continue.</summary>
        private void regenerateMovements()
        {
            if (Animations == null || Group == null) return;
            foreach (var animation in Animations.Where(x => x.Movement != null))
            {
                animation.Scenes = _animationRepository.BuildMovementScenes(Group.Id, animation.Movement);
            }
            _chipsSignature = null;
            refreshAnimationEditor();
        }

        /// <summary>Plus basse hauteur atteinte par les lyres du groupe (aperçu : zone hachurée en dessous).</summary>
        private static double lowestElevation(HGroupControl owner)
        {
            var document = ShowStore.Current.Document;
            var group = document.Groups.FirstOrDefault(x => x.Key == owner.Group.Key);
            if (group == null) return -45;
            var lyres = MovementGenerator.Lyres(document, group, out _);
            return lyres.Count == 0 ? -45 : lyres.Max(x => LyreKinematics.LowestElevation(x.Calibration));
        }

        /// <summary>Noms des lyres du groupe, de gauche à droite (rang du mouvement).</summary>
        /// <summary>Calibration (et position sur scène) des lyres du groupe, de gauche à droite (rang du mouvement).</summary>
        private static List<LyreCalibrationData> lyreCalibrationsByRank(HGroupControl owner)
        {
            var document = ShowStore.Current.Document;
            var group = document.Groups.FirstOrDefault(x => x.Key == owner.Group.Key);
            if (group == null) return new List<LyreCalibrationData>();
            return MovementGenerator.Lyres(document, group, out _)
                .GroupBy(x => x.Rank)
                .OrderBy(x => x.Key)
                .Select(x => x.First().Calibration)
                .ToList();
        }

        private static List<string> lyreNamesByRank(HGroupControl owner)
        {
            var document = ShowStore.Current.Document;
            var group = document.Groups.FirstOrDefault(x => x.Key == owner.Group.Key);
            if (group == null) return new List<string>();
            return MovementGenerator.Lyres(document, group, out _)
                .GroupBy(x => x.Rank)
                .OrderBy(x => x.Key)
                .Select(x => string.Join(" / ", x.Select(l => l.Name).Distinct()))
                .ToList();
        }

        private int minStepMs => _channelMasterSpeedBar?.ChannelTrackBar.Minimum ?? 100;

        private int maxStepMs => _channelMasterSpeedBar?.ChannelTrackBar.Maximum ?? 5000;

        /// <summary>Position du fader Vitesse qui donne un tour de <paramref name="cycleMs"/> en <paramref name="points"/> pas.</summary>
        private int speedFor(int cycleMs, int points)
        {
            var step = Math.Max(minStepMs, Math.Min(maxStepMs, (int)Math.Round(cycleMs / (double)Math.Max(1, points))));
            // Sans fader Vitesse, la vitesse est la durée du pas (speedToInterval)
            if (_channelMasterSpeedBar == null) return step;
            // speedToInterval : |speed − max − min| (en haut du fader = plus rapide)
            return minStepMs + maxStepMs - step;
        }
    }
}
