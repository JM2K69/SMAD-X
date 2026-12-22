using Avalonia;
using SMADX.Services;

namespace SMADX.Tests;

/// <summary>Une fenêtre n'est jamais plus grande que la zone de travail : 1366×768, ou 1080p à 150 % (1280×720 utiles).</summary>
public class ScreenFitTests
{
    [Theory]
    [InlineData(1000, 820, 1366, 728, 1000, 728)]
    [InlineData(1520, 940, 1280, 672, 1280, 672)]
    [InlineData(1000, 820, 1920, 1040, 1000, 820)]
    public void AWindow_NeverExceedsTheWorkingArea(double w, double h, double screenW, double screenH, double fitW, double fitH) =>
        Assert.Equal(new Size(fitW, fitH), ScreenFit.Limit(new Size(w, h), new Size(screenW, screenH)));
}
