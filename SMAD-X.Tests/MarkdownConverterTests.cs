using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using SMADX.Converters;

namespace SMADX.Tests;

public class MarkdownConverterTests
{
    private static Match[] Matches(string text) => MarkdownConverter.InlinePattern.Matches(text).ToArray();

    [Theory]
    [InlineData("L'option DONT_REQ_PREAUTH est cochée.")]
    [InlineData("(TRUSTED_FOR_DELEGATION)")]
    [InlineData("The PASSWD_NOTREQD flag")]
    [InlineData("svc_sql et svc_web")]
    [InlineData("vuln_kerberos_properties_preauth_priv")]
    [InlineData("mon__nom__composé et a_b_c")]
    public void UnderscoresInsideWords_AreLiteral(string text)
    {
        Assert.DoesNotContain(Matches(text), m => m.Groups[7].Success || m.Groups[9].Success);
    }

    [Theory]
    [InlineData("un mot _en italique_ ici", 9, "en italique")]
    [InlineData("_italique_ en début de ligne", 9, "italique")]
    [InlineData("(_entre parenthèses_)", 9, "entre parenthèses")]
    [InlineData("un mot __en gras__ ici", 7, "en gras")]
    [InlineData("un mot *en italique* ici", 5, "en italique")]
    [InlineData("le flag `DONT_REQ_PREAUTH` en code", 11, "DONT_REQ_PREAUTH")]
    public void Emphasis_StillWorksAtWordBoundaries(string text, int group, string content)
    {
        var match = Assert.Single(Matches(text));
        Assert.True(match.Groups[group].Success);
        Assert.Equal(content, match.Groups[group + 1].Value);
    }

    [Fact]
    public void SpacedUnderscores_AreNotEmphasis()
    {
        Assert.Empty(Matches("a _ b _ c"));
    }

    private static StackPanel Render(string markdown) =>
        Assert.IsType<StackPanel>(Assert.IsType<MarkdownView>(new MarkdownConverter().Convert(markdown, typeof(object), null, CultureInfo.InvariantCulture)).Child);

    /// <summary>Le nombre de citations imbriquées dans ce contrôle (un encadré dont le contenu est rendu en Markdown).</summary>
    private static int QuoteDepth(Control control) => control switch
    {
        Border { Child: StackPanel inner } => 1 + QuoteDepth(inner),
        StackPanel panel => panel.Children.Select(QuoteDepth).DefaultIfEmpty(0).Max(),
        _ => 0
    };

    /// <summary>Le TextBlock le plus profond, dans le dernier encadré.</summary>
    private static TextBlock Innermost(Control control) => control switch
    {
        Border { Child: { } child } => Innermost(child),
        StackPanel panel => Innermost(panel.Children[^1]),
        _ => Assert.IsType<TextBlock>(control)
    };

    [Fact]
    public void NestedQuotes_StillRenderAsMarkdown()
    {
        var panel = Render("> Consigne\n> > **Attention**\n> > à la casse");

        Assert.Equal(2, QuoteDepth(panel));
        Assert.Equal("à la casse", string.Concat(Innermost(panel).Inlines!.OfType<Run>().Select(r => r.Text)));
    }

    /// <summary>
    /// Un énoncé piégé, deux lignes de milliers de « > » : chaque niveau rappelait le rendu, jusqu'à déborder la pile et
    /// fermer l'application. Au-delà de quelques niveaux, le reste est rendu en texte brut.
    /// </summary>
    [Fact]
    public void ThousandsOfNestedQuotes_StopAtTheMaximumDepth()
    {
        var quotes = new string('>', 10_000);
        var panel = Render($"{quotes} a\n{quotes} b");

        Assert.Equal(MarkdownConverter.MaxQuoteDepth, QuoteDepth(panel));
        var rest = new string('>', 10_000 - MarkdownConverter.MaxQuoteDepth - 1);
        Assert.Equal($"{rest} a\n{rest} b", Innermost(panel).Text);
    }

    [Fact]
    public void FormattedLine_KeepsItsInlines()
    {
        var block = Assert.IsType<TextBlock>(Assert.Single(Render("un mot **en gras** ici").Children));

        Assert.Equal(3, block.Inlines!.Count);
        Assert.Equal(FontWeight.Bold, Assert.IsType<Run>(block.Inlines[1]).FontWeight);
    }

    [Theory]
    [InlineData("le titre est **`<h1>Titre</h1>`**.", FontWeight.Bold)]
    [InlineData("le titre est *`<h1>Titre</h1>`*.", FontWeight.Normal)]
    public void CodeInsideEmphasis_IsCodeWithoutBackticks(string line, FontWeight weight)
    {
        var block = Assert.IsType<TextBlock>(Assert.Single(Render(line).Children));
        var runs = block.Inlines!.OfType<Run>().ToList();

        Assert.Equal("le titre est <h1>Titre</h1>.", string.Concat(runs.Select(r => r.Text)));
        var code = Assert.Single(runs, r => r.Text == "<h1>Titre</h1>");
        Assert.Contains("monospace", code.FontFamily.ToString());
        Assert.Equal(weight, code.FontWeight);
    }

    [Fact]
    public void EmphasisAroundCode_KeepsItsWords()
    {
        var block = Assert.IsType<TextBlock>(Assert.Single(Render("**lancez `git add` puis validez**").Children));
        var runs = block.Inlines!.OfType<Run>().ToList();

        Assert.Equal(["lancez ", "git add", " puis validez"], runs.Select(r => r.Text));
        Assert.All(runs, r => Assert.Equal(FontWeight.Bold, r.FontWeight));
    }

    /// <summary>Le texte d'un paragraphe et son code, dans les couleurs de chaque thème : jamais le gris clair du sombre sur le blanc.</summary>
    [Fact]
    public void EachTheme_HasItsOwnColors()
    {
        static (string Text, string Code) Colors(bool dark)
        {
            var block = Assert.IsType<TextBlock>(Assert.Single(new MarkdownConverter().Render("le titre `<h1>`", dark).Children));
            var runs = block.Inlines!.OfType<Run>().ToList();
            return (Hex(runs[0].Foreground), Hex(runs[1].Background));
        }

        static string Hex(IBrush? brush) => ((ISolidColorBrush)brush!).Color.ToUInt32().ToString("X8");

        Assert.Equal(("FFE0E0E0", "FF2D2D30"), Colors(dark: true));
        Assert.Equal(("FF1A1A1A", "FFF5F5F5"), Colors(dark: false));
    }

    [Fact]
    public void VeryLongLine_IsPlainText()
    {
        var line = "**gras** " + new string('x', MarkdownConverter.MaxInlineLength);
        var block = Assert.IsType<TextBlock>(Assert.Single(Render(line).Children));

        Assert.Equal(line, block.Text);
        Assert.True(block.Inlines is null or { Count: 0 });
    }

    /// <summary>
    /// Des lignes faites de « _a » isolés : chercher l'italique y est quadratique (une seconde par ligne de 60 000
    /// caractères). Chaque motif a un délai, le texte entier une seconde : le reste est rendu en texte brut, sans geler
    /// l'interface.
    /// </summary>
    [Fact]
    public void PathologicalLines_DoNotFreezeTheRendering()
    {
        var line = string.Concat(Enumerable.Repeat("_a ", 3_300));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var panel = Render(string.Join("\n", Enumerable.Repeat(line, 300)));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"rendu en {clock.Elapsed}");
        Assert.Equal(300, panel.Children.Count);
        Assert.Equal(line, Assert.IsType<TextBlock>(panel.Children[^1]).Text);
    }

    [Theory]
    [InlineData("|---|---|", true)]
    [InlineData("| --- | :---: |", true)]
    [InlineData("  |:--|--:|  ", true)]
    [InlineData("---|---", true)]
    [InlineData("\t|-|\t", true)]
    [InlineData("|---\t|", false)]
    [InlineData("| a | b |", false)]
    [InlineData("|", false)]
    [InlineData("| - x |", false)]
    [InlineData("| : |", true)]
    [InlineData("|| --- |", false)]
    public void TableSeparator_MeansWhatItMeantBefore(string line, bool separator)
    {
        Assert.Equal(separator, Regex.IsMatch(line, @"^\s*\|?\s*[-:]+[-| :]*\s*$"));
        Assert.Equal(separator, MarkdownConverter.TableSeparator.IsMatch(line));
    }

    [Fact]
    public void TableSeparator_IsLinearOnLongLines()
    {
        Assert.DoesNotMatch(MarkdownConverter.TableSeparator, "|-" + new string(' ', 200_000) + "x");
        Assert.DoesNotMatch(MarkdownConverter.TableSeparator, new string(' ', 200_000) + "x");
        Assert.DoesNotMatch(MarkdownConverter.TableSeparator, "|" + new string('-', 200_000) + "x");
    }
}
