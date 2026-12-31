using OfficeIMO;
using OfficeIMO.Markdown;
using SMADX.Services;

namespace SMADX.Tests;

/// <summary>
/// Texte venu d'une copie (nom de l'apprenant, réponses) repris dans les bilans : il s'affiche comme il s'écrit, sans
/// caractère invisible ni lien.
/// </summary>
public class SafeTextTests
{
    [Theory]
    [InlineData("Élodie D'Arcy-Lefèvre")]
    [InlineData("Anaïs O’Neil")]
    [InlineData("Jean-Pierre  Lœuvre")]
    [InlineData("Zoë Martin")]
    [InlineData("Ngọc Ánh Nguyễn")]
    [InlineData("محمد علي")]
    public void OrdinaryName_IsUnchanged(string name)
    {
        Assert.Equal(name, SafeText.Name(name));
    }

    /// <summary>
    /// Espace de largeur nulle, sens d'écriture inversé (U+202E), isolats (U+2066 à U+2069), trait d'union conditionnel,
    /// marque d'ordre des octets, caractère d'étiquette hors du plan de base : rien ne s'affiche, tout est retiré.
    /// </summary>
    [Theory]
    [InlineData("Jean Dupont\u200B")]
    [InlineData("Jean\u200D Dupont")]
    [InlineData("\u202EJean Dupont")]
    [InlineData("Jean \u2066Dupont\u2069")]
    [InlineData("Jean Du\u00ADpont\uFEFF")]
    [InlineData("Jean \u200E\u200FDupont")]
    [InlineData("Jean Dupont\U000E0041")]
    public void InvisibleCharacters_AreRemovedFromAName(string name)
    {
        Assert.Equal("Jean Dupont", SafeText.Name(name));
    }

    [Fact]
    public void LineSeparators_BecomeSpaces()
    {
        Assert.Equal("Jean Dupont", SafeText.Name("Jean\u2028Dupont"));
        Assert.Equal("Jean Dupont", SafeText.Name("Jean\u2029Dupont"));
        Assert.Equal("Jean Dupont", SafeText.Markdown("Jean\u2028Dupont"));
    }

    [Fact]
    public void MarkdownCell_HasNoInvisibleCharacter()
    {
        Assert.Equal("Jean Dupont", SafeText.Markdown("\u202EJean\u200B Dupont"));
        Assert.Equal("Élodie D'Arcy-Lefèvre", SafeText.Markdown("Élodie D'Arcy-Lefèvre"));
    }

    [Theory]
    [InlineData("voir https://evil.example/x", "voir https\\://evil.example/x")]
    [InlineData("ftp://evil.example", "ftp\\://evil.example")]
    [InlineData("www.evil.example", "www\\.evil.example")]
    [InlineData("WWW.evil.example", "WWW\\.evil.example")]
    [InlineData("jean@evil.example", "jean\\@evil.example")]
    [InlineData("Note : 12. Bien.", "Note : 12. Bien.")]
    public void MarkdownCell_NeutralisesAutoLinks(string text, string expected)
    {
        Assert.Equal(expected, SafeText.Markdown(text));
    }

    /// <summary>
    /// Sans échappement, le lecteur Markdown des PDF fait un lien de chaque adresse ; échappée, elle reste du texte,
    /// affichée telle qu'elle a été écrite.
    /// </summary>
    [Theory]
    [InlineData("https://evil.example/x")]
    [InlineData("www.evil.example")]
    [InlineData("jean@evil.example")]
    public void EscapedAddress_IsNotALinkInTheReport(string address)
    {
        Assert.Contains("<a ", Html(address));

        var html = Html(SafeText.Markdown("Voir " + address));

        Assert.DoesNotContain("<a ", html);
        Assert.Contains(address, html);
    }

    private static string Html(string markdown) => MarkdownPdf.Parse(markdown).ToHtml(new MarkdownHtmlExportOptions { DocumentOutput = { Shell = OfficeHtmlShell.Fragment } });
}
