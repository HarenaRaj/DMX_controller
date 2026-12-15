using HLight.Services;
using System;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Tap tempo : Entrée (ou le bouton TAP) en rythme sur la musique ; Maj+Entrée : synchro marche / arrêt.
    /// Avec la synchro, scènes auto, animations et effets suivent le tempo au lieu du fader Vitesse.
    /// Deux tempos : Couleurs et Lyres ; le tap règle celui de la partie active du groupe sélectionné.
    /// </summary>
    public partial class ControlForm
    {
        private void setupTempo()
        {
            _masterPanel.Tempo.TapClicked += (s, e) => tapTempo();
            // Nouveau tempo ou synchro changée : effets et minuteries des groupes à jour
            foreach (var clock in LiveTempo.Clocks) clock.Changed += (s, e) => applyTempoToTimers();
        }

        /// <summary>Entrée : tap ; Maj+Entrée : synchro. Renvoie true si la touche est prise.</summary>
        private bool handleTempoKey(KeyEventArgs e)
        {
            if (e.KeyCode != KeyboardShortcuts.TapTempo) return false;
            if (e.Shift)
            {
                var clock = LiveTempo.Target;
                if (!clock.HasTempo) clock.SetBpm(120);
                clock.Synced = !clock.Synced;
                StatusNotifier.Show(clock.Synced
                    ? $"Synchro tempo {clock.Name} : {clock.FormatBpm()}, une scène tous les {TempoClock.DivisionName(clock.Division)}"
                    : $"Synchro tempo {clock.Name} arrêtée : retour au fader Vitesse");
            }
            else
            {
                tapTempo();
            }
            return true;
        }

        private void tapTempo()
        {
            // Partie active du groupe sélectionné : Couleurs ou Lyres
            var clock = LiveTempo.Target;
            var measured = clock.Tap(_outputClock.ElapsedMilliseconds);
            StatusNotifier.Show(measured
                ? $"Tempo {clock.Name} : {clock.FormatBpm()} (synchro active)"
                : clock.HasTempo ? $"Tempo {clock.Name} : temps fort recalé ({clock.FormatBpm()})" : $"Tap tempo {clock.Name} : continuez à taper en rythme…");
        }

        private void applyTempoToTimers()
        {
            // Sans synchro, les minuteries reprennent la vitesse du fader ; avec, elles ne font qu'indiquer la lecture
            foreach (var groupControl in _groupControls.SelectMany(x => x.Parts))
            {
                groupControl.TimerSpeed.Interval = Math.Max(1, autoSceneInterval(groupControl.Tempo));
            }
        }
    }
}
