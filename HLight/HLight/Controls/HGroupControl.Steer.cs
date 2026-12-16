using HLight.Models;
using HLight.Models.Show;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Controls
{
    /// <summary>
    /// Pavé « Position » sur des lyres qui jouent un mouvement généré : glisser déplace le centre du mouvement
    /// (cercle, huit…) en direct, sans rouvrir sa fenêtre. Les pas sont recalculés à chaque déplacement et la
    /// lyre continue du même endroit du tour ; le pavé relâché, le réglage est enregistré (une étape d'annulation).
    /// </summary>
    public partial class HGroupControl
    {
        /// <summary>Mouvement généré joué par une lyre : sa partie, son animation, le rang de la lyre et sa calibration.</summary>
        public sealed class PlayingMovement
        {
            public HGroupControl Part;
            public Animation Animation;
            public int Rank, Count;
            public LyreCalibrationData Calibration;
            public MovementData Movement => Animation.Movement;
        }

        // Mouvements déplacés pendant le glisser, enregistrés au relâcher
        private static readonly Dictionary<Animation, HGroupControl> _steered = new Dictionary<Animation, HGroupControl>();
        private static bool _focusNoticeShown;

        /// <summary>Mouvement généré que joue (ou tient en pause) cette lyre en ce moment, sinon null.</summary>
        public static PlayingMovement PlayingMovementOf(IEnumerable<HGroupControl> groups, HLedControl ledControl)
        {
            if (groups == null || ledControl == null) return null;
            var document = ShowStore.Current.Document;
            foreach (var part in groups.SelectMany(x => x.Parts).Distinct())
            {
                var animation = part._currentAnimation;
                if (!part.isAnimationActive || animation?.Movement == null || !part.Animations.Contains(animation)) continue;
                if (!part.LedControls.Contains(ledControl)) continue;
                var data = document.Groups.FirstOrDefault(x => x.Key == part.Group.Key);
                if (data == null) continue;
                var lyre = MovementGenerator.Lyres(document, data, out var count).FirstOrDefault(x => x.LedKey == ledControl.Led.Key);
                if (lyre == null) continue;
                return new PlayingMovement { Part = part, Animation = animation, Rank = lyre.Rank, Count = count, Calibration = lyre.Calibration };
            }
            return null;
        }

        /// <summary>
        /// Point du pavé choisi (Pan / Tilt de la lyre) pour des lyres sélectionnées : celles qui jouent un mouvement
        /// généré le déplacent (le même dans la liste des autres lyres). Renvoie ces lyres : le pavé ne change pas
        /// leur Pan / Tilt directement (le pas suivant les remettrait sur le mouvement).
        /// </summary>
        public static HashSet<HLedControl> SteerMovements(IEnumerable<HGroupControl> groups, IEnumerable<HLedControl> ledControls,
            double padPan, double padTilt)
        {
            var steered = new HashSet<HLedControl>();
            var done = new HashSet<Animation>();
            foreach (var ledControl in ledControls)
            {
                var playing = PlayingMovementOf(groups, ledControl);
                if (playing == null) continue;
                steered.Add(ledControl);
                if (!done.Add(playing.Animation)) continue;
                if (playing.Movement.Focus)
                {
                    // Point commun : un point de la scène, pas une direction
                    if (!_focusNoticeShown) StatusNotifier.Show($"Mouvement {playing.Animation.Name} : « Point commun » se déplace dans sa fenêtre (clic droit → Régler)");
                    _focusNoticeShown = true;
                    continue;
                }

                LyreKinematics.PadAim(playing.Calibration, padPan, padTilt, out var azimuth, out var elevation);
                var movement = playing.Movement.Clone();
                MovementGenerator.SetAimFor(movement, playing.Rank, playing.Count, azimuth, elevation);
                if (Math.Abs(movement.Azimuth - playing.Movement.Azimuth) < 0.05 && Math.Abs(movement.Elevation - playing.Movement.Elevation) < 0.05) continue;

                foreach (var pair in linkedMovements(playing.Part, playing.Animation))
                {
                    done.Add(pair.Value);
                    pair.Key.moveMovement(pair.Value, movement.Azimuth, movement.Elevation);
                    _steered[pair.Value] = pair.Key;
                }
            }
            return steered;
        }

        /// <summary>Pavé relâché : les mouvements déplacés sont enregistrés dans le show (une seule étape d'annulation).</summary>
        public static void CommitSteeredMovements()
        {
            _focusNoticeShown = false;
            if (_steered.Count == 0) return;
            var steered = _steered.Where(x => !x.Value.IsDisposed && x.Value.Animations.Contains(x.Key)).ToList();
            _steered.Clear();
            if (steered.Count == 0) return;
            if (ShowLock.IsLocked)
            {
                // Commande live : le mouvement reste déplacé, le show enregistré ne change pas
                var moved = steered[0].Key.Movement;
                StatusNotifier.Show($"Mouvement {steered[0].Key.Name} : vise {MovementGenerator.AimText(moved.Azimuth, moved.Elevation)} (en direct, show verrouillé : pas enregistré)");
                return;
            }

            var first = steered[0].Key;
            using (ShowStore.Current.BeginChange($"Déplacer le mouvement {first.Name}"))
            {
                foreach (var pair in steered)
                {
                    pair.Value._animationRepository.UpdateAnimation(pair.Key, $"Déplacer le mouvement {pair.Key.Name} (« {pair.Value.Group.Name} »)");
                    pair.Value._chipsSignature = null;
                    pair.Value.refreshAnimationEditor();
                }
            }
            var m = first.Movement;
            StatusNotifier.Show($"Mouvement {first.Name} : vise {MovementGenerator.AimText(m.Azimuth, m.Elevation)}");
        }

        /// <summary>Le mouvement de cette partie et le même (même lien) dans la liste des autres lyres du groupe.</summary>
        private static Dictionary<HGroupControl, Animation> linkedMovements(HGroupControl part, Animation animation)
        {
            var result = new Dictionary<HGroupControl, Animation> { [part] = animation };
            var link = animation.Movement.Link;
            if (part._owner == null || link == Guid.Empty) return result;
            foreach (var sibling in part._owner._movementParts.Where(x => x != part))
            {
                var linked = sibling.Animations.FirstOrDefault(x => x.Movement != null && x.Movement.Link == link);
                if (linked != null) result[sibling] = linked;
            }
            return result;
        }

        /// <summary>
        /// Nouvelle direction visée : pas recalculés, la lyre continue du même endroit du tour (le pas suivant
        /// part déjà vers le nouveau centre ; en pause, elle y va tout de suite).
        /// </summary>
        private void moveMovement(Animation animation, double azimuth, double elevation)
        {
            animation.Movement.Azimuth = azimuth;
            animation.Movement.Elevation = elevation;
            var before = animation.Scenes?.Count ?? 0;
            animation.Scenes = _animationRepository.BuildMovementScenes(Group.Id, animation.Movement);
            var after = animation.Scenes.Count;
            if (_currentAnimation != animation || after == 0) return;

            // Aller-retour gagné ou perdu (le cercle passe par la verticale) : même avancement dans le tour
            if (before != after && before > 0)
            {
                int rescale(int step) => step < 0 ? step : (int)Math.Round(step * (double)after / before) % after;
                _iAutoAnimation = rescale(_iAutoAnimation);
                _lastAnimationStep = rescale(_lastAnimationStep);
            }
            if (_isAnimationPaused && _lastAnimationStep >= 0 && _lastAnimationStep < after)
            {
                ChangeSceneChannel(animation.Scenes[_lastAnimationStep]);
            }
        }
    }
}
