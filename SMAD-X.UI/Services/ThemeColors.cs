using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace SMADX.Services
{
    /// <summary>
    /// Les couleurs d'état de la suite (vert, orange, jaune, bleu, rouge, violet, gris) dans chaque thème. Les teintes
    /// vives d'origine sont faites pour le fond sombre : sur fond blanc, elles tombent sous 3:1 de contraste et se lisent
    /// mal. En thème clair, chacune prend une teinte plus foncée de la même famille (4,5:1 au moins sur blanc) ; en thème
    /// sombre, une couleur trop foncée pour le fond sombre (un rouge brique, un vert ou un bleu profonds) prend une teinte
    /// plus claire. Les pinceaux de <see cref="Text"/> changent de couleur quand le thème change, sans rien recréer.
    /// </summary>
    public static class ThemeColors
    {
        // La teinte claire de chaque couleur vive de la suite ; une couleur absente est déjà lisible sur fond blanc
        private static readonly Dictionary<string, string> LightOf = new(StringComparer.OrdinalIgnoreCase)
        {
            // vert
            ["#27AE60"] = "#1A7F37", ["#2EA043"] = "#1A7F37", ["#3FB950"] = "#1A7F37", ["#57AB5A"] = "#1A7F37",
            ["#81C784"] = "#1A7F37", ["#7FFF9A"] = "#1A7F37", ["#107C10"] = "#107C10",
            // orange
            ["#E67E22"] = "#BC4C00", ["#E0823D"] = "#BC4C00", ["#D35400"] = "#BC4C00", ["#FFB347"] = "#BC4C00",
            ["#E65100"] = "#BC4C00",
            // jaune
            ["#D4AC0D"] = "#9A6700", ["#D29922"] = "#9A6700", ["#E3A21A"] = "#9A6700", ["#F39C12"] = "#9A6700",
            ["#F2CC60"] = "#9A6700", ["#FFB300"] = "#9A6700", ["#D08000"] = "#9A6700", ["#FFCC80"] = "#9A6700",
            ["#F1C40F"] = "#9A6700",
            // bleu
            ["#2E86C1"] = "#0969DA", ["#539BF5"] = "#0969DA", ["#58A6FF"] = "#0969DA", ["#4A9EFF"] = "#0969DA",
            ["#4C9AFF"] = "#0969DA", ["#4FC3F7"] = "#0969DA", ["#3498DB"] = "#0969DA", ["#5BB8FF"] = "#0969DA", ["#7DD3FC"] = "#0969DA",
            // rouge
            ["#E5534B"] = "#CF222E", ["#E74C3C"] = "#CF222E", ["#FF7B72"] = "#CF222E", ["#FF6B6B"] = "#CF222E",
            ["#EF9A9A"] = "#CF222E", ["#F85149"] = "#CF222E", ["#FF7EB3"] = "#BF3989",
            // violet, rose, cyan
            ["#B083F0"] = "#8250DF", ["#BC8CFF"] = "#8250DF", ["#BB86FC"] = "#8250DF", ["#C9A0FF"] = "#8250DF",
            ["#D2A8FF"] = "#8250DF", ["#8764B8"] = "#8250DF", ["#E040FB"] = "#BF3989", ["#DB61A2"] = "#BF3989",
            ["#39C5CF"] = "#1B7C83",
            // gris
            ["#7F8C8D"] = "#57606A", ["#768390"] = "#57606A", ["#95A5A6"] = "#57606A", ["#8B949E"] = "#57606A",
            ["#888888"] = "#57606A", ["#AAAAAA"] = "#57606A", ["#9AA5B4"] = "#57606A", ["#767676"] = "#57606A"
        };

        // La teinte sombre des couleurs trop foncées pour le fond sombre (moins de 4,5:1 sur une carte) ; une couleur
        // absente s'y lit déjà
        private static readonly Dictionary<string, string> DarkOf = new(StringComparer.OrdinalIgnoreCase)
        {
            ["#2EA043"] = "#3FB950", ["#107C10"] = "#3FB950", ["#1A7F37"] = "#3FB950",
            ["#D35400"] = "#F0883E", ["#BC4C00"] = "#F0883E", ["#E65100"] = "#F0883E",
            ["#9A6700"] = "#D29922",
            ["#0969DA"] = "#58A6FF", ["#0078D7"] = "#58A6FF", ["#2E86C1"] = "#58A6FF",
            ["#E5534B"] = "#FF7B72", ["#E74C3C"] = "#FF7B72", ["#C0392B"] = "#FF7B72", ["#A4262C"] = "#FF7B72",
            ["#CF222E"] = "#FF7B72",
            ["#8764B8"] = "#BC8CFF", ["#8250DF"] = "#BC8CFF",
            ["#768390"] = "#8B949E", ["#57606A"] = "#8B949E", ["#7F8C8D"] = "#8B949E"
        };

        // Un pinceau par couleur et opacité, partagé : une propriété calculée à chaque lecture n'en crée pas de nouveau
        private static readonly Dictionary<(Color Dark, double Opacity), SolidColorBrush> Live = new();
        private static bool _hooked;

        /// <summary>Vrai si l'application est en thème sombre (aussi sans application : la suite démarre en sombre).</summary>
        public static bool IsDark => Application.Current is not { } app || app.ActualThemeVariant != ThemeVariant.Light;

        /// <summary>La teinte lisible sur fond blanc de cette couleur : la même si elle l'est déjà. L'opacité est gardée.</summary>
        public static Color Light(Color color) => Swap(LightOf, color);

        /// <summary>La teinte lisible sur fond sombre de cette couleur : la même si elle l'est déjà. L'opacité est gardée.</summary>
        public static Color Dark(Color color) => Swap(DarkOf, color);

        private static Color Swap(Dictionary<string, string> shades, Color color)
        {
            var rgb = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            if (!shades.TryGetValue(rgb, out var shade)) return color;
            var c = Color.Parse(shade);
            return Color.FromArgb(color.A, c.R, c.G, c.B);
        }

        /// <summary>La couleur dans le thème donné : sa teinte claire en sombre, sa teinte foncée en clair.</summary>
        public static Color For(Color color, bool isDark) => isDark ? Dark(color) : Light(color);

        /// <summary>
        /// Un texte ou un trait de cette couleur (« #27AE60 », ou « #263FB950 » avec opacité) : lisible en thème sombre
        /// comme en clair. Le pinceau suit les changements de thème.
        /// </summary>
        public static IBrush Text(string color) => Track(Color.Parse(color), 1);

        /// <summary>Un fond pâle de cette couleur (<paramref name="opacity"/> de 0 à 1), qui suit le thème.</summary>
        public static IBrush Tint(string color, double opacity) => Track(Color.Parse(color), opacity);

        /// <summary>
        /// Le fond d'une pastille au texte blanc : la teinte foncée dans les deux thèmes, car le blanc ne se lit pas non
        /// plus sur un orange ou un jaune vif.
        /// </summary>
        public static IBrush Fill(string color) => new ImmutableSolidColorBrush(Light(Color.Parse(color)));

        private static SolidColorBrush Track(Color dark, double opacity)
        {
            Hook();
            lock (Live)
            {
                if (!Live.TryGetValue((dark, opacity), out var brush))
                    Live[(dark, opacity)] = brush = new SolidColorBrush(For(dark, IsDark), opacity);
                return brush;
            }
        }

        private static void Hook()
        {
            if (_hooked || Application.Current is not { } app) return;
            _hooked = true;
            app.ActualThemeVariantChanged += (_, _) =>
            {
                var dark = IsDark;
                lock (Live)
                    foreach (var ((color, _), brush) in Live)
                        brush.Color = For(color, dark);
            };
        }
    }
}
