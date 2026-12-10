using HLight.Services;
using System;
using System.Windows.Forms;

namespace HLight
{
    /// <summary>
    /// Tap tempo : Entrée (ou le bouton TAP) en rythme sur la musique ; Maj+Entrée : synchro marche / arrêt.
    /// Avec la synchro, scènes auto, animations et effets suivent le tempo au lieu du fader Vitesse.
    /// </summary>
    public partial class ControlForm
    {
        private void setupTempo()
        {
            _masterPanel.Tempo.TapClicked += (s, e) => tapTempo();
            // Nouveau tempo ou synchro changée : effets et minuteries des groupes à jour
            LiveTempo.Changed += (s, e) => applyTempoToTimers();
        }

        /// <summary>Entrée : tap ; Maj+Entrée : synchro. Renvoie true si la touche est prise.</summary>
        private bool handleTempoKey(KeyEventArgs e)
        {
            if (e.KeyCode != KeyboardShortcuts.TapTempo) return false;
            if (e.Shift)
            {
                if (!LiveTempo.HasTempo) LiveTempo.SetBpm(120);
                LiveTempo.Synced = !LiveTempo.Synced;
                StatusNotifier.Show(LiveTempo.Synced
                    ? $"Synchro tempo : {LiveTempo.FormatBpm()}, une scène tous les {LiveTempo.DivisionName(LiveTempo.Division)}"
                    : "Synchro tempo arrêtée : retour au fader Vitesse");
            }
            else
            {
                tapTempo();
            }
            return true;
        }

        private void tapTempo()
        {
            var measured = LiveTempo.Tap(_outputClock.ElapsedMilliseconds);
            StatusNotifier.Show(measured
                ? $"Tempo : {LiveTempo.FormatBpm()} (synchro active)"
                : LiveTempo.HasTempo ? $"Temps fort recalé ({LiveTempo.FormatBpm()})" : "Tap tempo : continuez à taper en rythme…");
        }

        private void applyTempoToTimers()
        {
            // Sans synchro, les minuteries reprennent la vitesse du fader ; avec, elles ne font qu'indiquer la lecture
            var interval = autoSceneInterval();
            foreach (var groupControl in _groupControls)
            {
                groupControl.TimerSpeed.Interval = Math.Max(1, interval);
            }
        }
    }
}
