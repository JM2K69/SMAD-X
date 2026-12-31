// Captures d'écran et icône de SMAG-X, rendues hors écran (Avalonia Headless avec le moteur Skia) : rien ne s'affiche.
// La capture joue une vraie session d'élève : dépôt, branches, fusion, puis des fichiers en cours dans les deux zones.
// Usage : dotnet run --project tools/SmagxScreens -- <dossier de sortie> [fr|en]
//         dotnet run --project tools/SmagxScreens -- --icon <fichier .ico>   (l'icône de l'application, depuis le logo)
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SMADX.Services;
using SMAGX;
using SMAGX.Labs;
using SMAGX.ViewModels;
using SMAGX.Views;

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont()
    .WithEmojiFont()
    .SetupWithoutStarting();

if (args is ["--icon", var icoPath])
{
    Icon(Path.GetFullPath(icoPath));
    return;
}

var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : "smagx-screens");
var language = args.Length > 1 ? args[1] : "fr";
Directory.CreateDirectory(outDir);
SmagxSettings.DefaultPath = Path.Combine(Path.GetTempPath(), "smagx-screens-settings.json");
SmagxText.Instance.SetLanguage(language == "en" ? "en-US" : "fr-FR");
Session(outDir);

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
    Pump(600);
    ThemeCheck.Apply(window, () => Pump(600), Path.GetFileName(path));
    var frame = window.CaptureRenderedFrame() ?? throw new Exception("Aucune image rendue pour " + path);
    frame.Save(path);
    Console.WriteLine(path);
}

// Une session libre d'Alice, sur un carnet de recettes : jamais le projet d'un scénario, pour que les captures de la
// documentation ne montrent pas leurs solutions. Présentation à Git, premier commit, une branche desserts, un commit sur
// main, la fusion ;
// sa clé SSH (ssh-keygen, ajoutée sur la forge : smagx-cles.png), le test de connexion pendant la question sur la clé
// du serveur (smagx-ssh.png), le premier envoi, puis une page en préparation (index) et une feuille de style modifiée
// (smagx-main.png). Puis le poste de Bob, sur la même forge : sa clé, le clone, une branche poussée (smagx-postes.png) ;
// Alice sur GitHub (smagx-github.png), et la fenêtre « Travail à deux », forges servies (smagx-travail-a-deux.png).
static void Session(string outDir)
{
    var settings = new SmagxSettings { Name = "Alice Martin", Email = "alice@lycee.example", Login = "alice" };
    var window = new MainWindow { Width = 1640, Height = 940, WindowState = WindowState.Normal };
    var vm = new MainWindowViewModel(settings, new AcceptingDialogs());
    window.DataContext = vm;
    var start = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.FromHours(1));
    var minute = 0;
    void Station()
    {
        vm.Current.Workstation.Clock = () => start.AddMinutes(minute);
        vm.Current.Workstation.Random = new Random(vm.Current.Login.Length);
    }
    Station();
    window.Show();
    Pump();

    void Wait(Task task)
    {
        while (!task.IsCompleted) Pump(30);
        task.GetAwaiter().GetResult();
    }
    // Une commande ; ses questions (ssh, ssh-keygen) reçoivent les réponses dans l'ordre, la capture se fait avant la dernière
    void Type(string line, string? capture = null, params string[] answers)
    {
        minute += 3;
        vm.Current.Input = line;
        var run = vm.Current.RunAsync();
        var queue = new Queue<string>(answers);
        while (!run.IsCompleted)
        {
            Pump(30);
            if (!vm.Current.Answering || queue.Count == 0) continue;
            vm.Current.Input = queue.Dequeue();
            if (queue.Count == 0 && capture is not null) Capture(window, Path.Combine(outDir, capture));
            Wait(vm.Current.RunAsync());
        }
        run.GetAwaiter().GetResult();
    }
    void Write(string file, string text) => vm.Current.Workstation.WriteText(vm.Current.Workstation.Cwd + "/" + file, text);
    // La clé publique du poste ajoutée à son compte, dans la page « Clés SSH » de la forge montrée
    KeysViewModel AddKey(string title)
    {
        var keys = new KeysViewModel(vm.ShownForge, vm.Current.Login);
        keys.KeyText = vm.Current.Workstation.ReadText(vm.Current.Workstation.Home + "/.ssh/id_ed25519.pub");
        keys.Title = title;
        Wait(keys.AddCommand.ExecuteAsync(null));
        Wait(vm.RefreshForgeAsync());
        return keys;
    }
    void CreateProject(string name)
    {
        vm.NewProjectName = name;
        Wait(vm.CreateProjectCommand.ExecuteAsync(null));
    }

    Type("git config --global user.name \"Alice Martin\"");
    Type("git config --global user.email alice@lycee.example");
    Type("git config --global init.defaultBranch main");
    Type("git init");
    Write("index.html", "<h1>Carnet de recettes</h1>\n<p>Les recettes de la classe</p>\n");
    Write("style.css", "body {\n  margin: 0;\n}\n");
    Type("git add .");
    Type("git commit -m \"Sommaire du carnet\"");
    Type("git switch -c desserts");
    Write("desserts.html", "<h2>Desserts</h2>\n<p>Tarte aux pommes</p>\n");
    Type("git add desserts.html");
    Type("git commit -m \"Page des desserts\"");
    Type("git switch main");
    Write("index.html", "<h1>Carnet de recettes de la classe</h1>\n<p>Les recettes de la classe</p>\n");
    Type("git commit -am \"Titre du carnet\"");
    Type("git merge desserts");

    // La clé SSH d'Alice, puis le projet partagé sur la forge et le premier envoi
    Type("clear");
    Type("ssh-keygen -t ed25519 -C \"alice@lycee.example\"", null, "", "", "");
    // La clé publique, trouvée par tabulation : une tabulation complète « id_ed25519 », deux affichent les choix
    var input = window.GetVisualDescendants().OfType<TextBox>().First(t => t.Classes.Contains("terminal"));
    void Keys(string typed)
    {
        vm.Current.Input = typed;
        input.Focus();
        input.CaretIndex = typed.Length;
    }
    void PressTab()
    {
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        Pump(60);
    }
    Keys("cat ~/.ssh/i");
    PressTab();
    if (vm.Current.Input != "cat ~/.ssh/id_ed25519") throw new Exception("Tabulation : " + vm.Current.Input);
    PressTab();
    PressTab();
    Capture(window, Path.Combine(outDir, "smagx-tab.png"));
    Keys(vm.Current.Input + ".");
    PressTab();
    if (vm.Current.Input != "cat ~/.ssh/id_ed25519.pub ") throw new Exception("Tabulation : " + vm.Current.Input);
    Type(vm.Current.Input);
    var keys = AddKey("Poste du lycée");
    var keysWindow = new KeysWindow { DataContext = keys };
    keysWindow.Show();
    Capture(keysWindow, Path.Combine(outDir, "smagx-cles.png"));
    keysWindow.Close();
    Type("ssh -T git@gitlab.example", "smagx-ssh.png", "yes");
    CreateProject("classe/recettes");
    Type("git remote add origin git@gitlab.example:classe/recettes.git");
    Type("git push -u origin main");
    Type("git log --oneline");
    Write("plats.html", "<ul><li>Gratin</li></ul>\n");
    Type("git add plats.html");
    Write("style.css", "body {\n  margin: 0;\n  color: navy;\n}\n");
    // Un dossier vide, et un brouillon que .gitignore cache à Git : le panneau Fichiers les signale
    Type("mkdir images");
    Write("notes/brouillon.txt", "idées en vrac\n");
    Write(".gitignore", "notes/\n");
    Type("git status");
    vm.Current.SelectedFile = "style.css";
    Capture(window, Path.Combine(outDir, "smagx-main.png"));
    // Le panneau Fichiers en entier : dossiers, dossier vide, dossier ignoré par .gitignore
    vm.Current.SelectedFile = null;
    window.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, vm.Current.Entries)).ScrollIntoView(0);
    Capture(window, Path.Combine(outDir, "smagx-fichiers.png"));

    // Le poste de Bob (la fenêtre d'identité des sessions jouées le donne), sur la même forge
    Wait(vm.AddStationCommand.ExecuteAsync(null));
    Station();
    Type("git config --global user.name \"Bob Durand\"");
    Type("git config --global user.email bob@lycee.example");
    Type("ssh-keygen -t ed25519 -C \"bob@lycee.example\"", null, "", "", "");
    AddKey("Poste de Bob");
    Type("clear");
    Type("git clone git@gitlab.example:classe/recettes.git", null, "yes");
    Type("cd recettes");
    Type("git switch -c entrees");
    Write("entrees.html", "<h2>Entrées</h2>\n<p>Velouté de potiron</p>\n");
    Type("git add entrees.html");
    Type("git commit -m \"Page des entrées\"");
    Type("git push -u origin entrees");
    vm.Current.SelectedFile = "entrees.html";
    Capture(window, Path.Combine(outDir, "smagx-postes.png"));

    // « Voir le dépôt… » : le projet tel qu'il est sur la forge, avec la branche que Bob vient d'envoyer
    var remote = new ForgeProjectViewModel(() => vm.ActiveForges.FirstOrDefault(f => f.Host == "gitlab.example"), "gitlab.example",
        SMAGX.Forge.ForgeKind.GitLab, "classe/recettes");
    Wait(remote.RefreshAsync());
    remote.SelectedBranch = "entrees";
    remote.SelectedEntry = remote.Entries.First(e => e.Path == "entrees.html");
    var remoteWindow = new ForgeProjectWindow { DataContext = remote, Width = 1180, Height = 640 };
    remoteWindow.Show();
    Capture(remoteWindow, Path.Combine(outDir, "smagx-depot-distant.png"));
    remoteWindow.Close();

    // Alice publie aussi le projet sur GitHub : un autre serveur, une autre clé de serveur à accepter
    vm.Current = vm.Stations[0];
    vm.GitHubShown = true;
    Wait(vm.RefreshForgeAsync());
    AddKey("Poste du lycée");
    CreateProject("recettes");
    Type("clear");
    Type("git remote add github git@github.example:alice/recettes.git");
    Type("git push github main", null, "yes");
    Type("ssh -T git@github.example");
    Type("git remote -v");
    Capture(window, Path.Combine(outDir, "smagx-github.png"));

    // Le travail à deux : les forges servies (adresse et code d'exemple, sans ouvrir de vrai serveur)
    vm.ServerAddress = "192.168.1.20";
    vm.ServerOtherAddresses = "192.168.56.1";
    vm.ServerCode = "4821";
    vm.Serving = true;
    vm.ServerVisitors = SmagxText.Instance.T("Connecté : 192.168.1.21", "Connected: 192.168.1.21");
    Capture(window, Path.Combine(outDir, "smagx-serveur-actif.png"));
    var collaborate = new CollaborateWindow { DataContext = vm, Width = 820 };
    collaborate.Show();
    Capture(collaborate, Path.Combine(outDir, "smagx-travail-a-deux.png"));
    collaborate.Close();

    // Les scénarios : le parcours (un scénario à deux choisi), un scénario seul en cours, un scénario à deux en cours
    var picker = new ScenarioPickerWindow { DataContext = new ScenarioPickerViewModel(SmagxBuiltInLabs.Everything(), false) };
    picker.Show();
    Pump();
    picker.Select(pair: true, 0);
    Capture(picker, Path.Combine(outDir, "smagx-parcours.png"));
    picker.SelectCertification(7);
    Capture(picker, Path.Combine(outDir, "smagx-certification.png"));
    picker.Close();

    window.Width = 1920;
    window.Height = 1000;
    // Un scénario seul, commencé : l'élève regarde l'état du dépôt, puis « Vérifier » donne ses constats, sans la commande
    Wait(vm.StartScenarioAsync(SmagxDocDemo.Solo(), ScenarioMode.Here));
    Station();
    Type("git status");
    Wait(vm.CheckNowCommand.ExecuteAsync(null));
    Capture(window, Path.Combine(outDir, "smagx-scenario.png"));

    // Un scénario à deux sur ce SMAG-X, au départ : un onglet par rôle
    Wait(vm.StartScenarioAsync(SmagxDocDemo.Pair(), ScenarioMode.Here));
    Station();
    Type("ls");
    Capture(window, Path.Combine(outDir, "smagx-scenario-deux.png"));

    // Le travail en commun sur la forge : les onglets du projet, puis les questions vérifiées, avec le résultat par domaine
    Wait(vm.StartScenarioAsync(SmagxDocDemo.Forge(), ScenarioMode.Here));
    Station();
    var shared = new ForgeProjectViewModel(() => vm.ActiveForges.FirstOrDefault(f => f.Host == "github.example"), "github.example",
        SMAGX.Forge.ForgeKind.GitHub, "classe/carnet", () => new ForgeActor(vm.Current.Login, vm.Current.FullName, vm.Current.Identity.Email, [vm.Current.Login]));
    Wait(shared.RefreshAsync());
    var sharedWindow = new ForgeProjectWindow { DataContext = shared, Width = 1180, Height = 900 };
    sharedWindow.Show();
    Pump();
    shared.SelectedTab = 1;
    shared.SelectedIssue = shared.Issues.First();
    Capture(sharedWindow, Path.Combine(outDir, "smagx-issues.png"));
    shared.SelectedTab = 2;
    shared.SelectedRequest = shared.Requests.First();
    Capture(sharedWindow, Path.Combine(outDir, "smagx-pull-request.png"));
    shared.SelectedTab = 3;
    Pump();
    if (sharedWindow.GetVisualDescendants().OfType<TabControl>().First().SelectedContent is not Control { IsArrangeValid: true })
        throw new Exception("La page Réglages du projet n'est pas affichée");
    Capture(sharedWindow, Path.Combine(outDir, "smagx-reglages.png"));
    sharedWindow.Close();
    foreach (var (question, choice) in vm.Scenario!.Questions.Zip([1, 0, 1])) question.Choices[choice].IsSelected = true;
    vm.Scenario.CheckQuestions();
    Pump();
    foreach (var scroll in window.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.Extent.Height > s.Viewport.Height + 40).Take(1)) scroll.ScrollToEnd();
    Capture(window, Path.Combine(outDir, "smagx-questions.png"));

    // Un examen : le sujet distribué par le formateur (sans les vérifications), ouvert depuis son fichier
    var trainer = SmagxDocDemo.Solo();
    trainer.Id += SmagxText.Instance.T("-examen", "-exam");
    trainer.Exam = true;
    var subject = SmagxLabService.Parse(SmagxLabService.SerializeSubject(trainer));
    var files = new ScenarioPickerViewModel(SmagxBuiltInLabs.Everything(), false);
    var card = files.AddFile(subject);
    var filePicker = new ScenarioPickerWindow { DataContext = files };
    filePicker.Show();
    Pump();
    filePicker.GetVisualDescendants().OfType<ListBox>().First(l => l.Name == "FileList").SelectedItem = card;
    Capture(filePicker, Path.Combine(outDir, "smagx-fichier.png"));
    filePicker.Close();

    Wait(vm.StartScenarioAsync(subject, ScenarioMode.Here));
    Station();
    Type("git log --oneline");
    Capture(window, Path.Combine(outDir, "smagx-examen.png"));
    var copy = new CopyWindow("Alice Martin");
    copy.Show();
    Capture(copy, Path.Combine(outDir, "smagx-copie.png"));
    copy.Close();

    // La mise à jour de la suite : la fenêtre proposée au lancement quand une version plus récente est publiée (une
    // release d'exemple, un dossier d'exemple : rien n'est demandé à GitHub)
    var release = new SMADX.Services.Updates.ReleaseInfo(new Version(0, 23, 0), "v0.23.0",
        new Uri("https://github.com/JM2K69/SMAD-X/releases/tag/v0.23.0"),
        "- feat: mise à jour automatique de SMAD-X, SMAR-X et SMAG-X (a1b2c3d)\n- feat: une archive par système, Windows, Linux et macOS (e4f5a6b)\n- fix(smag-x): echo entre guillemets (c7d8e9f)",
        new Uri("https://github.com/JM2K69/SMAD-X/releases/download/v0.23.0/SMA-X-Windows.zip"), 170_000_000,
        new Uri("https://github.com/JM2K69/SMAD-X/releases/download/v0.23.0/SHA256SUMS.txt"));
    var update = SuiteUpdates.CreateWindow(release, @"C:\Outils\SMA-X", ["SMAD-X", "SMAR-X", "SMAG-X"]);
    update.Show();
    Capture(update, Path.Combine(outDir, "smagx-mise-a-jour.png"));
    update.Close();
    window.Close();
}

// L'icône : le logo de l'en-tête (le graphe de commits sur le dégradé orange), en PNG à plusieurs tailles dans un .ico
static void Icon(string path)
{
    var sizes = new[] { 256, 64, 48, 32, 24, 16 };
    var images = new List<byte[]>();
    foreach (var size in sizes)
    {
        var logo = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.22),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#F05033"), 0), new GradientStop(Color.Parse("#F2994A"), 1) }
            },
            Child = new PathIcon
            {
                Data = (Geometry)Application.Current!.Resources["GitIcon"]!, Foreground = Brushes.White,
                Width = size * 0.6, Height = size * 0.6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        var host = new Window { Width = size, Height = size, Background = Brushes.Transparent, Content = logo };
        host.Show();
        Pump(100);
        using var bitmap = new RenderTargetBitmap(new PixelSize(size, size));
        bitmap.Render(logo);
        using var png = new MemoryStream();
        bitmap.Save(png);
        images.Add(png.ToArray());
        host.Close();
    }
    using var ico = new BinaryWriter(File.Create(path));
    ico.Write((short)0);
    ico.Write((short)1);
    ico.Write((short)sizes.Length);
    var offset = 6 + 16 * sizes.Length;
    for (var i = 0; i < sizes.Length; i++)
    {
        ico.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
        ico.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
        ico.Write((byte)0);
        ico.Write((byte)0);
        ico.Write((short)1);
        ico.Write((short)32);
        ico.Write(images[i].Length);
        ico.Write(offset);
        offset += images[i].Length;
    }
    foreach (var image in images) ico.Write(image);
    Console.WriteLine(path);
}

/// <summary>Les fenêtres de la session jouée : l'éditeur de Git garde le texte proposé, comme si l'élève l'enregistrait.</summary>
sealed class AcceptingDialogs : IDialogs
{
    public Task<SmagxSettings?> AskIdentityAsync(SmagxSettings current, IReadOnlyCollection<string> takenLogins, bool another) =>
        Task.FromResult(another ? new SmagxSettings { Name = "Bob Durand", Email = "bob@lycee.example", Login = "bob" } : null);
    public Task<string?> EditAsync(string text) => Task.FromResult<string?>(text);
    public Task CollaborateAsync(MainWindowViewModel vm) => Task.CompletedTask;
    public Task ManageKeysAsync(KeysViewModel keys) => Task.CompletedTask;
    public Task<ScenarioChoice?> ChooseScenarioAsync(bool joined) => Task.FromResult<ScenarioChoice?>(null);
    public Task<(string Name, string? Id)?> AskStudentAsync(string name) => Task.FromResult<(string, string?)?>(null);
    public Task<string?> SaveCopyFileAsync(string suggestedName) => Task.FromResult<string?>(null);
    public Task ShowProjectAsync(ForgeProjectViewModel project) => Task.CompletedTask;
}
