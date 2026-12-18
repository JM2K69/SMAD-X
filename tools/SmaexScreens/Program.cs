// Captures d'écran de SMAE-X pour le site de documentation, en français et en anglais.
// Les fenêtres sont rendues hors écran (Avalonia Headless avec le moteur Skia) : rien ne s'affiche sur le bureau.
// Les deux instantanés montrés sont ceux d'un TP fictif, fabriqués ici (SmaexDocDemo) : jamais un exercice fourni.
// Usage : dotnet run --project tools/SmaexScreens -- <racine du dépôt>
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using SMAEX.App;
using SMAEX.App.ViewModels;
using SMAEX.App.Views;

var repo = Path.GetFullPath(args.Length > 0 ? args[0] : ".");

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

foreach (var (culture, lang) in new[] { ("fr-FR", "fr"), ("en-US", "en") })
{
    SmaexText.Instance.SetLanguage(culture);
    var outDir = Path.Combine(repo, "docs", lang, "assets", "screens");
    Directory.CreateDirectory(outDir);
    string Out(string name) => Path.Combine(outDir, name + ".png");

    var vm = new MainWindowViewModel(new NoDialogs(), () => new DateTime(2026, 12, 17, 11, 45, 0));
    var main = new MainWindow { DataContext = vm, Width = 1400, Height = 900 };
    main.Show();

    vm.Title = lang == "fr" ? "TP Partages et GPO – Lyon" : "Shares and GPO lab – Lyon";
    vm.Initial = SmaexDocDemo.Initial();
    vm.Final = SmaexDocDemo.Final();
    vm.Compare(null);
    Capture(main, Out("smaex-differences"));

    vm.SelectedFilter = vm.Filters.First(f => f.Area == "share");
    Capture(main, Out("smaex-shares"));
    main.Close();
}

static void Pump(int milliseconds = 300)
{
    var end = DateTime.UtcNow.AddMilliseconds(milliseconds);
    do
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Thread.Sleep(16);
    } while (DateTime.UtcNow < end);
}

static void Capture(Window window, string path)
{
    if (!window.IsVisible) window.Show();
    Pump();
    ThemeCheck.Apply(window, () => Pump(), Path.GetFileName(path));
    var frame = window.CaptureRenderedFrame() ?? throw new Exception("Aucune image rendue pour " + path);
    frame.Save(path);
    Console.WriteLine("  " + Path.GetFileName(path));
}

/// <summary>Aucun fichier n'est ouvert ni enregistré pendant les captures.</summary>
sealed class NoDialogs : IDialogs
{
    public Task<string?> OpenFileAsync(string title, string typeName, string[] patterns) => Task.FromResult<string?>(null);
    public Task<string?> SaveFileAsync(string title, string suggestedName, string typeName, string[] patterns) => Task.FromResult<string?>(null);
    public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);
}
