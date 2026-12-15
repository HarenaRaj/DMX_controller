using HLight.Forms;
using HLight.Models;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Controls
{
    public partial class HGroupControl
    {
        /// <summary>
        /// Recharge le contenu du groupe (nom, LED, scènes, animations) après Annuler / Rétablir,
        /// sans recréer le contrôle : créer un groupe coûte ≈ 150 ms (une cinquantaine de fenêtres
        /// Windows), recharger son contenu quelques millisecondes.
        /// La lecture auto et l'animation en cours continuent si elles existent toujours.
        /// </summary>
        public void ReloadContent(Group group, List<HLedControl> ledControls)
        {
            EndAllFlashes();
            var animationState = saveAnimationState();
            TimerAnimation.Stop();
            _currentSceneButton = null;
            _currentAnimationButton = null;
            _currentLedLabel = null;

            SuspendLayout();
            foreach (TabPage tab in SceneTabControl.TabPages)
            {
                foreach (var panel in tab.Controls.OfType<FlowLayoutPanel>())
                {
                    disposeChildren<HSceneButton>(panel);
                }
            }
            disposeChildren<HAnimationButton>(AnimationPanel);
            disposeChildren<HLedLabel>(LedPanel);
            LedControls.Clear();

            Group = group;
            if (Group.ScenePages == null) Group.ScenePages = new List<ScenePage>();
            if (Group.Leds == null) Group.Leds = new List<Led>();
            populateContent(ledControls);

            // Même texte : pas de modification enregistrée (le repository ignore un nom identique)
            if (NameGroupText.Text != group.Name) NameGroupText.Text = group.Name;
            // Annuler / Rétablir un redimensionnement
            applyGroupSize();
            ResumeLayout();

            // Lecture auto : les boutons de scène ont été recréés dans les mêmes pages
            if (TimerSpeed.Enabled && (_currentPanel == null || _currentPanel.Controls.Count < 2))
            {
                PauseAutoScene();
                _isPlay = false;
            }

            // Animation en cours (avec ses valeurs en direct), éditeur et enregistrement : repris s'ils existent toujours
            restoreAnimationState(animationState);
        }

        private static void disposeChildren<T>(Control parent) where T : Control
        {
            foreach (var child in parent.Controls.OfType<T>().ToList())
            {
                parent.Controls.Remove(child);
                child.Dispose();
            }
        }
    }
}
