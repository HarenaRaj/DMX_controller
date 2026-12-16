using System.Collections.Generic;
using System.Windows.Forms;

namespace HLight.Services
{
    /// <summary>
    /// Tous les raccourcis clavier au même endroit : utilisés par la fenêtre principale,
    /// affichés sur les boutons (scènes, animations, groupes, effets) et dans l'aide F1.
    /// </summary>
    public static class KeyboardShortcuts
    {
        public static readonly Keys[] GroupKeys = { Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0 };
        public static readonly Keys[] SceneKeys = { Keys.A, Keys.Z, Keys.E, Keys.R, Keys.T, Keys.Y, Keys.U, Keys.I, Keys.O, Keys.P };
        public static readonly Keys[] AnimationKeys = { Keys.Q, Keys.S, Keys.D, Keys.F, Keys.G, Keys.H, Keys.J, Keys.K, Keys.L, Keys.M };

        // Groupe avec lyres : rangée du haut pour la partie Couleurs, rangée du milieu pour les Lyres
        // (scènes ou animations selon l'onglet affiché)
        public static Keys[] ColorKeys => SceneKeys;
        public static Keys[] LyreKeys => AnimationKeys;

        // Animations globales : Ctrl + chiffre (1 à 0)
        public static Keys[] GlobalAnimationKeys => GroupKeys;

        public const Keys Help = Keys.F1;
        public const Keys DmxMonitor = Keys.Control | Keys.D;
        public const Keys DmxPatch = Keys.Control | Keys.P;
        public const Keys StageView = Keys.Control | Keys.E;
        public const Keys Settings = Keys.Control | Keys.Oemcomma;
        public const Keys Blackout = Keys.B;
        public const Keys PanicBlackout = Keys.Escape;
        public const Keys Rest = Keys.V;
        public const Keys GroupFlash = Keys.X;
        public const Keys GroupOff = Keys.C;
        public const Keys PauseAll = Keys.Space;
        public const Keys SelectAllLeds = Keys.W;
        public const Keys DeleteMarked = Keys.Delete;

        public static readonly IReadOnlyDictionary<EffectType, Keys> EffectKeys = new Dictionary<EffectType, Keys>
        {
            { EffectType.Chase, Keys.F5 },
            { EffectType.Rainbow, Keys.F6 },
            { EffectType.Strobe, Keys.F7 },
            { EffectType.Breathe, Keys.F8 },
        };
        public const Keys StopEffects = Keys.F9;

        // Lumière principale
        public const Keys MainLightCool = Keys.F2;
        public const Keys MainLightWarm = Keys.F3;
        public const Keys MainLightOff = Keys.F4;
        public const Keys MainLightUp = Keys.PageUp;
        public const Keys MainLightDown = Keys.PageDown;

        // Conducteur : GO = ligne suivante (avec son fondu), Début = ligne précédente
        public const Keys CueGo = Keys.End;
        public const Keys CueBack = Keys.Home;

        // Tempo : Entrée = tap, Maj+Entrée = synchro marche / arrêt
        public const Keys TapTempo = Keys.Enter;

        /// <summary>Nom affiché d'une touche : « 1 » pour D1, « Échap », « Espace », « F5 »...</summary>
        public static string KeyName(Keys key)
        {
            if (key >= Keys.D0 && key <= Keys.D9) return ((int)(key - Keys.D0)).ToString();
            switch (key)
            {
                case Keys.Escape: return "Échap";
                case Keys.Space: return "Espace";
                case Keys.Enter: return "Entrée";
                case Keys.PageUp: return "Page ↑";
                case Keys.PageDown: return "Page ↓";
                case Keys.Delete: return "Suppr";
                case Keys.End: return "Fin";
                case Keys.Home: return "Début";
                default: return key.ToString();
            }
        }

        /// <summary>Touche de l'élément n° <paramref name="index"/> (0 = premier), ou null au-delà de 10.</summary>
        public static string KeyName(Keys[] keys, int index)
        {
            return index >= 0 && index < keys.Length ? KeyName(keys[index]) : null;
        }

        public sealed class Entry
        {
            /// <summary>Touches : « Ctrl+Z » (touches enfoncées ensemble), « Ctrl+Y / Ctrl+Maj+Z » (au choix).</summary>
            public string Keys { get; }
            public string Description { get; }
            public Entry(string keys, string description)
            {
                Keys = keys;
                Description = description;
            }
        }

        public sealed class Section
        {
            public string Title { get; }
            public IReadOnlyList<Entry> Entries { get; }
            public Section(string title, params Entry[] entries)
            {
                Title = title;
                Entries = entries;
            }
        }

        private static string keys(Keys[] list) => KeyName(list[0]) + " … " + KeyName(list[list.Length - 1]);

        /// <summary>Contenu de l'aide F1.</summary>
        public static IReadOnlyList<Section> HelpSections => new[]
        {
            new Section("Général",
                new Entry("F1", "Afficher cette aide"),
                new Entry("Ctrl+N", "Nouveau show"),
                new Entry("Ctrl+O", "Ouvrir un show"),
                new Entry("Ctrl+S", "Enregistrer"),
                new Entry("Ctrl+Maj+S", "Enregistrer sous"),
                new Entry("Ctrl+Z", "Annuler"),
                new Entry("Ctrl+Y", "Rétablir (ou Ctrl+Maj+Z)"),
                new Entry("Ctrl+D", "Moniteur DMX : les 512 canaux et leur valeur en temps réel"),
                new Entry("Ctrl+P", "Patch DMX : conflits d'adresses, adressage automatique"),
                new Entry("Ctrl+E", "Visualiseur de la scène : projecteurs et faisceaux en 3D, pour préparer sans le matériel"),
                new Entry("Ctrl+,", "Paramètres : interface DMX (port, vitesse), sauvegarde automatique"),
                new Entry("Ctrl+L", "Show verrouillé : plus aucune modification, seulement les commandes live (encore : déverrouiller, avec confirmation)")),
            new Section("Sortie",
                new Entry(KeyName(Blackout), "Blackout : activer / désactiver"),
                new Entry(KeyName(PanicBlackout), "Blackout immédiat"),
                new Entry(KeyName(Rest), "Fondu au noir : éteindre progressivement, lyres à Pan 0 / Tilt 0 à pleine vitesse (encore : tout revient)")),
            new Section("Groupes",
                new Entry(keys(GroupKeys), "Sélectionner le groupe 1 à 10 (numéro affiché à côté du nom)"),
                new Entry(KeyName(GroupFlash), "Maintenir : flash du groupe sélectionné"),
                new Entry(KeyName(GroupOff), "Éteindre le groupe sélectionné (bouton OFF)"),
                new Entry("Maj+" + KeyName(GroupOff), "Éteindre tous les groupes"),
                new Entry(KeyName(PauseAll), "Suspendre animations et lectures auto")),
            new Section("Animations globales (bande au-dessus des faders)",
                new Entry("Ctrl+" + keys(GlobalAnimationKeys), "Rappeler l'animation globale 1 à 10 : tous les groupes et les deux tempos d'un coup, avec son fondu"),
                new Entry("Ctrl+Maj+" + keys(GlobalAnimationKeys), "Rappeler l'animation globale 1 à 10 sans fondu (instantané)"),
                new Entry("Ctrl+Clic", "Sur une animation globale : la rappeler sans fondu"),
                new Entry("Double-clic", "Sur une animation globale : la renommer"),
                new Entry("Clic droit", "Sur une animation globale : fondu, conducteur, remplacer par l'état actuel, déplacer, supprimer")),
            new Section("Conducteur (à gauche des animations globales)",
                new Entry(KeyName(CueGo), "GO : ligne suivante du conducteur, avec son fondu"),
                new Entry(KeyName(CueBack), "Revenir à la ligne précédente"),
                new Entry("Maj+" + KeyName(CueGo), "GO sans fondu (instantané)")),
            new Section("Scènes et animations du groupe sélectionné",
                new Entry(keys(SceneKeys), "Scène 1 à 10 de la page affichée (arrête l'animation, la lecture auto et les effets du groupe)"),
                new Entry("Maj+" + KeyName(SceneKeys[0]), "Maintenir : flash de la scène"),
                new Entry(keys(AnimationKeys), "Lancer l'animation 1 à 10 depuis le pas 1 (vitesse et fondu par défaut)"),
                new Entry(keys(ColorKeys), "Groupe avec lyres : scène (ou animation, onglet Animations affiché) 1 à 10 des Couleurs"),
                new Entry(keys(LyreKeys), "Groupe avec lyres : scène (ou animation, onglet Animations affiché) 1 à 10 des Lyres"),
                new Entry("Ctrl+Clic", "Sur des scènes ou des animations : en sélectionner plusieurs"),
                new Entry(KeyName(DeleteMarked), "Supprimer les scènes et animations sélectionnées"),
                new Entry("Clic droit", "Sur une liste : supprimer, vider les scènes ou les animations (Couleurs ou Lyres)"),
                new Entry(KeyName(TapTempo), "Pendant l'enregistrement d'une animation (« + ») : valider"),
                new Entry("Retour arrière", "Pendant l'enregistrement : retirer le dernier pas")),
            new Section("Lumière principale",
                new Entry(KeyName(MainLightCool), "Blanc froid"),
                new Entry(KeyName(MainLightWarm), "Blanc chaud"),
                new Entry(KeyName(MainLightOff), "Éteindre"),
                new Entry(KeyName(MainLightUp) + " / " + KeyName(MainLightDown), "Intensité + / − 10 %")),
            new Section("Tempo",
                new Entry(KeyName(TapTempo), "Tap tempo : taper en rythme (2 fois ou plus) ; 1 tap recale le temps fort"),
                new Entry("Maj+" + KeyName(TapTempo), "Synchro tempo : marche / arrêt")),
            new Section("Effets",
                new Entry(KeyName(EffectKeys[EffectType.Chase]), "Chenillard"),
                new Entry(KeyName(EffectKeys[EffectType.Rainbow]), "Arc-en-ciel"),
                new Entry(KeyName(EffectKeys[EffectType.Strobe]), "Stroboscope"),
                new Entry(KeyName(EffectKeys[EffectType.Breathe]), "Respiration"),
                new Entry(KeyName(StopEffects), "Arrêter tous les effets")),
            new Section("LED et souris",
                new Entry(KeyName(SelectAllLeds), "Sélectionner toutes les LED"),
                new Entry("Clic", "Sélectionner une LED"),
                new Entry("Ctrl+Clic", "Ajouter / retirer une LED de la sélection"),
                new Entry("Glisser", "Sur une LED : déplacer la sélection ; dans le vide : sélection rectangulaire"),
                new Entry("Maj+Clic", "Maintenu sur une scène : flash de la scène"),
                new Entry("Clic droit", "Sur une LED : ajouter à un groupe, lumière principale, supprimer")),
        };
    }
}
