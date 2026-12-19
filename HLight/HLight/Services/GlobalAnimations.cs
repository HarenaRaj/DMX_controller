using HLight.Controls;
using HLight.Models.Show;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace HLight.Services
{
    /// <summary>
    /// Animations globales du show : chacune garde l'état de tous les groupes (animations, vitesses,
    /// fondus, suivi du tempo, mode des lyres, couleurs fixes) et ses deux tempos (Couleurs et Lyres).
    /// Un rappel remet tout d'un coup : on change d'ambiance en un clic.
    /// </summary>
    public static class GlobalAnimations
    {
        private static ShowDocument Document => ShowStore.Current.Document;

        public static IReadOnlyList<GlobalAnimationData> All => Document.GlobalAnimations;

        /// <summary>Dernière animation globale rappelée ou enregistrée (null : aucune).</summary>
        public static Guid? ActiveKey { get; private set; }

        /// <summary>Animation globale rappelée ou enregistrée : le bouton actif change.</summary>
        public static event EventHandler ActiveChanged;

        public static GlobalAnimationData Find(Guid key) => Document.GlobalAnimations.FirstOrDefault(x => x.Key == key);

        /// <summary>Enregistre l'état actuel dans une nouvelle animation globale.</summary>
        public static GlobalAnimationData Add(IEnumerable<HGroupControl> groups, string category = null, string pace = null)
        {
            var data = new GlobalAnimationData { Key = Guid.NewGuid(), Name = nextName(), Category = category, Pace = AmbiancePace.Normalize(pace) };
            fill(data, groups);
            Document.GlobalAnimations.Add(data);
            ShowStore.Current.MarkChanged($"Animation globale « {data.Name} » enregistrée");
            setActive(data.Key);
            return data;
        }

        /// <summary>Remplace le contenu d'une animation globale par l'état actuel (nom gardé).</summary>
        public static void Update(Guid key, IEnumerable<HGroupControl> groups)
        {
            var data = Find(key);
            if (data == null) return;
            fill(data, groups);
            ShowStore.Current.MarkChanged($"Animation globale « {data.Name} » mise à jour");
            setActive(data.Key);
        }

        public static void Rename(Guid key, string name)
        {
            var data = Find(key);
            name = name?.Trim();
            if (data == null || string.IsNullOrEmpty(name) || data.Name == name) return;
            var old = data.Name;
            data.Name = name;
            ShowStore.Current.MarkChanged($"Animation globale « {old} » renommée « {name} »");
        }

        public static void Delete(Guid key)
        {
            var data = Find(key);
            if (data == null) return;
            Document.GlobalAnimations.Remove(data);
            // Ses lignes du conducteur partent avec elle (même étape Annuler)
            Document.Cues.RemoveAll(x => x.AmbianceKey == key);
            ShowStore.Current.MarkChanged($"Animation globale « {data.Name} » supprimée");
            if (ActiveKey == key) setActive(null);
        }

        /// <summary>Déplace une animation globale d'un rang (−1 : vers la gauche, +1 : vers la droite).</summary>
        public static void Move(Guid key, int delta)
        {
            var list = Document.GlobalAnimations;
            var data = Find(key);
            if (data == null) return;
            var index = list.IndexOf(data);
            var target = index + delta;
            if (target < 0 || target >= list.Count) return;
            list.RemoveAt(index);
            list.Insert(target, data);
            ShowStore.Current.MarkChanged($"Animation globale « {data.Name} » déplacée");
        }

        /// <summary>Fondu de l'ambiance depuis la précédente (null : fondu par défaut, 0 : instantané).</summary>
        public static void SetFade(Guid key, int? fadeMs)
        {
            var data = Find(key);
            if (data == null || data.FadeMs == fadeMs) return;
            data.FadeMs = fadeMs;
            ShowStore.Current.MarkChanged($"Fondu de l'ambiance « {data.Name} » : {LiveTransition.FadeText(LiveTransition.FadeOf(fadeMs))}");
        }

        /// <summary>Catégories des ambiances, dans l'ordre où elles apparaissent.</summary>
        public static List<string> Categories()
        {
            return Document.GlobalAnimations.Select(x => x.Category).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
        }

        public static void SetCategory(Guid key, string category)
        {
            var data = Find(key);
            category = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            if (data == null || data.Category == category) return;
            data.Category = category;
            ShowStore.Current.MarkChanged(category == null ? $"Ambiance « {data.Name} » : sans catégorie" : $"Ambiance « {data.Name} » rangée dans « {category} »");
        }

        public static void SetPace(Guid key, string pace)
        {
            var data = Find(key);
            pace = AmbiancePace.Normalize(pace);
            if (data == null || data.Pace == pace) return;
            data.Pace = pace;
            ShowStore.Current.MarkChanged($"Ambiance « {data.Name} » : allure {AmbiancePace.Name(pace).ToLowerInvariant()}");
        }

        /// <summary>
        /// Crée (ou refait) les versions moyenne et rapide de l'ambiance, juste après elle.
        /// Une version qui existe déjà (même nom de base, même catégorie, même allure) est remplacée à sa place.
        /// </summary>
        public static List<GlobalAnimationData> CreatePaceVersions(Guid key, IEnumerable<HGroupControl> groups)
        {
            var parts = (groups ?? Enumerable.Empty<HGroupControl>()).Where(x => !x.IsDisposed)
                .SelectMany(x => x.Parts).Distinct().ToList();
            var source = Find(key);
            var made = new List<GlobalAnimationData>();
            if (source == null) return made;
            var list = Document.GlobalAnimations;
            var baseName = AmbiancePace.BaseName(source.Name);
            var insertAt = list.IndexOf(source) + 1;
            foreach (var pace in new[] { AmbiancePace.Medium, AmbiancePace.Fast })
            {
                if (pace == AmbiancePace.Normalize(source.Pace)) continue;
                var result = AmbiancePace.MakeVersion(source, Document, pace);
                var version = result.Ambiance;
                // Mouvements élargis : dans la liste de chaque lyre à l'écran (sinon directement dans le show)
                var missing = new AmbiancePace.Version();
                foreach (var copy in result.Movements)
                {
                    var part = parts.FirstOrDefault(x => x.Group.Key == copy.PartKey);
                    if (part != null) part.EnsureMovementAnimation(copy.Key, copy.Movement, copy.Name, copy.Speed);
                    else missing.Movements.Add(copy);
                }
                AmbiancePace.AddMovements(Document, missing);
                var existing = list.FirstOrDefault(x => x != source && x.Category == source.Category
                    && AmbiancePace.Normalize(x.Pace) == pace && AmbiancePace.BaseName(x.Name) == baseName);
                if (existing != null)
                {
                    // Même clé : le conducteur qui la cite la garde
                    version.Key = existing.Key;
                    version.Name = existing.Name;
                    var at = list.IndexOf(existing);
                    list[at] = version;
                    insertAt = at + 1;
                }
                else
                {
                    list.Insert(Math.Min(insertAt, list.Count), version);
                    insertAt++;
                }
                made.Add(version);
            }
            ShowStore.Current.MarkChanged($"Versions moyenne et rapide de « {source.Name} »");
            return made;
        }

        /// <summary>Type de transition de l'ambiance depuis la précédente (null : fondu).</summary>
        public static void SetTransition(Guid key, string transition)
        {
            var data = Find(key);
            if (data == null) return;
            transition = transition == null || LiveTransition.Normalize(transition) == LiveTransition.Fade ? null : transition;
            if (data.Transition == transition) return;
            data.Transition = transition;
            ShowStore.Current.MarkChanged($"Transition de l'ambiance « {data.Name} » : {LiveTransition.StyleName(transition)}");
        }

        /// <summary>
        /// Rappelle une animation globale : ses deux tempos, puis chaque groupe (un groupe créé depuis,
        /// absent de l'animation globale, est éteint). La sortie passe de ce qu'elle envoyait à la nouvelle :
        /// durée <paramref name="fadeMs"/> (null : celle de l'ambiance, 0 : instantané), type
        /// <paramref name="transition"/> (null : celui de l'ambiance).
        /// </summary>
        public static void Recall(GlobalAnimationData data, IEnumerable<HGroupControl> groups, int? fadeMs = null, string transition = null)
        {
            if (data == null) return;
            var fade = LiveTransition.FadeOf(fadeMs ?? data.FadeMs);
            var style = LiveTransition.Normalize(transition ?? data.Transition);
            // Avant tout changement : chaque LED garde ce qu'elle envoie comme point de départ de la transition
            LiveTransition.Begin(fade, style, Document);
            // Tempo réglé juste avant : gardé dans l'ambiance d'avant
            flushTempo();
            // Tempos d'abord : les animations relancées ensuite gardent leur propre suivi du tempo
            _recalling = true;
            try
            {
                applyTempo(LiveTempo.Colors, data.ColorsTempo);
                applyTempo(LiveTempo.Movements, data.LyresTempo);
            }
            finally
            {
                _recalling = false;
            }
            foreach (var group in groups.Where(x => !x.IsMovementPart && !x.IsDisposed).ToList())
            {
                group.ApplyGlobalState(data.Groups.FirstOrDefault(x => x.GroupKey == group.Group.Key));
            }
            setActive(data.Key);
            StatusNotifier.Show($"Animation globale « {data.Name} » · {LiveTransition.TransitionText(style, fade).ToLowerInvariant()} · Couleurs {TempoText(data.ColorsTempo)} · Lyres {TempoText(data.LyresTempo)}");
        }

        /// <summary>Tempo enregistré, pour le bouton : « 120 BPM » ou « vitesse » (sans synchro).</summary>
        public static string TempoText(TempoData tempo)
        {
            if (tempo == null || !tempo.Synced || tempo.Bpm <= 0) return "vitesse";
            return $"{Math.Round(tempo.Bpm):0} BPM";
        }

        /// <summary>Show remplacé (ouverture, Annuler) : le bouton actif peut ne plus exister.</summary>
        public static void DocumentReplaced()
        {
            // Annuler / autre show : un tempo en attente ne s'écrit pas dans le show restauré
            _tempoSaveTimer?.Stop();
            if (ActiveKey != null && Find(ActiveKey.Value) == null) setActive(null);
        }

        private static void fill(GlobalAnimationData data, IEnumerable<HGroupControl> groups)
        {
            data.ColorsTempo = captureTempo(LiveTempo.Colors);
            data.LyresTempo = captureTempo(LiveTempo.Movements);
            data.Groups = groups.Where(x => !x.IsMovementPart && !x.IsDisposed).Select(x => x.CaptureGlobalState()).ToList();
        }

        private static TempoData captureTempo(TempoClock clock)
        {
            return new TempoData { Bpm = clock.Bpm, Division = clock.Division, Synced = clock.Synced };
        }

        private static void applyTempo(TempoClock clock, TempoData tempo)
        {
            // Ambiance enregistrée sans BPM : l'horloge n'en a pas non plus (pas celui de l'ambiance d'avant)
            if (tempo != null && tempo.Bpm > 0) clock.SetBpm(tempo.Bpm);
            else clock.Clear();
            if (tempo != null && tempo.Division > 0) clock.Division = tempo.Division;
            clock.Synced = tempo != null && tempo.Synced && clock.HasTempo;
        }

        private static string nextName()
        {
            var names = new HashSet<string>(Document.GlobalAnimations.Select(x => x.Name), StringComparer.CurrentCultureIgnoreCase);
            for (int i = Document.GlobalAnimations.Count + 1; ; i++)
            {
                var name = $"Ambiance {i}";
                if (!names.Contains(name)) return name;
            }
        }

        // --- Tempo de l'ambiance active : enregistré tout seul (une fois le réglage fini : une étape Annuler) ---

        private const int TempoSaveDelayMs = 1000;
        private static Timer _tempoSaveTimer;
        private static bool _recalling;

        /// <summary>Surveille les deux tempos : leurs changements s'enregistrent dans l'ambiance active.</summary>
        public static void WatchTempo(Func<IEnumerable<HGroupControl>> groups)
        {
            if (_tempoSaveTimer != null) return;
            _groups = groups;
            _tempoSaveTimer = new Timer { Interval = TempoSaveDelayMs };
            _tempoSaveTimer.Tick += (s, e) =>
            {
                _tempoSaveTimer.Stop();
                saveActiveTempo();
            };
            foreach (var clock in LiveTempo.Clocks)
            {
                clock.Changed += (s, e) =>
                {
                    // Rappel d'une ambiance : ses propres tempos, rien à enregistrer
                    if (_recalling || ActiveKey == null) return;
                    // L'ambiance n'avait pas de tempo pour cette horloge : ses animations suivent celui qu'on lui donne
                    var data = Find(ActiveKey.Value);
                    if (data != null && clock.IsDriving && !drives(clock == LiveTempo.Colors ? data.ColorsTempo : data.LyresTempo))
                    {
                        foreach (var group in liveGroups()) group.FollowGlobalTempo(clock);
                    }
                    _tempoSaveTimer.Stop();
                    _tempoSaveTimer.Start();
                };
            }
        }

        private static void flushTempo()
        {
            if (_tempoSaveTimer == null || !_tempoSaveTimer.Enabled) return;
            _tempoSaveTimer.Stop();
            saveActiveTempo();
        }

        private static void saveActiveTempo()
        {
            var data = ActiveKey != null ? Find(ActiveKey.Value) : null;
            // Show verrouillé : le tempo tapé joue en direct, sans être enregistré dans l'ambiance
            if (data == null || ShowLock.IsLocked) return;
            var colors = captureTempo(LiveTempo.Colors);
            var lyres = captureTempo(LiveTempo.Movements);
            if (sameTempo(colors, data.ColorsTempo) && sameTempo(lyres, data.LyresTempo)) return;
            data.ColorsTempo = colors;
            data.LyresTempo = lyres;
            // Les animations qui suivent ce tempo le suivront aussi au prochain rappel
            foreach (var group in liveGroups())
            {
                group.UpdateGlobalFollow(data.Groups.FirstOrDefault(x => x.GroupKey == group.Group.Key));
            }
            ShowStore.Current.MarkChanged($"Tempo de l'ambiance « {data.Name} »");
            StatusNotifier.Show($"Tempo enregistré dans « {data.Name} » · Couleurs {TempoText(colors)} · Lyres {TempoText(lyres)}");
        }

        private static Func<IEnumerable<HGroupControl>> _groups;

        private static List<HGroupControl> liveGroups()
        {
            return (_groups?.Invoke() ?? Enumerable.Empty<HGroupControl>()).Where(x => !x.IsMovementPart && !x.IsDisposed).ToList();
        }

        /// <summary>Tempo enregistré qui pilote les pas (synchro et BPM).</summary>
        private static bool drives(TempoData tempo) => tempo != null && tempo.Synced && tempo.Bpm > 0;

        private static bool sameTempo(TempoData a, TempoData b)
        {
            if (a == null || b == null) return a == b;
            return Math.Abs(a.Bpm - b.Bpm) < 1e-6 && Math.Abs(a.Division - b.Division) < 1e-9 && a.Synced == b.Synced;
        }

        private static void setActive(Guid? key)
        {
            if (ActiveKey == key) return;
            // Tempo réglé juste avant : gardé dans l'ambiance qui était active
            flushTempo();
            ActiveKey = key;
            ActiveChanged?.Invoke(null, EventArgs.Empty);
        }
    }
}
