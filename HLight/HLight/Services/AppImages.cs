using HLight.Enums;
using System.Drawing;

namespace HLight.Services
{
    /// <summary>
    /// Images de l'application chargées une seule fois et partagées.
    /// Chaque accès à <c>Properties.Resources.X</c> décode une nouvelle copie de l'image :
    /// coûteux quand on crée beaucoup de contrôles, et le cache des icônes du thème sombre
    /// (<see cref="ThemeManager.Icon"/>) ne pouvait jamais resservir. Ne pas libérer ces images.
    /// </summary>
    public static class AppImages
    {
        private static Image _add, _delete, _play, _pause, _lpc007, _lpc007h, _beamWash7;

        public static Image Add => _add ?? (_add = Properties.Resources.Add);
        public static Image Delete => _delete ?? (_delete = Properties.Resources.Delete);
        public static Image Play => _play ?? (_play = Properties.Resources.Play);
        public static Image Pause => _pause ?? (_pause = Properties.Resources.Pause);
        public static Image Lpc007 => _lpc007 ?? (_lpc007 = Properties.Resources.lpc007);
        public static Image Lpc007H => _lpc007h ?? (_lpc007h = Properties.Resources.lpc007h);
        public static Image BeamWash7 => _beamWash7 ?? (_beamWash7 = Properties.Resources.beamwash7);

        /// <summary>Photo du projecteur selon son modèle.</summary>
        public static Image Fixture(LedType type)
        {
            switch (type)
            {
                case LedType.LPC007: return Lpc007;
                case LedType.BeamWash7:
                case LedType.BeamWash7Hsi: return BeamWash7;
                default: return Lpc007H;
            }
        }
    }
}
