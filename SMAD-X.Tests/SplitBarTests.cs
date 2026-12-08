using Avalonia;
using Avalonia.Controls;
using SMADX.Controls;

namespace SMADX.Tests;

/// <summary>
/// La barre en deux parties (le nom de l'apprenant et les boutons d'un exercice, les boutons et les statistiques du
/// graphe) : une ligne si tout tient, sinon la seconde partie passe dessous, à droite ; rien ne dépasse du bord.
/// </summary>
public class SplitBarTests
{
    private static (SplitBar Bar, Border Left, Border Right) Bar()
    {
        var left = new Border { Width = 600, Height = 30 };
        var right = new Border { Width = 500, Height = 34 };
        var bar = new SplitBar { Spacing = 16, RowSpacing = 10 };
        bar.Children.Add(left);
        bar.Children.Add(right);
        return (bar, left, right);
    }

    private static void Layout(SplitBar bar, double width)
    {
        bar.Measure(new Size(width, double.PositiveInfinity));
        bar.Arrange(new Rect(0, 0, width, bar.DesiredSize.Height));
    }

    [Fact]
    public void BothParts_ShareOneLine_WhenTheyFit()
    {
        var (bar, left, right) = Bar();
        Layout(bar, 1200);
        Assert.True(bar.IsSingleLine);
        Assert.Equal(34, bar.DesiredSize.Height);
        Assert.Equal(0, left.Bounds.X);
        Assert.Equal(1200, right.Bounds.Right);
    }

    [Fact]
    public void TheSecondPart_GoesBelow_OnTheRight_WhenTooNarrow()
    {
        var (bar, left, right) = Bar();
        Layout(bar, 1000);
        Assert.False(bar.IsSingleLine);
        Assert.Equal(30 + 10 + 34, bar.DesiredSize.Height);
        Assert.Equal(40, right.Bounds.Y);
        Assert.Equal(1000, right.Bounds.Right);
        Assert.True(left.Bounds.Right <= 1000);
    }

    [Fact]
    public void AHiddenPart_TakesNoRoom()
    {
        var (bar, _, right) = Bar();
        right.IsVisible = false;
        Layout(bar, 700);
        Assert.Equal(new Size(600, 30), bar.DesiredSize);

        // Moins de boutons (le mode examen en cache) : tout tient de nouveau sur une ligne
        right.IsVisible = true;
        right.Width = 80;
        Layout(bar, 700);
        Assert.True(bar.IsSingleLine);
    }
}
