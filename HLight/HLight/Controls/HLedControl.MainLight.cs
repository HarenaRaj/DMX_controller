using HLight.Enums;
using HLight.Models;
using System;
using HLight.Services;
using System.Drawing;

namespace HLight
{
    /// <summary>
    /// Couche « lumière principale » (<see cref="Services.LiveMainLights"/>) : sous les flashs,
    /// au-dessus des effets et des valeurs de la LED (scènes, animations, faders).
    /// Le passage d'un état à l'autre (froid, chaud, éteint) est fondu ; l'intensité suit
    /// le fader sans retard.
    /// </summary>
    public partial class HLedControl
    {
        // Indices des tableaux de la couche principale
        private const int MainRed = 0, MainGreen = 1, MainBlue = 2, MainDimmer = 3;

        private bool _mainActive;
        private readonly double[] _mainFrom = new double[4];
        private readonly double[] _mainTo = new double[4];
        private readonly int[] _mainCurrent = new int[4];
        private long _mainStartMs;
        private int _mainFadeMs;
        private int _mainLevel = 255;

        public bool IsMainLight => _mainActive;

        /// <summary>
        /// La LED est (ou reste) lumière principale : couleur <paramref name="color"/>, allumée ou non,
        /// à l'intensité <paramref name="level"/> (0 à 255). La première fois, le fondu part de ce que
        /// la LED affichait.
        /// </summary>
        public void SetMainLight(Color color, bool on, int level, int fadeMs, long nowMs)
        {
            var withDimmer = hasDimmer();
            var target = new double[4];
            // Avec Dimmer : la couleur reste, le Dimmer s'éteint. Sans Dimmer : rouge, vert, bleu à 0.
            var colorFactor = on || withDimmer ? 1.0 : 0.0;
            target[MainRed] = color.R * colorFactor;
            target[MainGreen] = color.G * colorFactor;
            target[MainBlue] = color.B * colorFactor;
            target[MainDimmer] = on ? 255 : 0;

            if (!_mainActive)
            {
                // Départ du fondu : la sortie actuelle de la LED (scène, effet...)
                var current = baseColor();
                _mainFrom[MainRed] = current.R;
                _mainFrom[MainGreen] = current.G;
                _mainFrom[MainBlue] = current.B;
                _mainFrom[MainDimmer] = withDimmer ? getEffectiveValue(ChannelType.Dimmer) : 255;
                Array.Copy(target, _mainTo, 4);
                _mainStartMs = nowMs;
                _mainFadeMs = fadeMs;
                _mainActive = true;
            }
            else if (!sameTarget(target))
            {
                // Nouvel état : le fondu repart d'où il en est (même au milieu d'un fondu)
                for (int i = 0; i < 4; i++)
                {
                    _mainFrom[i] = mainValueAt(i, nowMs);
                }
                Array.Copy(target, _mainTo, 4);
                _mainStartMs = nowMs;
                _mainFadeMs = fadeMs;
            }

            for (int i = 0; i < 4; i++)
            {
                _mainCurrent[i] = ClampDmx((int)Math.Round(mainValueAt(i, nowMs)));
            }
            _mainLevel = Math.Max(0, Math.Min(255, level));
        }

        /// <summary>La LED n'est plus principale : elle revient à ses scènes, animations et effets.</summary>
        public void ClearMainLight()
        {
            _mainActive = false;
        }

        /// <summary>Valeur de sortie imposée par la lumière principale pour ce canal, si la LED en fait partie.</summary>
        private bool tryGetMainLightValue(LedChannel outputChannel, out int value)
        {
            value = 0;
            if (!_mainActive) return false;

            switch (outputChannel.Type)
            {
                case ChannelType.Red:
                case ChannelType.Green:
                case ChannelType.Blue:
                    var index = outputChannel.Type == ChannelType.Red ? MainRed
                        : outputChannel.Type == ChannelType.Green ? MainGreen
                        : MainBlue;
                    value = _mainCurrent[index];
                    if (!hasDimmer()) value = value * _mainLevel / 255;
                    return true;
                case ChannelType.Dimmer:
                    value = _mainCurrent[MainDimmer] * _mainLevel / 255;
                    return true;
                case ChannelType.Hue:
                case ChannelType.Saturation:
                    // Mode HSI : la teinte de la lumière principale en teinte / saturation
                    var color = Color.FromArgb(_mainCurrent[MainRed], _mainCurrent[MainGreen], _mainCurrent[MainBlue]);
                    LedColors.ToHueSaturation(color, out var hue, out var saturation);
                    value = outputChannel.Type == ChannelType.Hue ? hue : saturation;
                    return true;
                case ChannelType.Strobe:
                case ChannelType.SetProgram:
                case ChannelType.Speed:
                case ChannelType.ColorMacro:
                case ChannelType.Effect:
                case ChannelType.White:
                case ChannelType.ColorTemperature:
                    // Lumière fixe : pas de stroboscope ni de programme interne ;
                    // la teinte vient de rouge / vert / bleu, le blanc la fausserait
                    value = 0;
                    return true;
                default:
                    return false;
            }
        }

        private double mainValueAt(int index, long nowMs)
        {
            if (_mainFadeMs <= 0) return _mainTo[index];
            var progress = (nowMs - _mainStartMs) / (double)_mainFadeMs;
            if (progress >= 1) return _mainTo[index];
            if (progress <= 0) return _mainFrom[index];
            return _mainFrom[index] + (_mainTo[index] - _mainFrom[index]) * progress;
        }

        private bool sameTarget(double[] target)
        {
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(target[i] - _mainTo[i]) > 0.01) return false;
            }
            return true;
        }
    }
}
