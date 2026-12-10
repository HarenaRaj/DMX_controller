using System;

namespace HLight.Services
{
    /// <summary>
    /// Messages pour la barre de statut, à la place des boîtes de dialogue
    /// qui bloqueraient l'interface pendant un show.
    /// </summary>
    public static class StatusNotifier
    {
        /// <summary>Texte du message, et true s'il s'agit d'une erreur / d'un avertissement.</summary>
        public static event Action<string, bool> MessageShown;

        public static void Show(string text, bool isError = false)
        {
            MessageShown?.Invoke(text, isError);
        }
    }
}
