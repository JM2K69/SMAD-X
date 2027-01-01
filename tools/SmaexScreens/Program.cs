// Captures d'écran de SMAE-X pour le site de documentation, en français et en anglais.
// Les fenêtres sont rendues hors écran (Avalonia Headless avec le moteur Skia) : rien ne s'affiche sur le bureau.
// Les deux instantanés montrés sont ceux d'un TP fictif, fabriqués ici (SmaexDocDemo) : jamais un exercice fourni.
// Usage : dotnet run --project tools/SmaexScreens -- <racine du dépôt>
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SMADX.Services;
using SMAEX.App;
using SMAEX.App.ViewModels;
using SMAEX.App.Views;

var repo = Path.GetFullPath(args.Length > 0 ? args[0] : ".");

AppBuilder.Configure<App>()
    .UseSkia()
    .WithEmojiFont()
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

    // Un barème de deux questions, puis la classe corrigée
    vm.SelectedFilter = vm.Filters[0];
    vm.AddQuestionCommand.Execute(null);
    vm.Questions[0].Title = lang == "fr" ? "1. Le partage RH et ses droits" : "1. The RH share and its permissions";
    vm.Questions[0].Points = 6;
    foreach (var p in vm.Rows.OfType<PropertyRow>().Where(p => p.IsChecked && p.Parent.Change.Area is "share" or "ntfs").ToList()) p.Question = vm.Questions[0];
    vm.AddQuestionCommand.Execute(null);
    vm.Questions[1].Title = lang == "fr" ? "2. Les groupes et leurs membres" : "2. Groups and their members";
    vm.Questions[1].Points = 4;
    vm.Questions[1].AllOrNothing = true;
    foreach (var p in vm.Rows.OfType<PropertyRow>().Where(p => p.IsChecked && p.Parent.Change.Subject.StartsWith("group:")).ToList()) p.Question = vm.Questions[1];
    main.GetVisualDescendants().OfType<Expander>().First(e => e.IsVisible && Grid.GetRow(e) == 0 && DockPanel.GetDock(e) == Dock.Top).IsExpanded = true;
    Capture(main, Out("smaex-questions"));

    var work = Directory.CreateTempSubdirectory("smaex-screens").FullName;
    try
    {
        var project = vm.BuildProject();
        var paths = SmaexDocDemo.Class(work);
        var classVm = new ClassViewModel(project, new NoDialogs());
        classVm.Add(paths);
        classVm.SelectedLearner = classVm.Learners[1];
        var window = new ClassWindow { DataContext = classVm, Width = 1280, Height = 820 };
        Capture(window, Out("smaex-class"));
        window.Close();
    }
    finally { Directory.Delete(work, recursive: true); }
#if SMAX_PRIVATE
    var faults = new FaultsViewModel(new NoDialogs(), seed: 42)
    {
        Learners = "Ada Lovelace\nBob Morane\nCléo Caine\nDamien Roche\nEva Lind"
    };
    var faultsWindow = new FaultsWindow { DataContext = faults, Width = 1180, Height = 640 };
    // La doc est publique : ni les tickets, ni les réparations, ni les titres, qui nomment la cause, n'y paraissent
    faultsWindow.Show();
    Pump();
    foreach (var t in faultsWindow.GetVisualDescendants().OfType<TextBlock>().Where(t => t.DataContext is FaultRow r && (t.Text == r.Ticket || t.Text == r.Repair)))
        t.IsVisible = false;
    string Hidden(int row) => $"{(lang == "fr" ? "Panne" : "Fault")} {row + 1}";
    foreach (var box in faultsWindow.GetVisualDescendants().OfType<CheckBox>().ToList())
        if (box.DataContext is FaultRow r) box.Content = Hidden(faults.Rows.ToList().IndexOf(r));
    foreach (var t in faultsWindow.GetVisualDescendants().OfType<TextBlock>().Where(t => t.DataContext is DrawLine d && t.Text == d.Faults).ToList())
        t.Text = faults.Rows.Select((r, i) => (r.Title, Name: Hidden(i))).Aggregate(t.Text!, (text, x) => text.Replace(x.Title, x.Name));
    Capture(faultsWindow, Out("smaex-faults"));
    faultsWindow.Close();
#endif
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
    public Task<IReadOnlyList<string>> OpenFilesAsync(string title, string typeName, string[] patterns) => Task.FromResult<IReadOnlyList<string>>([]);
    public Task ShowClassAsync(SMAEX.Evaluation.EvaluationProject project, Func<IDialogs, Task<SaveOutcome>> save) => Task.CompletedTask;
    public Task<SMADX.Services.UnsavedChoice> AskUnsavedAsync(string message) => Task.FromResult(SMADX.Services.UnsavedChoice.Discard);
    public Task ShowFaultsAsync() => Task.CompletedTask;
    public Task<string?> SaveFileAsync(string title, string suggestedName, string typeName, string[] patterns) => Task.FromResult<string?>(null);
    public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);
}
