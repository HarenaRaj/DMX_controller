using HLight.Controls;
using HLight.Models.Show;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// Conducteur du show : les ambiances dans l'ordre où elles passent. GO rappelle la ligne suivante
    /// avec son fondu, Retour revient à la précédente. La ligne en cours n'est pas écrite dans le show
    /// (on recommence au début à l'ouverture).
    /// </summary>
    public static class CueList
    {
        private static ShowDocument Document => ShowStore.Current.Document;
        private static Func<IEnumerable<HGroupControl>> _groups;

        public static IReadOnlyList<CueData> All => Document.Cues;

        /// <summary>Ligne rappelée en dernier (null : pas encore commencé).</summary>
        public static Guid? CurrentKey { get; private set; }

        /// <summary>Ligne en cours, dans la liste (−1 : pas encore commencé, GO lance la première).</summary>
        public static int CurrentIndex => CurrentKey == null ? -1 : indexOf(CurrentKey.Value);

        /// <summary>Ligne en cours, ligne lancée par GO, ou contenu du conducteur changé.</summary>
        public static event EventHandler Changed;

        /// <summary>Groupes à rappeler (fenêtre principale).</summary>
        public static void Attach(Func<IEnumerable<HGroupControl>> groups)
        {
            _groups = groups;
        }

        public static CueData Current
        {
            get
            {
                var index = CurrentIndex;
                return index >= 0 ? Document.Cues[index] : null;
            }
        }

        /// <summary>Ligne que GO va lancer (null : fin du conducteur).</summary>
        public static CueData Next
        {
            get
            {
                var index = nextPlayable(CurrentIndex, +1);
                return index >= 0 ? Document.Cues[index] : null;
            }
        }

        /// <summary>Ambiance d'une ligne (null : ambiance supprimée).</summary>
        public static GlobalAnimationData AmbianceOf(CueData cue) => cue == null ? null : GlobalAnimations.Find(cue.AmbianceKey);

        /// <summary>Fondu effectif d'une ligne : le sien, sinon celui de son ambiance.</summary>
        public static int FadeOf(CueData cue)
        {
            if (cue == null) return 0;
            return LiveTransition.FadeOf(cue.FadeMs ?? AmbianceOf(cue)?.FadeMs);
        }

        /// <summary>Type de transition de la ligne : le sien, sinon celui de l'ambiance.</summary>
        public static string TransitionOf(CueData cue)
        {
            return LiveTransition.Normalize(cue?.Transition ?? AmbianceOf(cue)?.Transition);
        }

        /// <summary>« Par le noir 3 s », « Instantané »...</summary>
        public static string TransitionText(CueData cue, bool instant = false)
        {
            return LiveTransition.TransitionText(TransitionOf(cue), instant ? 0 : FadeOf(cue));
        }

        /// <summary>« 3. Entrée du chanteur (Ambiance bleue) ».</summary>
        public static string Describe(CueData cue)
        {
            if (cue == null) return "—";
            var number = indexOf(cue.Key) + 1;
            var ambiance = AmbianceOf(cue)?.Name ?? "ambiance supprimée";
            return string.IsNullOrWhiteSpace(cue.Note)
                ? $"{number}. {ambiance}"
                : $"{number}. {cue.Note.Trim()} ({ambiance})";
        }

        /// <summary>Lance la ligne suivante (la première si rien n'est en cours). False : fin du conducteur.</summary>
        public static bool Go(bool instant = false)
        {
            if (Document.Cues.Count == 0)
            {
                StatusNotifier.Show("Conducteur vide : ajoutez des lignes (Modifier le conducteur…)", isError: true);
                return false;
            }
            var index = nextPlayable(CurrentIndex, +1);
            if (index < 0)
            {
                StatusNotifier.Show("Fin du conducteur : plus de ligne après celle-ci (Retour pour revenir)");
                return false;
            }
            return GoTo(index, instant);
        }

        /// <summary>Revient à la ligne précédente (avec son fondu). False : déjà au début.</summary>
        public static bool Back(bool instant = false)
        {
            var index = nextPlayable(CurrentIndex, -1);
            if (index < 0)
            {
                StatusNotifier.Show("Début du conducteur : pas de ligne avant celle-ci");
                return false;
            }
            return GoTo(index, instant);
        }

        /// <summary>Lance la ligne n° <paramref name="index"/> (0 = première), fondu normal ou instantané.</summary>
        public static bool GoTo(int index, bool instant = false)
        {
            if (index < 0 || index >= Document.Cues.Count) return false;
            var cue = Document.Cues[index];
            var ambiance = AmbianceOf(cue);
            if (ambiance == null)
            {
                StatusNotifier.Show($"Ligne {index + 1} du conducteur : son ambiance a été supprimée", isError: true);
                return false;
            }
            CurrentKey = cue.Key;
            GlobalAnimations.Recall(ambiance, groups(), instant ? 0 : FadeOf(cue), TransitionOf(cue));
            StatusNotifier.Show($"GO · {Describe(cue)} · {TransitionText(cue, instant).ToLowerInvariant()}" +
                                (Next != null ? $" · suivant : {Describe(Next)}" : " · dernière ligne"));
            raiseChanged();
            return true;
        }

        /// <summary>Revient avant la première ligne sans rien changer à la lumière (GO relance la première).</summary>
        public static void Reset()
        {
            if (CurrentKey == null) return;
            CurrentKey = null;
            raiseChanged();
        }

        /// <summary>Remplace tout le conducteur (fenêtre « Modifier le conducteur »), une étape Annuler.</summary>
        public static void Replace(IList<CueData> cues)
        {
            Document.Cues.Clear();
            Document.Cues.AddRange(cues);
            if (CurrentKey != null && indexOf(CurrentKey.Value) < 0) CurrentKey = null;
            ShowStore.Current.MarkChanged("Conducteur modifié");
            raiseChanged();
        }

        /// <summary>Ajoute une ligne avec cette ambiance à la fin du conducteur.</summary>
        public static CueData Append(GlobalAnimationData ambiance)
        {
            if (ambiance == null) return null;
            var cue = new CueData { Key = Guid.NewGuid(), AmbianceKey = ambiance.Key };
            Document.Cues.Add(cue);
            ShowStore.Current.MarkChanged($"« {ambiance.Name} » ajoutée au conducteur");
            raiseChanged();
            return cue;
        }

        /// <summary>Show remplacé (ouverture, Annuler) : la ligne en cours peut ne plus exister.</summary>
        public static void DocumentReplaced()
        {
            if (CurrentKey != null && indexOf(CurrentKey.Value) < 0) CurrentKey = null;
            raiseChanged();
        }

        // Ligne jouable suivante (ou précédente) : celles dont l'ambiance a été supprimée sont sautées
        private static int nextPlayable(int from, int step)
        {
            var cues = Document.Cues;
            for (int i = from + step; i >= 0 && i < cues.Count; i += step)
            {
                if (AmbianceOf(cues[i]) != null) return i;
            }
            return -1;
        }

        private static int indexOf(Guid key)
        {
            var cues = Document.Cues;
            for (int i = 0; i < cues.Count; i++)
            {
                if (cues[i].Key == key) return i;
            }
            return -1;
        }

        private static IEnumerable<HGroupControl> groups() => _groups?.Invoke() ?? Enumerable.Empty<HGroupControl>();

        private static void raiseChanged() => Changed?.Invoke(null, EventArgs.Empty);
    }
}
