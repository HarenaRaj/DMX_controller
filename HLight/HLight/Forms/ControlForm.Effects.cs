using HLight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Effets en direct (chenillard, arc-en-ciel, stroboscope, respiration) : boutons du panneau
    /// Master et touches F5 à F9. Cibles : LED sélectionnées, sinon groupe sélectionné, sinon toutes.
    /// </summary>
    public partial class ControlForm
    {
        private static readonly Dictionary<Keys, EffectType> EffectKeys =
            KeyboardShortcuts.EffectKeys.ToDictionary(x => x.Value, x => x.Key);
        private const Keys StopEffectsKey = KeyboardShortcuts.StopEffects;

        private void setupEffects()
        {
            // Vitesse propre aux effets : le fader Vitesse suit l'animation du groupe sélectionné
            LiveEffects.StepMs = () => LiveTempo.Colors.IsDriving ? LiveTempo.Colors.StepMs : _masterPanel.EffectStepMs;
            _masterPanel.EffectClicked += toggleEffect;
            _masterPanel.StopEffectsClicked += (s, e) => stopAllEffects();
            this.FormClosed += (s, e) => LiveEffects.StopAll();
        }

        private bool handleEffectKey(Keys key)
        {
            if (EffectKeys.TryGetValue(key, out var type))
            {
                toggleEffect(type);
                return true;
            }
            if (key == StopEffectsKey)
            {
                stopAllEffects();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Lance l'effet sur les LED visées ; s'il tourne déjà sur exactement ces LED, l'arrête.
        /// </summary>
        private void toggleEffect(EffectType type)
        {
            var name = LiveEffects.GetName(type);
            var targets = effectTargets(out var description);
            if (targets.Count == 0)
            {
                StatusNotifier.Show($"{name} : ajoutez d'abord des LED à l'univers", isError: true);
                return;
            }

            if (LiveEffects.IsRunningOn(type, targets))
            {
                LiveEffects.Stop(targets);
                StatusNotifier.Show($"{name} arrêté sur {description}");
                return;
            }

            if (type == EffectType.Rainbow && !targets.Any(hasColorChannels))
            {
                StatusNotifier.Show($"{name} : {description} n'ont pas de canaux de couleur", isError: true);
                return;
            }

            LiveEffects.Start(type, targets, _outputClock.ElapsedMilliseconds);
            StatusNotifier.Show($"{name} sur {description} (vitesse : curseur des effets, F9 pour arrêter)");
        }

        private void stopAllEffects()
        {
            if (!LiveEffects.IsAnyRunning) return;
            LiveEffects.StopAll();
            StatusNotifier.Show("Effets arrêtés");
        }

        private List<HLedControl> effectTargets(out string description)
        {
            var selected = _ledControls.Where(x => x.IsSelected).ToList();
            if (selected.Count > 0)
            {
                description = selected.Count == 1 ? $"« {selected[0].Led.Name} »" : $"{selected.Count} LED sélectionnées";
                return selected;
            }

            var group = _groupControls.FirstOrDefault(x => x.IsSelected);
            if (group != null && group.LedControls.Count > 0)
            {
                description = $"le groupe « {group.Group.Name} »";
                return group.LedControls.Where(x => !x.IsDisposed).ToList();
            }

            // Les LED de la lumière principale ignorent les effets : inutile de les viser
            description = "toutes les LED";
            return _ledControls.Where(x => !x.IsMainLight).ToList();
        }

        private static bool hasColorChannels(HLedControl ledControl)
        {
            return ledControl.Led.Channels.Any(x => x.Type == Enums.ChannelType.Red
                || x.Type == Enums.ChannelType.Green || x.Type == Enums.ChannelType.Blue
                || x.Type == Enums.ChannelType.Hue);
        }
    }
}
