using System;
using System.Collections.Generic;
using System.Linq;

namespace HLight.Services
{
    /// <summary>
    /// Une horloge de tempo (BPM) tapé au clavier ou à la souris pour caler sur la musique la lecture
    /// auto des scènes et les animations d'une partie (Couleurs ou Lyres, voir <see cref="LiveTempo"/>),
    /// et les effets pour l'horloge des couleurs.
    /// Les pas sont donnés par l'horloge de sortie (<see cref="Update"/>, toutes les 25 ms) :
    /// contrairement aux minuteries Windows (arrondies à ~15 ms), le tempo ne dérive pas.
    /// Chaque tap recale le temps fort sur l'instant du tap.
    /// </summary>
    public sealed class TempoClock
    {
        public const double MinBpm = 10;
        public const double MaxBpm = 300;

        /// <summary>Taps plus espacés que ça : nouvelle mesure du tempo (10 BPM = un tap toutes les 6 s).</summary>
        public const int TapResetMs = 6500;

        /// <summary>Nombre d'intervalles moyennés (les derniers taps).</summary>
        public const int TapWindow = 8;

        /// <summary>Divisions proposées : pas = temps × facteur (2 temps, 1 temps, ½, ¼).</summary>
        public static readonly double[] Divisions = { 2, 1, 0.5, 0.25 };

        public TempoClock(string name)
        {
            Name = name;
        }

        /// <summary>« Couleurs » ou « Lyres ».</summary>
        public string Name { get; }

        private readonly List<long> _taps = new List<long>();
        private double _bpm;
        private bool _synced;
        private double _division = 1;
        private long _originMs;
        private long _lastStepIndex = long.MinValue;
        private long _lastBeatIndex = long.MinValue;
        private long _lastStepMs = -1;
        private bool _hasStepped;
        // Réglage changé (division, BPM, synchro) : la grille reprend au pas suivant, sans pas immédiat
        private bool _realignStep;

        /// <summary>Tempo, BPM ou synchro changés.</summary>
        public event EventHandler Changed;

        /// <summary>Un pas (scène suivante d'une lecture auto ou d'une animation) quand la synchro est active.</summary>
        public event EventHandler Step;

        /// <summary>Un temps (pour faire clignoter le témoin), dès qu'un tempo est connu.</summary>
        public event EventHandler Beat;

        /// <summary>Tempo en BPM (0 = pas encore tapé).</summary>
        public double Bpm => _bpm;

        public bool HasTempo => _bpm > 0;

        /// <summary>Scènes auto, animations et effets suivent le tempo (sinon le fader Vitesse).</summary>
        public bool Synced
        {
            get { return _synced; }
            set
            {
                if (_synced == value) return;
                _synced = value;
                _realignStep = true;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>La synchro pilote vraiment les pas (activée et tempo connu).</summary>
        public bool IsDriving => _synced && _bpm > 0;

        /// <summary>Facteur du pas : 1 = un pas par temps, 0.5 = deux pas par temps...</summary>
        public double Division
        {
            get { return _division; }
            set
            {
                if (value <= 0 || Math.Abs(_division - value) < 1e-9) return;
                _division = value;
                _realignStep = true;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        public double BeatMs => _bpm > 0 ? 60000.0 / _bpm : 0;

        /// <summary>
        /// Position dans la grille des temps : 0 au dernier tap (temps fort), 1 au temps suivant...
        /// Les effets s'y calent directement : chaque tap les remet en phase avec la musique.
        /// </summary>
        public double BeatPosition(long nowMs)
        {
            return _bpm > 0 ? Math.Max(0, nowMs - _originMs) / BeatMs : 0;
        }

        /// <summary>Durée d'un pas en ms (au moins 20 ms).</summary>
        public int StepMs => _bpm > 0 ? Math.Max(20, (int)Math.Round(BeatMs * _division)) : 0;

        /// <summary>
        /// Un tap. À partir du 2e tap rapproché, le tempo est la moyenne des derniers intervalles
        /// et la synchro s'active. Le temps fort est recalé sur ce tap. Renvoie true si le tempo a été (re)calculé.
        /// </summary>
        public bool Tap(long nowMs)
        {
            if (_taps.Count > 0)
            {
                // Pause, ou intervalle très différent du précédent (plus du double ou moins de la moitié) :
                // nouvelle mesure, pour ne pas mélanger une pause avec le tempo tapé
                var gap = nowMs - _taps[_taps.Count - 1];
                var lastGap = _taps.Count > 1 ? _taps[_taps.Count - 1] - _taps[_taps.Count - 2] : 0;
                if (gap > TapResetMs || (lastGap > 0 && (gap > lastGap * 2 || gap * 2 < lastGap)))
                {
                    _taps.Clear();
                }
            }
            _taps.Add(nowMs);
            if (_taps.Count > TapWindow + 1) _taps.RemoveAt(0);

            // Le tap marque un temps : la grille repart de là
            _originMs = nowMs;
            _lastBeatIndex = long.MinValue;
            // Pas déjà joué juste avant (tap un peu en retard) : on ne le rejoue pas
            var stepMs = StepMs;
            var justStepped = _hasStepped && stepMs > 0 && nowMs - _lastStepMs < stepMs * 0.3;
            _lastStepIndex = justStepped ? 0 : long.MinValue;
            _realignStep = false;

            if (_taps.Count < 2)
            {
                Changed?.Invoke(this, EventArgs.Empty);
                return false;
            }

            var intervals = new List<double>();
            for (int i = 1; i < _taps.Count; i++) intervals.Add(_taps[i] - _taps[i - 1]);
            var bpm = 60000.0 / intervals.Average();
            _bpm = Math.Max(MinBpm, Math.Min(MaxBpm, Math.Round(bpm, 1)));
            _synced = true;
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>Tempo saisi (boutons − / +). Garde le temps fort courant.</summary>
        public void SetBpm(double bpm)
        {
            var value = Math.Max(MinBpm, Math.Min(MaxBpm, Math.Round(bpm, 1)));
            if (Math.Abs(value - _bpm) < 1e-9) return;
            _bpm = value;
            _taps.Clear();
            _realignStep = true;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Plus de tempo (ambiance enregistrée sans BPM) : « — BPM », synchro arrêtée, plus de temps ni de pas.
        /// Les animations reprennent leur fader Vitesse.
        /// </summary>
        public void Clear()
        {
            if (_bpm <= 0 && !_synced && _taps.Count == 0) return;
            _bpm = 0;
            _synced = false;
            _taps.Clear();
            _lastStepIndex = long.MinValue;
            _lastBeatIndex = long.MinValue;
            _hasStepped = false;
            _realignStep = true;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Recale le temps fort sans changer le tempo (ex. relance au début d'une mesure).</summary>
        public void Resync(long nowMs)
        {
            _originMs = nowMs;
            _lastStepIndex = long.MinValue;
            _lastBeatIndex = long.MinValue;
        }

        /// <summary>Horloge : lève <see cref="Beat"/> et (synchro active) <see cref="Step"/> au passage de chaque temps / pas.</summary>
        public void Update(long nowMs)
        {
            if (_bpm <= 0) return;
            var elapsed = Math.Max(0, nowMs - _originMs);

            var beatIndex = (long)Math.Floor(elapsed / BeatMs);
            if (beatIndex != _lastBeatIndex)
            {
                _lastBeatIndex = beatIndex;
                Beat?.Invoke(this, EventArgs.Empty);
            }

            if (!_synced) return;
            var stepIndex = (long)Math.Floor(elapsed / (BeatMs * _division));
            if (_realignStep)
            {
                _realignStep = false;
                _lastStepIndex = stepIndex;
                return;
            }
            if (stepIndex != _lastStepIndex)
            {
                _lastStepIndex = stepIndex;
                _lastStepMs = nowMs;
                _hasStepped = true;
                Step?.Invoke(this, EventArgs.Empty);
            }
        }

        public string FormatBpm()
        {
            return _bpm > 0 ? _bpm.ToString(_bpm % 1 == 0 ? "0" : "0.0") + " BPM" : "— BPM";
        }

        public static string DivisionName(double division)
        {
            if (division >= 2) return "2 temps";
            if (division >= 1) return "1 temps";
            if (division >= 0.5) return "½ temps";
            return "¼ temps";
        }
    }
}
