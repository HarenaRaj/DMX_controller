using HLight.Services;
using System;

namespace HLight.Controls
{
    /// <summary>
    /// Synchro tempo : quand elle est active, la lecture auto des scènes et l'animation du groupe
    /// avancent d'un pas à chaque pas de <see cref="LiveTempo"/> (leurs minuteries ne servent
    /// plus que d'indicateur « en lecture »).
    /// </summary>
    public partial class HGroupControl
    {
        private void setupTempo()
        {
            LiveTempo.Step += LiveTempo_Step;
            LiveTempo.Changed += LiveTempo_Changed;
            Disposed += (s, e) =>
            {
                LiveTempo.Step -= LiveTempo_Step;
                LiveTempo.Changed -= LiveTempo_Changed;
            };
        }

        /// <summary>Tap, BPM ou synchro changés : « pas au tempo » / durée du pas dans l'éditeur d'animation.</summary>
        private void LiveTempo_Changed(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            // Synchro arrêtée : l'animation reprend sa vitesse en direct
            if (isAnimationActive) TimerAnimation.Interval = Math.Max(1, speedToInterval(_liveSpeed));
            refreshAnimationEditor();
        }

        private void LiveTempo_Step(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (TimerAnimation.Enabled) TimerAnimation_Tick(null, EventArgs.Empty);
            if (TimerSpeed.Enabled) TimerSpeed_Tick(null, EventArgs.Empty);
        }
    }
}
