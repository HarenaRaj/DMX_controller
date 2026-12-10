using HLight.Models.Show;
using System;
using System.Collections.Generic;

namespace HLight.Services
{
    /// <summary>
    /// Annuler / Rétablir sur le show courant. Chaque modification signalée par
    /// <see cref="ShowStore.Changed"/> enregistre un instantané du document (copie complète :
    /// un show pèse quelques dizaines de Ko). Annuler remet l'instantané précédent.
    /// </summary>
    public sealed class UndoHistory
    {
        public const int MaxSteps = 100;

        /// <summary>
        /// Deux modifications identiques rapprochées (frappe d'un nom, flèches d'une adresse...)
        /// forment une seule étape.
        /// </summary>
        public static readonly TimeSpan MergeWindow = TimeSpan.FromMilliseconds(1500);

        private sealed class Step
        {
            public ShowDocument Snapshot;
            public long Version;
            public string Description;
        }

        private readonly ShowStore _store;
        private readonly Func<DateTime> _clock;
        private readonly List<Step> _undo = new List<Step>();
        private readonly List<Step> _redo = new List<Step>();

        private ShowDocument _current;
        private long _currentVersion;
        private long _savedVersion;
        private long _nextVersion;
        private bool _restoring;
        private string _lastDescription;
        private DateTime _lastChangeTime;

        /// <summary>Les possibilités Annuler / Rétablir ont changé (menu à mettre à jour).</summary>
        public event EventHandler Changed;

        public UndoHistory(ShowStore store, Func<DateTime> clock = null)
        {
            _store = store;
            _clock = clock ?? (() => DateTime.UtcNow);
            _store.Changed += store_Changed;
            _store.DocumentLoaded += (s, e) => Reset();
            _store.Saved += (s, e) => _savedVersion = _currentVersion;
            Reset();
        }

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;
        public string UndoDescription => CanUndo ? _undo[_undo.Count - 1].Description : null;
        public string RedoDescription => CanRedo ? _redo[_redo.Count - 1].Description : null;

        /// <summary>Oublie l'historique : le document actuel devient le point de départ.</summary>
        public void Reset()
        {
            _undo.Clear();
            _redo.Clear();
            _current = ShowSerializer.Clone(_store.Document);
            _currentVersion = ++_nextVersion;
            _savedVersion = _store.IsDirty ? 0 : _currentVersion;
            _lastDescription = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void store_Changed(string description)
        {
            if (_restoring) return;

            var now = _clock();
            var snapshot = ShowSerializer.Clone(_store.Document);
            var merge = _undo.Count > 0
                && _redo.Count == 0
                && description != null
                && description == _lastDescription
                && now - _lastChangeTime <= MergeWindow
                && _currentVersion != _savedVersion; // ne jamais effacer l'état enregistré

            if (!merge)
            {
                _undo.Add(new Step { Snapshot = _current, Version = _currentVersion, Description = description });
                if (_undo.Count > MaxSteps) _undo.RemoveAt(0);
                _redo.Clear();
            }

            _current = snapshot;
            _currentVersion = ++_nextVersion;
            _lastDescription = description;
            _lastChangeTime = now;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Annule la dernière action. Renvoie sa description, ou null s'il n'y a rien à annuler.</summary>
        public string Undo()
        {
            return move(_undo, _redo);
        }

        /// <summary>Rétablit la dernière action annulée. Renvoie sa description, ou null.</summary>
        public string Redo()
        {
            return move(_redo, _undo);
        }

        private string move(List<Step> from, List<Step> to)
        {
            if (from.Count == 0) return null;

            var step = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            to.Add(new Step { Snapshot = _current, Version = _currentVersion, Description = step.Description });

            _current = step.Snapshot;
            _currentVersion = step.Version;
            _lastDescription = null; // la prochaine modification ouvre une nouvelle étape

            _restoring = true;
            try
            {
                _store.RestoreSnapshot(ShowSerializer.Clone(_current), isDirty: _currentVersion != _savedVersion);
            }
            finally
            {
                _restoring = false;
            }
            Changed?.Invoke(this, EventArgs.Empty);
            return step.Description;
        }
    }
}
