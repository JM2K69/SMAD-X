// Le contraste des textes dans un thème, vérifié sur les fenêtres que capturent les outils (inclus par chacun d'eux).
// SMAX_THEME=light : chaque fenêtre capturée, déjà affichée en sombre, passe au thème clair comme après un clic sur
// « Thème » ; ses textes trop pâles sur leur fond sont listés. SMAX_THEME=dark : le chemin inverse.
// Seuil WCAG : 4,5:1 pour un texte courant, 3:1 pour un grand texte (24 px, ou 18,66 px en gras) et un texte d'exemple.
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

static class ThemeCheck
{
    private static readonly string? Theme = Environment.GetEnvironmentVariable("SMAX_THEME");

    /// <summary>Vrai si une vérification est demandée.</summary>
    public static bool Enabled => Theme is "light" or "dark";

    /// <summary>
    /// La fenêtre affichée passe de l'autre thème à celui demandé, puis ses textes sont comparés à leur fond ; chaque
    /// texte trop pâle est écrit sur la sortie, préfixé de « CONTRASTE ».
    /// </summary>
    public static void Apply(Window window, Action pump, string name)
    {
        if (!Enabled) return;
        var target = Theme == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
        var app = Application.Current!;
        app.RequestedThemeVariant = target == ThemeVariant.Light ? ThemeVariant.Dark : ThemeVariant.Light;
        pump();
        app.RequestedThemeVariant = target;
        pump();
        foreach (var line in LowContrast(window, target == ThemeVariant.Dark))
            Console.WriteLine($"CONTRASTE {name} | {line}");
    }

    /// <summary>Les textes visibles dont le contraste avec leur fond est sous le seuil.</summary>
    public static IEnumerable<string> LowContrast(Visual root, bool dark)
    {
        foreach (var visual in root.GetVisualDescendants().Prepend(root))
        {
            if (visual is not Control control || !control.IsEffectivelyVisible || !control.IsEffectivelyEnabled
                || control.Bounds.Width < 1 || control.Bounds.Height < 1)
                continue;
            var placeholder = control.Name is { } n && (n.Contains("Watermark") || n.Contains("Placeholder"));
            foreach (var piece in Pieces(control))
            {
                if (string.IsNullOrWhiteSpace(piece.Text) || piece.Foreground is not ISolidColorBrush fg) continue;
                var back = Background(control, piece.Background, dark);
                var front = Blend(WithOpacity(fg.Color, fg.Opacity * Opacity(control)), back);
                var ratio = Contrast(front, back);
                var large = piece.Size >= 24 || (piece.Size >= 18.66 && piece.Weight >= FontWeight.SemiBold);
                var minimum = large || placeholder ? 3.0 : 4.5;
                if (ratio < minimum)
                    yield return $"{ratio:0.0}:1 (min {minimum:0.0}) | {Hex(front)} sur {Hex(back)} | {Where(control)} | « {Short(piece.Text)} »";
            }
        }
    }

    private readonly record struct Piece(string? Text, IBrush? Foreground, IBrush? Background, double Size, FontWeight Weight);

    private static IEnumerable<Piece> Pieces(Control control)
    {
        switch (control)
        {
            case TextBlock block when block.Inlines is { Count: > 0 } inlines:
                foreach (var run in inlines.OfType<Run>())
                    yield return new Piece(run.Text,
                        run.IsSet(TextElement.ForegroundProperty) ? run.Foreground : block.Foreground,
                        run.IsSet(TextElement.BackgroundProperty) ? run.Background : null,
                        run.IsSet(TextElement.FontSizeProperty) ? run.FontSize : block.FontSize,
                        run.IsSet(TextElement.FontWeightProperty) ? run.FontWeight : block.FontWeight);
                break;
            case TextBlock block:
                yield return new Piece(block.Text, block.Foreground, null, block.FontSize, block.FontWeight);
                break;
            case TextPresenter presenter:
                yield return new Piece(presenter.Text, presenter.Foreground, null, presenter.FontSize, presenter.FontWeight);
                break;
        }
    }

    /// <summary>Le fond sous le texte : les fonds de ses ancêtres, du plus proche au premier opaque, superposés.</summary>
    private static Color Background(Control control, IBrush? own, bool dark)
    {
        var layers = new List<Color>();
        void Add(IBrush? brush)
        {
            if (brush is ISolidColorBrush solid) layers.Add(WithOpacity(solid.Color, solid.Opacity));
            // Un dégradé : la moyenne de ses couleurs
            else if (brush is IGradientBrush { GradientStops.Count: > 0 } gradient)
            {
                var stops = gradient.GradientStops;
                byte Mean(Func<Color, byte> part) => (byte)Math.Round(stops.Average(s => (double)part(s.Color)));
                layers.Add(WithOpacity(Color.FromArgb(Mean(c => c.A), Mean(c => c.R), Mean(c => c.G), Mean(c => c.B)), gradient.Opacity));
            }
        }
        Add(own);
        foreach (var visual in control.GetSelfAndVisualAncestors())
        {
            if (layers.Count > 0 && layers[^1].A == 255) break;
            Add(visual switch
            {
                TextBlock t => t.Background,
                Border b => b.Background,
                Panel p => p.Background,
                ContentPresenter c => c.Background,
                TemplatedControl t => t.Background,
                _ => null
            });
        }
        var result = dark ? Color.FromRgb(0x1E, 0x1E, 0x1E) : Colors.White;
        for (var i = layers.Count - 1; i >= 0; i--) result = Blend(layers[i], result);
        return result;
    }

    private static double Opacity(Visual visual) => visual.GetSelfAndVisualAncestors().Aggregate(1.0, (o, v) => o * v.Opacity);

    private static Color WithOpacity(Color color, double opacity) =>
        Color.FromArgb((byte)Math.Round(color.A * Math.Clamp(opacity, 0, 1)), color.R, color.G, color.B);

    private static Color Blend(Color top, Color under)
    {
        var a = top.A / 255.0;
        byte Mix(byte t, byte u) => (byte)Math.Round(t * a + u * (1 - a));
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte c)
        {
            var s = c / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        var (l1, l2) = (Luminance(a), Luminance(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static string Short(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length > 50 ? line[..50] + "…" : line;
    }

    /// <summary>Le contrôle, par son type et le premier nom de ses ancêtres.</summary>
    private static string Where(Control control)
    {
        var named = control.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => !string.IsNullOrEmpty(c.Name) && !c.Name.StartsWith("PART_"));
        var self = string.IsNullOrEmpty(control.Name) ? control.GetType().Name : $"{control.GetType().Name}#{control.Name}";
        return named is null || named == control ? self : $"{self} dans {named.GetType().Name} {named.Name}";
    }
}
