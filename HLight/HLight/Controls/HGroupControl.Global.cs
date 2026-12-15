using HLight.Enums;
using HLight.Models;
using HLight.Models.Show;
using HLight.Repositories;
using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Controls
{
    /// <summary>
    /// Animations globales : état du groupe enregistré dans un bouton (animation de chaque partie avec sa
    /// vitesse, son fondu et le suivi du tempo, mode des lyres, sinon couleurs / positions fixes) et rappelé
    /// d'un clic. Le rappel se voit en direct dans les listes d'animations du groupe.
    /// </summary>
    public partial class HGroupControl
    {
        /// <summary>État actuel du groupe et de ses parties Lyres.</summary>
        public GlobalGroupData CaptureGlobalState()
        {
            var data = new GlobalGroupData
            {
                GroupKey = Group.Key,
                LyreMode = splitMovers && Group.LyreMode != LyreAnimationMode.Independent ? Group.LyreMode.ToString() : null
            };
            foreach (var part in Parts) data.Parts.Add(part.captureGlobalPart());
            return data;
        }

        private GlobalPartData captureGlobalPart()
        {
            var data = new GlobalPartData { PartKey = Group.Key };
            if (_currentAnimation != null && (_isPlayAnimation || _isAnimationPaused))
            {
                data.AnimationKey = _currentAnimation.Key;
                data.Speed = _liveSpeed;
                data.Fader = _liveFader;
                data.FollowsTempo = globalFollowsTempo;
                return data;
            }
            // Sans animation : couleurs (ou position des lyres) affichées en ce moment
            data.Leds = LedControls.Select(x => new SceneLedData
            {
                LedKey = x.Led.Key,
                Channels = x.Led.Channels.Where(c => includes(c.Type)).Select(c => new ChannelValueData
                {
                    Number = c.ChannelNumber,
                    Type = c.Type.ToString(),
                    Value = c.Value
                }).ToList()
            }).ToList();
            return data;
        }

        /// <summary>
        /// Rappelle l'état enregistré (<paramref name="data"/> null : groupe absent de l'animation globale,
        /// éteint). Chaque partie reprend son animation depuis le pas 1 avec sa vitesse, son fondu et le suivi
        /// du tempo ; une partie sans animation reprend ses couleurs fixes en fondu.
        /// </summary>
        public void ApplyGlobalState(GlobalGroupData data)
        {
            if (_owner != null) return;
            EndAllFlashes();
            // Les effets (chenillard, arc-en-ciel...) ne font pas partie de l'animation globale
            LiveEffects.Stop(LedControls);
            cancelLyreLaunches();
            _lyreResyncTimer?.Stop();
            // Mode des lyres de ce moment-là (sans changer la configuration du groupe enregistrée)
            if (splitMovers) changeLyreMode(LyreAnimationModes.Parse(data?.LyreMode), persist: false);

            // Lyres liées : un seul lancement commun (même vitesse, même tempo, décalages du mode)
            var linkedStarted = false;
            foreach (var part in shownMovementParts.Where(x => x.lyresLinked))
            {
                var state = stateOf(data, part);
                var animation = part.animationOf(state);
                if (animation == null) continue;
                launchOnLyres(part, animation, 0, state.Speed, state.Fader, state.FollowsTempo && part.Tempo.IsDriving, announce: false);
                linkedStarted = true;
                break;
            }

            foreach (var part in Parts.ToList())
            {
                if (linkedStarted && part.lyresLinked) continue;
                var state = stateOf(data, part);
                var animation = part.animationOf(state);
                if (animation != null)
                {
                    part.playLyreAnimation(animation, 0, state.Speed, state.Fader, state.FollowsTempo && part.Tempo.IsDriving, 0, null);
                }
                else
                {
                    part.showGlobalStill(state?.Leds);
                }
            }
            var active = ActivePart;
            if (IsSelected && active.isAnimationActive) active.syncMasterFaders();
        }

        /// <summary>
        /// Suivi du tempo gardé dans l'ambiance. Sans tempo en cours, l'animation va au fader Vitesse ;
        /// elle suivra le tempo que l'ambiance recevra plus tard.
        /// </summary>
        private bool globalFollowsTempo => Tempo.IsDriving ? _followsTempo : true;

        /// <summary>
        /// Tempo donné à l'ambiance active qui n'en avait pas : les animations de cette horloge le suivent
        /// (sauf une lyre indépendante dont ce n'est pas le tempo).
        /// </summary>
        public void FollowGlobalTempo(TempoClock clock)
        {
            if (_owner != null) return;
            foreach (var part in Parts)
            {
                if (part.Tempo != clock || !part.isAnimationActive || part._followsTempo || part.otherIndependentLyreTargeted) continue;
                part._followsTempo = true;
                part.refreshAnimationEditor();
            }
            var active = ActivePart;
            if (IsSelected && active.isAnimationActive) active.syncMasterFaders();
        }

        /// <summary>Tempo de l'ambiance active enregistré : le suivi du tempo de ses animations aussi.</summary>
        public void UpdateGlobalFollow(GlobalGroupData data)
        {
            if (_owner != null || data == null) return;
            foreach (var part in Parts)
            {
                var state = stateOf(data, part);
                if (state?.AnimationKey == null || !part.isAnimationActive || part._currentAnimation.Key != state.AnimationKey.Value) continue;
                state.FollowsTempo = part.globalFollowsTempo;
            }
        }

        private static GlobalPartData stateOf(GlobalGroupData data, HGroupControl part)
        {
            return data?.Parts.FirstOrDefault(x => x.PartKey == part.Group.Key);
        }

        private Animation animationOf(GlobalPartData state)
        {
            if (state?.AnimationKey == null) return null;
            var animation = Animations.FirstOrDefault(x => x.Key == state.AnimationKey.Value);
            return animation?.Scenes != null && animation.Scenes.Count > 0 ? animation : null;
        }

        /// <summary>Partie sans animation : ses valeurs fixes en fondu (aucune : éteinte, les lyres restent où elles sont).</summary>
        private void showGlobalStill(List<SceneLedData> leds)
        {
            StopAnimation();
            PauseAutoScene();
            _isPlay = false;
            var scene = new Scene
            {
                Leds = (leds ?? new List<SceneLedData>()).Select(x => new Led
                {
                    Key = x.LedKey,
                    Channels = x.Channels.Select(c => new LedChannel
                    {
                        ChannelNumber = c.Number,
                        Type = ShowMapping.ParseChannelType(c.Type),
                        Value = c.Value
                    }).ToList()
                }).ToList()
            };
            ChangeSceneChannel(scene);
            refreshAnimationEditor();
        }
    }
}
