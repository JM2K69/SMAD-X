using SMAGX.Controls;

namespace SMAGX.Tests;

/// <summary>Le retour chariot dans le terminal : la suite de la ligne réécrit son début, comme dans un vrai terminal (« Rebasing (1/2) »).</summary>
public class AnsiTextTests
{
    [Theory]
    [InlineData("Rebasing (1/2)\rRebasing (2/2)\rSuccessfully rebased and updated refs/heads/contact.\n", "Successfully rebased and updated refs/heads/contact.\n")]
    [InlineData("abc\rX", "Xbc")]
    [InlineData("avant\nRebasing (1/1)\r\napres", "avant\nRebasing (1/1)\napres")]
    [InlineData("sans retour chariot\n", "sans retour chariot\n")]
    public void CarriageReturn_OverwritesLikeATerminal(string text, string shown) => Assert.Equal(shown, AnsiText.Overwrite(text));
}
