using HLight.Services;
using System;
using System.Linq;

namespace HLight.Controls
{
    public partial class HGroupControl
    {
        /// <summary>Horloge de tempo de la partie : Lyres pour la partie Mouvements, Couleurs sinon.</summary>
        public TempoClock Tempo => _owner != null ? LiveTempo.Movements : LiveTempo.Colors;

        private void setupTempo()
        {
            // Les deux horloges : la partie (Couleurs ou Lyres) n'est connue qu'après le constructeur
            foreach (var clock in LiveTempo.Clocks)
            {
                clock.Step += LiveTempo_Step;
                clock.Changed += LiveTempo_Changed;
            }
            Disposed += (s, e) =>
            {
                foreach (var clock in LiveTempo.Clocks)
                {
                    clock.Step -= LiveTempo_Step;
                    clock.Changed -= LiveTempo_Changed;
                }
            };
        }

        /// <summary>Tap, BPM ou synchro changés : « pas au tempo » / durée du pas dans l'éditeur d'animation.</summary>
        private void LiveTempo_Changed(object sender, EventArgs e)
        {
            if (IsDisposed || sender != Tempo) return;
            // Tap, BPM, division ou synchro réglés pour cette partie (ou, depuis le panneau TEMPO, pour toutes
            // les animations de cette horloge) : son animation suit le tempo
            if (isMasterTarget || (LiveTempo.TargetsAll && LiveTempo.Target == Tempo && isAnimationActive))
            {
                _followsTempo = true;
                // Lyres liées : le même tempo pour toutes
                if (lyresLinked)
                {
                    foreach (var lyre in linkedLyres.Where(x => x != this)) lyre._followsTempo = true;
                }
            }
            else if (_followsTempo && !LiveTempo.TargetsAll && otherIndependentLyreTargeted)
            {
                // Lyres indépendantes : le tempo réglé pour une autre lyre du groupe ne change pas celle-ci,
                // qui garde le rythme qu'elle avait
                _followsTempo = false;
                if (_lastTempoStepMs > 0) _liveSpeed = speedForInterval(_lastTempoStepMs);
            }
            // Synchro arrêtée : l'animation reprend sa vitesse en direct
            if (isAnimationActive) TimerAnimation.Interval = Math.Max(1, speedToInterval(_liveSpeed));
            refreshAnimationEditor();
            // Lyres liées : un seul recalage (toutes reçoivent ce changement), depuis la lyre de référence
            if (lyresLinked && _owner.playingLyreReference() == this) scheduleLyreResync(this);
            _lastTempoStepMs = Tempo.StepMs;
        }

        // Durée du pas du tempo au dernier pas ou réglage : le rythme gardé par une lyre indépendante
        private int _lastTempoStepMs;

        /// <summary>
        /// Lyres indépendantes (« Une liste par lyre ») : le tap et le panneau TEMPO règlent une autre lyre
        /// de ce groupe.
        /// </summary>
        private bool otherIndependentLyreTargeted => _owner != null && !lyresLinked && _owner.IsSelected
            && _owner.ActivePart != this && _owner.shownMovementParts.Contains(this)
            && _owner.shownMovementParts.Contains(_owner.ActivePart);

        /// <summary>Position du fader Vitesse qui donne un pas de <paramref name="stepMs"/> ms (limitée à sa course).</summary>
        private int speedForInterval(int stepMs)
        {
            var bar = _channelMasterSpeedBar?.ChannelTrackBar;
            if (bar == null) return stepMs;
            return Math.Max(bar.Minimum, Math.Min(bar.Maximum, bar.Maximum + bar.Minimum - stepMs));
        }

        private void LiveTempo_Step(object sender, EventArgs e)
        {
            if (IsDisposed || sender != Tempo) return;
            if (Tempo.StepMs > 0) _lastTempoStepMs = Tempo.StepMs;
            // Fondu au noir : animations et lecture auto figées
            if (LiveOutput.AnimationsFrozen) return;
            // Lyres décalées (cascade, alternée) : le pas tombe une fraction de pas après le temps
            if (TimerAnimation.Enabled && animationFollowsTempo) tempoAnimationStep();
            if (TimerSpeed.Enabled) TimerSpeed_Tick(null, EventArgs.Empty);
        }

        /// <summary>Groupe sélectionné : le tap et le panneau TEMPO règlent l'horloge de sa partie active.</summary>
        private void targetActiveTempo()
        {
            if (_owner == null && IsSelected) LiveTempo.Target = ActivePart.Tempo;
        }
    }
}
