using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HLight.Services
{
    /// <summary>
    /// Gestionnaire d'erreurs global : une erreur imprévue n'arrête jamais HLight en plein show.
    ///  - interface (clic, minuteries, boucle de sortie...) : l'erreur est notée dans le journal
    ///    (<see cref="AppLog"/>) et signalée dans la barre de statut, l'application continue ;
    ///  - threads de fond : idem (App.config garde le processus en vie, legacyUnhandledExceptionPolicy) ;
    ///  - si Windows arrête quand même le processus, une copie de secours du show est écrite avant
    ///    (proposée au redémarrage).
    /// <see cref="Run"/> isole une étape : son erreur n'empêche pas les suivantes (boucle de sortie DMX).
    /// </summary>
    public static class ErrorHandler
    {
        private static SynchronizationContext _ui;
        private static int _emergencySaved;

        /// <summary>Nombre d'erreurs attrapées depuis le démarrage.</summary>
        public static int ErrorCount => _errorCount;
        private static int _errorCount;

        /// <summary>À appeler au tout début de Main, avant de créer la moindre fenêtre.</summary>
        public static void Install()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Report("Interface", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                Report("Tâche de fond", e.Exception);
                e.SetObserved();
            };
        }

        /// <summary>Fenêtre principale créée : les erreurs des threads de fond s'affichent sur le thread de l'interface.</summary>
        public static void AttachUi()
        {
            _ui = SynchronizationContext.Current;
        }

        /// <summary>Erreur attrapée : journal, puis message dans la barre de statut (une fois par erreur répétée).</summary>
        public static void Report(string where, Exception ex)
        {
            if (ex == null) return;
            Interlocked.Increment(ref _errorCount);
            if (!AppLog.Error(where, ex)) return;
            notify($"Erreur interne ({where.ToLowerInvariant()}) : {ex.Message} · HLight continue, détails dans le journal (Aide)");
        }

        /// <summary>
        /// Exécute une étape ; une erreur est notée et signalée sans interrompre l'appelant.
        /// Renvoie false si l'étape a échoué.
        /// </summary>
        public static bool Run(string where, Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception ex) when (!(ex is ThreadAbortException))
            {
                Report(where, ex);
                return false;
            }
        }

        private static void notify(string message)
        {
            try
            {
                var ui = _ui;
                if (ui == null) return;
                if (SynchronizationContext.Current == ui) StatusNotifier.Show(message, isError: true);
                else ui.Post(_ => StatusNotifier.Show(message, isError: true), null);
            }
            catch (Exception)
            {
                // Fenêtre en cours de fermeture : le journal suffit
            }
        }

        private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var ex = e.ExceptionObject as Exception ?? new Exception(Convert.ToString(e.ExceptionObject));
            Interlocked.Increment(ref _errorCount);
            AppLog.Error(e.IsTerminating ? "Erreur fatale" : "Thread de fond", ex, fatal: e.IsTerminating);
            if (e.IsTerminating)
            {
                emergencySave();
                return;
            }
            notify($"Erreur interne (thread de fond) : {ex.Message} · HLight continue, détails dans le journal (Aide)");
        }

        /// <summary>Le processus va s'arrêter : copie de secours des modifications non enregistrées.</summary>
        private static void emergencySave()
        {
            if (Interlocked.Exchange(ref _emergencySaved, 1) == 1) return;
            try
            {
                var store = ShowStore.Current;
                if (!store.IsDirty) return;
                store.WriteAutosave();
                AppLog.Info($"Copie de secours du show écrite avant l'arrêt : {store.AutosavePath}");
            }
            catch (Exception ex)
            {
                AppLog.Error("Copie de secours avant l'arrêt", ex, fatal: true);
            }
        }
    }
}
