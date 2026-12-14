using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SMADX.Services.Updates;

namespace SMADX.Services
{
    /// <summary>
    /// La mise à jour de la suite vue de l'interface, commune à SMAD-X, SMAR-X et SMAG-X : au lancement, une
    /// vérification discrète (au plus une demande à GitHub par jour pour toute la suite), puis, si une version plus récente
    /// est publiée, une fenêtre qui propose de l'installer. La mise à jour remplace les exécutables dans leur dossier et
    /// redémarre le logiciel. Rien n'est proposé pendant un examen, ni dans une copie lancée par Visual Studio.
    /// </summary>
    public static class SuiteUpdates
    {
        /// <summary>Vrai pendant un examen : la fenêtre ne s'ouvre pas seule, et son bouton d'installation est inactif.</summary>
        public static Func<bool> Busy { get; set; } = () => false;

        /// <summary>La release plus récente trouvée, ou null : le bouton « ↑ version » de l'en-tête suit cette valeur.</summary>
        public static ReleaseInfo? Available { get; private set; }

        public static event Action? AvailableChanged;

        private static bool French => SMADX.Controls.CopyButton.French();

        private static string T(string fr, string en) => French ? fr : en;

        private static bool _started;

        /// <summary>
        /// À appeler une fois, la fenêtre principale créée : efface les restes d'une mise à jour précédente, puis vérifie
        /// en arrière-plan, quelques secondes après l'ouverture, sans jamais gêner le lancement.
        /// </summary>
        public static void StartupCheck(Window mainWindow)
        {
            if (_started) return;
            _started = true;
            var platform = SuitePlatform.Current;
            var executable = Environment.ProcessPath;
            if (platform is null || !SuitePlatform.IsPublishedCopy(executable)) return;
            var directory = Path.GetDirectoryName(executable)!;
            _ = Task.Run(() => UpdateInstaller.CleanUp(directory, platform));
            if (UpdatePreferences.DisabledByEnvironment || !UpdatePreferences.Load().AutoCheck) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(4)).ConfigureAwait(false);
                    var release = await LatestAsync(platform, force: false).ConfigureAwait(false);
                    if (release is null || release.Version <= SuitePlatform.CurrentVersion) return;
                    var skipped = UpdatePreferences.Load().SkippedTag == release.Tag;
                    await Dispatcher.UIThread.InvokeAsync(async () =>
                    {
                        SetAvailable(release);
                        if (skipped || Busy() || !mainWindow.IsVisible) return;
                        await ShowAsync(mainWindow, release);
                    });
                }
                catch (Exception e)
                {
                    ErrorReporter.Log("Mise à jour", e);
                }
            });
        }

        /// <summary>
        /// La dernière release : demandée à GitHub si la dernière demande date de plus de 20 heures (ou si <paramref name="force"/>),
        /// sinon reconstruite à partir du tag gardé dans les réglages.
        /// </summary>
        private static async Task<ReleaseInfo?> LatestAsync(SuitePlatform platform, bool force)
        {
            var preferences = UpdatePreferences.Load();
            if (!force && !preferences.CheckDue(DateTime.UtcNow))
                return preferences.LatestTag is { } tag ? ReleaseInfo.FromTag(tag, platform) : null;
            using var http = UpdateChecker.CreateClient();
            var release = await new UpdateChecker(http, platform).LatestAsync().ConfigureAwait(false);
            if (release is null) return null;
            preferences = UpdatePreferences.Load();
            preferences.LastCheckUtc = DateTime.UtcNow;
            preferences.LatestTag = release.Tag;
            preferences.Save();
            return release;
        }

        private static void SetAvailable(ReleaseInfo? release)
        {
            Available = release;
            AvailableChanged?.Invoke();
        }

        /// <summary>« Rechercher une mise à jour… » : demande toujours à GitHub, et dit aussi quand tout est à jour.</summary>
        public static async Task CheckNowAsync(Window owner)
        {
            var platform = SuitePlatform.Current;
            if (platform is null || !SuitePlatform.IsPublishedCopy(Environment.ProcessPath))
            {
                await ChoiceDialog.ShowAsync(owner, T("Mise à jour", "Update"),
                    T("La mise à jour automatique ne sert qu'aux exécutables de la release (SMA-X-Windows.zip, SMA-X-Linux.zip, SMA-X-macOS.zip). " +
                      "Cette copie a été lancée autrement (développement) : récupérez la nouvelle version vous-même.",
                      "Automatic update only serves the release executables (SMA-X-Windows.zip, SMA-X-Linux.zip, SMA-X-macOS.zip). " +
                      "This copy was started another way (development): get the new version yourself."), "OK");
                return;
            }
            var release = await LatestAsync(platform, force: true);
            if (release is null)
            {
                await ChoiceDialog.ShowAsync(owner, T("Mise à jour", "Update"),
                    T("GitHub n'a pas répondu : vérifiez la connexion à Internet, ou réessayez plus tard.",
                      "GitHub did not answer: check the Internet connection, or try again later."), "OK");
                return;
            }
            if (release.Version <= SuitePlatform.CurrentVersion)
            {
                SetAvailable(null);
                await ChoiceDialog.ShowAsync(owner, T("Mise à jour", "Update"),
                    T($"SMA-X {SuitePlatform.CurrentVersion} est la dernière version.", $"SMA-X {SuitePlatform.CurrentVersion} is the latest version."), "OK");
                return;
            }
            SetAvailable(release);
            await ShowAsync(owner, release);
        }

        /// <summary>La fenêtre de mise à jour d'une release plus récente.</summary>
        public static Task ShowAsync(Window owner, ReleaseInfo release) =>
            new UpdateWindow(release, Path.GetDirectoryName(Environment.ProcessPath)!).ShowDialog(owner);

        /// <summary>La fenêtre pour un dossier donné, sans regarder le disque : pour les captures de la documentation.</summary>
        internal static Window CreateWindow(ReleaseInfo release, string directory, string[] programs) =>
            new UpdateWindow(release, directory, programs, writable: true);

        /// <summary>Ouvre une page dans le navigateur.</summary>
        internal static void Open(Window window, Uri uri) => _ = window.Launcher.LaunchUriAsync(uri);

        /// <summary>
        /// La fenêtre : la version proposée, les logiciels remplacés et leur dossier, les nouveautés ; puis la progression,
        /// et enfin le redémarrage ou la raison d'un échec.
        /// </summary>
        private sealed class UpdateWindow : Window
        {
            private readonly ReleaseInfo _release;
            private readonly SuitePlatform _platform = SuitePlatform.Current ?? SuitePlatform.WindowsX64;
            private readonly string _directory;
            private readonly string[]? _programs;
            private readonly bool? _writable;
            private readonly StackPanel _body = new() { Spacing = 12 };
            private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            private CancellationTokenSource? _cancel;

            public UpdateWindow(ReleaseInfo release, string directory, string[]? programs = null, bool? writable = null)
            {
                _release = release;
                _directory = directory;
                _programs = programs;
                _writable = writable;
                Title = T("Mise à jour de SMA-X", "SMA-X update");
                Width = 560;
                SizeToContent = SizeToContent.Height;
                CanResize = false;
                ShowInTaskbar = false;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
                Content = new StackPanel { Margin = new Thickness(22), Spacing = 18, Children = { _body, _buttons } };
                Closing += (_, e) =>
                {
                    // Une fois l'échange commencé, la fenêtre attend la fin (quelques secondes)
                    if (_installing) e.Cancel = true;
                };
                ShowOffer();
            }

            private bool _installing;

            private static TextBlock Text(string text, bool bold = false, bool muted = false)
            {
                var block = new TextBlock
                {
                    Text = text,
                    TextWrapping = TextWrapping.Wrap,
                    FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
                    FontSize = bold ? 17 : 13
                };
                if (muted) block.Classes.Add("muted");
                return block;
            }

            private Button AddButton(string text, Action click, bool accent = false, bool enabled = true)
            {
                var button = new Button { Content = text, IsEnabled = enabled, Padding = new Thickness(14, 6), IsDefault = accent };
                button.Classes.Add(accent ? "accent" : "tool");
                button.Click += (_, _) => click();
                _buttons.Children.Add(button);
                return button;
            }

            private string Programs()
            {
                var present = _programs?.ToList()
                              ?? SuitePlatform.Programs.Where(p => File.Exists(Path.Combine(_directory, _platform.Executable(p)))).ToList();
                return present.Count switch
                {
                    0 => "SMA-X",
                    1 => present[0],
                    _ => string.Join(", ", present.Take(present.Count - 1)) + T(" et ", " and ") + present[^1]
                };
            }

            private void ShowOffer()
            {
                _body.Children.Clear();
                _buttons.Children.Clear();
                _body.Children.Add(Text(T($"SMA-X {_release.Version} est disponible", $"SMA-X {_release.Version} is available"), bold: true));
                _body.Children.Add(Text(T($"Vous avez la version {SuitePlatform.CurrentVersion}. La mise à jour remplace {Programs()} dans ce dossier, puis redémarre le logiciel :",
                    $"You have version {SuitePlatform.CurrentVersion}. The update replaces {Programs()} in this folder, then restarts the program:")));
                var folder = new SelectableTextBlock { Text = _directory, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
                folder.Classes.Add("mono");
                _body.Children.Add(folder);
                if (ChangesOf(_release.Notes) is { Length: > 0 } changes)
                    _body.Children.Add(new ScrollViewer
                    {
                        MaxHeight = 180,
                        Content = new SelectableTextBlock { Text = changes, TextWrapping = TextWrapping.Wrap, FontSize = 12 }
                    });
                var notes = new Button { Content = T("Voir les nouveautés sur GitHub", "See what's new on GitHub") };
                notes.Classes.Add("link");
                notes.Click += (_, _) => Open(this, _release.Page);
                _body.Children.Add(notes);

                var busy = Busy();
                var writable = _writable ?? UpdateInstaller.CanWrite(_directory);
                if (busy)
                    _body.Children.Add(Text(T("Terminez d'abord l'examen en cours : la mise à jour redémarre le logiciel.",
                        "Finish the exam in progress first: the update restarts the program."), muted: true));
                else if (!writable)
                    _body.Children.Add(Text(T($"Ce dossier n'accepte pas l'écriture : téléchargez {_platform.ArchiveName} depuis la page des versions et décompressez-la à la place de l'ancienne.",
                        $"This folder is read-only: download {_platform.ArchiveName} from the releases page and unzip it in place of the old one."), muted: true));

                AddButton(T("Mettre à jour", "Update"), () => _ = InstallAsync(), accent: true, enabled: !busy && writable);
                AddButton(T("Ignorer cette version", "Skip this version"), () =>
                {
                    var preferences = UpdatePreferences.Load();
                    preferences.SkippedTag = _release.Tag;
                    preferences.Save();
                    Close();
                });
                AddButton(T("Plus tard", "Later"), Close);
            }

            /// <summary>La liste des changements des notes de version (avant « --- »), sans le titre.</summary>
            private static string ChangesOf(string notes)
            {
                var lines = notes.Replace("\r", "").Split('\n');
                var end = Array.FindIndex(lines, l => l.Trim() == "---");
                return string.Join('\n', (end >= 0 ? lines[..end] : lines).Where(l => !l.TrimStart().StartsWith('#')))
                    .Trim();
            }

            private async Task InstallAsync()
            {
                _body.Children.Clear();
                _buttons.Children.Clear();
                var status = Text(T("Préparation…", "Preparing…"));
                var bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 6 };
                _body.Children.Add(Text(T($"Mise à jour vers SMA-X {_release.Version}", $"Updating to SMA-X {_release.Version}"), bold: true));
                _body.Children.Add(status);
                _body.Children.Add(bar);
                _cancel = new CancellationTokenSource();
                var cancel = AddButton(T("Annuler", "Cancel"), () => _cancel.Cancel());
                var progress = new Progress<(UpdateStage Stage, double Fraction)>(p =>
                {
                    bar.IsIndeterminate = p.Stage != UpdateStage.Download;
                    bar.Value = p.Fraction;
                    status.Text = p.Stage switch
                    {
                        UpdateStage.Download => T($"Téléchargement de {_platform.ArchiveName}… {p.Fraction:P0}", $"Downloading {_platform.ArchiveName}… {p.Fraction:P0}"),
                        UpdateStage.Verify => T("Vérification de l'archive et des nouveaux exécutables…", "Checking the archive and the new executables…"),
                        _ => T("Installation…", "Installing…")
                    };
                    if (p.Stage == UpdateStage.Install)
                    {
                        _installing = true;
                        cancel.IsEnabled = false;
                    }
                });
                try
                {
                    using var http = UpdateChecker.CreateClient(TimeSpan.FromMinutes(30));
                    var installer = new UpdateInstaller(http, _platform, _directory);
                    await Task.Run(() => installer.InstallAsync(_release, progress, _cancel.Token));
                    _installing = false;
                    ShowDone();
                }
                catch (OperationCanceledException)
                {
                    _installing = false;
                    ShowOffer();
                }
                catch (UpdateException e)
                {
                    _installing = false;
                    ErrorReporter.Log("Mise à jour", e);
                    ShowFailure(e.Failure);
                }
                catch (Exception e)
                {
                    _installing = false;
                    ErrorReporter.Log("Mise à jour", e);
                    ShowFailure(UpdateFailure.Replace);
                }
            }

            private void ShowDone()
            {
                SetAvailable(null);
                _body.Children.Clear();
                _buttons.Children.Clear();
                _body.Children.Add(Text(T($"SMA-X {_release.Version} est installé", $"SMA-X {_release.Version} is installed"), bold: true));
                _body.Children.Add(Text(T("Redémarrez pour utiliser la nouvelle version. Les autres logiciels de la suite déjà ouverts passeront à la nouvelle version à leur prochain lancement.",
                    "Restart to use the new version. The other programs of the suite already open will use it at their next start.")));
                AddButton(T("Redémarrer maintenant", "Restart now"), Restart, accent: true);
                AddButton(T("Plus tard", "Later"), Close);
            }

            /// <summary>Ferme la fenêtre principale (qui peut encore demander d'enregistrer), puis lance la nouvelle version.</summary>
            private void Restart()
            {
                var executable = Environment.ProcessPath!;
                Close();
                if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } main }) return;
                main.Closed += (_, _) =>
                {
                    try { UpdateInstaller.Start(executable); }
                    catch (Exception e) { ErrorReporter.Log("Mise à jour : redémarrage", e); }
                };
                main.Close();
            }

            private void ShowFailure(UpdateFailure failure)
            {
                _body.Children.Clear();
                _buttons.Children.Clear();
                _body.Children.Add(Text(T("La mise à jour n'a pas pu se faire", "The update could not be done"), bold: true));
                _body.Children.Add(Text(failure switch
                {
                    UpdateFailure.ReadOnlyFolder => T("Ce dossier n'accepte pas l'écriture.", "This folder is read-only."),
                    UpdateFailure.Download => T("Le téléchargement a échoué : vérifiez la connexion à Internet.", "The download failed: check the Internet connection."),
                    UpdateFailure.Checksum => T("L'archive téléchargée ne correspond pas à son empreinte SHA-256 : elle n'a pas été installée.",
                        "The downloaded archive does not match its SHA-256 checksum: it was not installed."),
                    UpdateFailure.Archive => T("L'archive n'a pas les exécutables attendus pour ce poste.", "The archive does not hold the expected executables for this computer."),
                    UpdateFailure.SelfTest => T("Un nouvel exécutable n'a pas passé sa vérification : il n'a pas été installé.",
                        "A new executable failed its check: it was not installed."),
                    _ => T("Un fichier n'a pas pu être remplacé (antivirus, fichier ouvert) : l'ancienne version a été remise en place.",
                        "A file could not be replaced (antivirus, open file): the old version was put back.")
                }));
                _body.Children.Add(Text(T($"Rien n'a changé. Vous pouvez télécharger {_platform.ArchiveName} vous-même sur la page des versions. Le détail est dans le journal : {ErrorReporter.LogDirectory}",
                    $"Nothing changed. You can download {_platform.ArchiveName} yourself from the releases page. Details are in the log: {ErrorReporter.LogDirectory}"), muted: true));
                AddButton(T("Ouvrir la page des versions", "Open the releases page"), () => Open(this, _release.Page), accent: true);
                AddButton(T("Fermer", "Close"), Close);
            }
        }
    }
}
