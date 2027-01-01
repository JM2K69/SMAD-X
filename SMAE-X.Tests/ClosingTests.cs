using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using SMADX.Services;
using SMAEX.App;
using SMAEX.App.ViewModels;
using SMAEX.App.Views;
using SMAEX.Evaluation;

namespace SMAEX.Tests;

/// <summary>Les vraies fenêtres, hors écran : ce qui n'est pas enregistré se demande avant de fermer.</summary>
[Collection("SmaexText")]
public class ClosingTests
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SMAEX.App.App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    [Fact]
    public async Task Closing_asks_only_when_something_would_be_lost()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ClosingTests));
        await session.Dispatch(() =>
        {
            SmaexText.Instance.SetLanguage("fr-FR");
            (int Asked, bool Closed) Close(Window window, FakeDialogs dialogs)
            {
                var closed = false;
                window.Closed += (_, _) => closed = true;
                window.Show();
                window.Close();
                return (dialogs.Asked, closed);
            }

            MainWindow Main(FakeDialogs dialogs, bool changed)
            {
                var vm = new MainWindowViewModel(dialogs) { Initial = Make.Snap(), Final = Make.Snap(Make.F("ad", "", "user:a", "exists", "true")) };
                if (changed) vm.Compare(null); else vm.Initial = null;
                return new MainWindow { DataContext = vm };
            }

            FakeDialogs dialogs;
            Assert.Equal((0, true), Close(Main(dialogs = new FakeDialogs(), false), dialogs));
            Assert.Equal((1, false), Close(Main(dialogs = new FakeDialogs { Answer = UnsavedChoice.Cancel }, true), dialogs));
            Assert.Equal((1, true), Close(Main(dialogs = new FakeDialogs { Answer = UnsavedChoice.Discard }, true), dialogs));

            ClassWindow Class(FakeDialogs dialogs, bool changed)
            {
                var project = new EvaluationProject();
                var vm = new ClassViewModel(project, dialogs, _ => Task.FromResult(new SaveOutcome(true, null)));
                if (changed) project.Decisions.Add(new EvalDecision { Learner = "Alice", Check = "x", Accepted = true });
                return new ClassWindow { DataContext = vm };
            }

            Assert.Equal((0, true), Close(Class(dialogs = new FakeDialogs(), false), dialogs));
            Assert.Equal((1, false), Close(Class(dialogs = new FakeDialogs { Answer = UnsavedChoice.Cancel }, true), dialogs));

            // Une classe ouverte sans rien à enregistrer ne retient pas la fenêtre principale
            var main = Main(dialogs = new FakeDialogs(), false);
            main.Show();
            _ = Class(dialogs, false).ShowDialog(main);
            var gone = false;
            main.Closed += (_, _) => gone = true;
            main.Close();
            Assert.True(gone);
        }, CancellationToken.None);
    }
}
