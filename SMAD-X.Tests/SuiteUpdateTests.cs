using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using SMADX.Services.Updates;

namespace SMADX.Tests;

/// <summary>
/// La mise à jour de la suite contre un faux GitHub : la release lue par l'API ou, quand l'API refuse, par la page
/// « latest » ; l'archive vérifiée par son empreinte, ses seuls fichiers de la suite extraits ; l'échange des exécutables,
/// défait au moindre échec ; les restes effacés au lancement suivant.
/// </summary>
public sealed class SuiteUpdateTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smax-update-" + Guid.NewGuid().ToString("N"));
    private readonly string _install;

    public SuiteUpdateTests()
    {
        _install = Path.Combine(_root, "SMA-X");
        Directory.CreateDirectory(_install);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    /// <summary>Un faux serveur : une réponse par adresse, et la liste des demandes reçues.</summary>
    private sealed class FakeGitHub : HttpMessageHandler
    {
        public Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> Routes { get; } = new();
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add($"{request.Method} {url}");
            var response = Routes.TryGetValue(url, out var route) ? route(request) : new HttpResponseMessage(HttpStatusCode.NotFound);
            response.RequestMessage ??= request;
            return Task.FromResult(response);
        }

        public void Bytes(string url, byte[] content) =>
            Routes[url] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
    }

    private static string ApiJson(string tag, params (string Name, string Url, long Size)[] assets)
    {
        var list = string.Join(",", assets.Select(a => $$"""{"name":"{{a.Name}}","browser_download_url":"{{a.Url}}","size":{{a.Size}}}"""));
        return $$"""
            {"tag_name":"{{tag}}","html_url":"https://github.com/JM2K69/SMAD-X/releases/tag/{{tag}}","draft":false,"prerelease":false,
             "body":"## SMAD-X {{tag}}\n\n- feat: une nouveauté (abc1234)\n\n---\n\n### Téléchargements","assets":[{{list}}]}
            """;
    }

    private static string Download(string tag, string name) => $"https://github.com/JM2K69/SMAD-X/releases/download/{tag}/{name}";

    private static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, content) in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content);
            }
        return memory.ToArray();
    }

    private static string Sums(params (string Name, byte[] Content)[] files) =>
        string.Concat(files.Select(f => $"{Convert.ToHexString(SHA256.HashData(f.Content)).ToLowerInvariant()}  {f.Name}\n"));

    [Theory]
    [InlineData("v0.23.0", "0.23.0")]
    [InlineData("0.23.1", "0.23.1")]
    [InlineData("v1.2.3+abc123", "1.2.3")]
    [InlineData("v0.23.0-rc1", "0.23.0")]
    [InlineData("nightly", null)]
    [InlineData("v1.2", null)]
    public void ParseVersion_ReadsTags(string text, string? expected) =>
        Assert.Equal(expected, SuitePlatform.ParseVersion(text)?.ToString());

    [Fact]
    public void Parse_TakesTheArchiveOfThisSystem()
    {
        var json = ApiJson("v0.23.0",
            ("SMA-X-Windows.zip", Download("v0.23.0", "SMA-X-Windows.zip"), 170_000_000),
            ("SMA-X-macOS.zip", Download("v0.23.0", "SMA-X-macOS.zip"), 340_000_000),
            ("SHA256SUMS.txt", Download("v0.23.0", "SHA256SUMS.txt"), 300));

        var windows = UpdateChecker.Parse(json, SuitePlatform.WindowsX64)!;
        Assert.Equal(new Version(0, 23, 0), windows.Version);
        Assert.Equal(Download("v0.23.0", "SMA-X-Windows.zip"), windows.Archive.ToString());
        Assert.Equal(170_000_000, windows.ArchiveSize);
        Assert.Contains("une nouveauté", windows.Notes);
        Assert.Equal(Download("v0.23.0", "SMA-X-macOS.zip"), UpdateChecker.Parse(json, SuitePlatform.MacArm)!.Archive.ToString());
        // Pas d'archive Linux dans cette release : rien à proposer à un poste Linux
        Assert.Null(UpdateChecker.Parse(json, SuitePlatform.LinuxX64));
    }

    [Fact]
    public void Parse_RefusesAnAddressOutsideGitHubAndDrafts()
    {
        var elsewhere = ApiJson("v0.23.0", ("SMA-X-Windows.zip", "https://example.com/SMA-X-Windows.zip", 1),
            ("SHA256SUMS.txt", Download("v0.23.0", "SHA256SUMS.txt"), 1));
        Assert.Null(UpdateChecker.Parse(elsewhere, SuitePlatform.WindowsX64));
        var plain = ApiJson("v0.23.0", ("SMA-X-Windows.zip", "http://github.com/x.zip", 1), ("SHA256SUMS.txt", Download("v0.23.0", "SHA256SUMS.txt"), 1));
        Assert.Null(UpdateChecker.Parse(plain, SuitePlatform.WindowsX64));
        var draft = ApiJson("v0.23.0", ("SMA-X-Windows.zip", Download("v0.23.0", "SMA-X-Windows.zip"), 1),
            ("SHA256SUMS.txt", Download("v0.23.0", "SHA256SUMS.txt"), 1)).Replace("\"draft\":false", "\"draft\":true");
        Assert.Null(UpdateChecker.Parse(draft, SuitePlatform.WindowsX64));
    }

    [Fact]
    public async Task Latest_ReadsTheApi()
    {
        var github = new FakeGitHub();
        github.Routes[UpdateChecker.ApiLatest.ToString()] = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(ApiJson("v0.23.0", ("SMA-X-Linux.zip", Download("v0.23.0", "SMA-X-Linux.zip"), 5),
                ("SHA256SUMS.txt", Download("v0.23.0", "SHA256SUMS.txt"), 1)))
        };
        using var http = new HttpClient(github);
        var release = await new UpdateChecker(http, SuitePlatform.LinuxX64).LatestAsync();
        Assert.Equal("v0.23.0", release!.Tag);
        Assert.Contains("une nouveauté", release.Notes);
        // La page « latest » n'a pas répondu (404) : l'API seule
        Assert.Equal(["HEAD " + UpdateChecker.PageLatest, "GET " + UpdateChecker.ApiLatest], github.Requests);
    }

    /// <summary>La page « latest » redirige vers celle du tag : l'adresse finale est celle de la réponse.</summary>
    private static void LatestPage(FakeGitHub github, string tag) =>
        github.Routes[UpdateChecker.PageLatest.ToString()] = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Head, $"https://github.com/JM2K69/SMAD-X/releases/tag/{tag}")
        };

    [Fact]
    public async Task Latest_StopsAtTheLatestPage_WhenThisVersionIsTheLatest()
    {
        var github = new FakeGitHub();
        LatestPage(github, "v0.23.1");
        using var http = new HttpClient(github);
        var release = await new UpdateChecker(http, SuitePlatform.WindowsX64).LatestAsync(new Version(0, 23, 1));
        Assert.Equal(new Version(0, 23, 1), release!.Version);
        // Une seule demande, hors de la limite de l'API : un lancement ne coûte rien à la salle
        Assert.Equal(["HEAD " + UpdateChecker.PageLatest], github.Requests);
    }

    [Fact]
    public async Task Latest_AsksTheApi_WhenThePageShowsANewerVersion()
    {
        var github = new FakeGitHub();
        LatestPage(github, "v0.24.0");
        github.Routes[UpdateChecker.ApiLatest.ToString()] = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(ApiJson("v0.24.0", ("SMA-X-Windows.zip", Download("v0.24.0", "SMA-X-Windows.zip"), 170_000_000),
                ("SHA256SUMS.txt", Download("v0.24.0", "SHA256SUMS.txt"), 1)))
        };
        using var http = new HttpClient(github);
        var release = await new UpdateChecker(http, SuitePlatform.WindowsX64).LatestAsync(new Version(0, 23, 1));
        Assert.Equal(new Version(0, 24, 0), release!.Version);
        Assert.Equal(170_000_000, release.ArchiveSize);
        Assert.Contains("une nouveauté", release.Notes);
        Assert.Equal(["HEAD " + UpdateChecker.PageLatest, "GET " + UpdateChecker.ApiLatest], github.Requests);
    }

    [Fact]
    public async Task Latest_ProposesNothing_WhenTheApiShowsNoArchiveForThisSystem()
    {
        var github = new FakeGitHub();
        LatestPage(github, "v0.24.0");
        github.Routes[UpdateChecker.ApiLatest.ToString()] = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(ApiJson("v0.24.0", ("SMA-X-Windows.zip", Download("v0.24.0", "SMA-X-Windows.zip"), 1),
                ("SHA256SUMS.txt", Download("v0.24.0", "SHA256SUMS.txt"), 1)))
        };
        using var http = new HttpClient(github);
        Assert.Null(await new UpdateChecker(http, SuitePlatform.LinuxX64).LatestAsync(new Version(0, 23, 1)));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Latest_FallsBackToTheLatestPage_WhenTheApiIsLimited(HttpStatusCode limited)
    {
        var github = new FakeGitHub();
        github.Routes[UpdateChecker.ApiLatest.ToString()] = _ => new HttpResponseMessage(limited);
        LatestPage(github, "v0.24.1");
        using var http = new HttpClient(github);
        var release = await new UpdateChecker(http, SuitePlatform.MacIntel).LatestAsync(new Version(0, 23, 1));
        Assert.Equal(new Version(0, 24, 1), release!.Version);
        Assert.Equal(Download("v0.24.1", "SMA-X-macOS.zip"), release.Archive.ToString());
        Assert.Equal(Download("v0.24.1", "SHA256SUMS.txt"), release.Checksums.ToString());
        Assert.Equal(["HEAD " + UpdateChecker.PageLatest, "GET " + UpdateChecker.ApiLatest], github.Requests);
    }

    [Fact]
    public async Task Latest_IsNull_WithoutNetwork()
    {
        var github = new FakeGitHub();
        github.Routes[UpdateChecker.ApiLatest.ToString()] = _ => throw new HttpRequestException("pas de réseau");
        github.Routes[UpdateChecker.PageLatest.ToString()] = _ => throw new HttpRequestException("pas de réseau");
        using var http = new HttpClient(github);
        Assert.Null(await new UpdateChecker(http, SuitePlatform.WindowsX64).LatestAsync());
    }

    [Fact]
    public void Extract_TakesOnlyTheSuiteFilesOfThisProcessor()
    {
        var archive = Path.Combine(_root, "SMA-X-macOS.zip");
        File.WriteAllBytes(archive, Zip(
            ("Apple Silicon/SMAG-X", "arm"), ("Intel/SMAG-X", "intel"), ("Apple Silicon/LICENSE", "licence"),
            ("Apple Silicon/../SMAD-X", "évasion"), ("Apple Silicon/sous/SMAR-X", "sous-dossier"),
            ("Apple Silicon/script.sh", "inconnu"), ("SMAD-X", "racine")));
        var installer = new UpdateInstaller(new HttpClient(), SuitePlatform.MacArm, _install);

        var destination = Path.Combine(_root, "extrait");
        var names = installer.Extract(archive, destination);

        Assert.Equal(["SMAG-X", "LICENSE"], names);
        Assert.Equal("arm", File.ReadAllText(Path.Combine(destination, "SMAG-X")));
        Assert.Equal(["LICENSE", "SMAG-X"], Directory.GetFiles(destination).Select(f => Path.GetFileName(f)!).Order().ToArray());
        if (!OperatingSystem.IsWindows())
            Assert.True(File.GetUnixFileMode(Path.Combine(destination, "SMAG-X")).HasFlag(UnixFileMode.UserExecute));
    }

    [Fact]
    public void VerifyChecksum_ComparesWithTheReleaseSums()
    {
        var path = Path.Combine(_root, "a.zip");
        File.WriteAllBytes(path, [1, 2, 3]);
        UpdateInstaller.VerifyChecksum(path, "SMA-X-Linux.zip", Sums(("SMA-X-Windows.zip", [9]), ("SMA-X-Linux.zip", [1, 2, 3])));
        // Le « * » du mode binaire de sha256sum est accepté
        UpdateInstaller.VerifyChecksum(path, "SMA-X-Linux.zip", Sums(("*SMA-X-Linux.zip", [1, 2, 3])));
        Assert.Equal(UpdateFailure.Checksum, Assert.Throws<UpdateException>(() =>
            UpdateInstaller.VerifyChecksum(path, "SMA-X-Linux.zip", Sums(("SMA-X-Linux.zip", [4])))).Failure);
        Assert.Equal(UpdateFailure.Checksum, Assert.Throws<UpdateException>(() =>
            UpdateInstaller.VerifyChecksum(path, "SMA-X-Linux.zip", Sums(("SMA-X-Windows.zip", [1, 2, 3])))).Failure);
    }

    /// <summary>Une release 0.23.0 pour Windows sur le faux serveur ; l'archive a les trois logiciels et une licence.</summary>
    private (FakeGitHub GitHub, ReleaseInfo Release) Windows023(byte[]? sumsOverride = null)
    {
        var archive = Zip(("SMAD-X.exe", "smad 0.23"), ("SMAR-X.exe", "smar 0.23"), ("SMAG-X.exe", "smag 0.23"), ("LICENSE", "licence 0.23"));
        var github = new FakeGitHub();
        github.Bytes(Download("v0.23.0", "SMA-X-Windows.zip"), archive);
        github.Bytes(Download("v0.23.0", "SHA256SUMS.txt"), sumsOverride ?? Encoding.UTF8.GetBytes(Sums(("SMA-X-Windows.zip", archive))));
        return (github, ReleaseInfo.FromTag("v0.23.0", SuitePlatform.WindowsX64)!);
    }

    private void Installed(params string[] programs)
    {
        foreach (var program in programs) File.WriteAllText(Path.Combine(_install, program), program + " 0.22");
    }

    private string Read(string name) => File.ReadAllText(Path.Combine(_install, name));

    [Fact]
    public async Task Install_ReplacesTheProgramsOfTheFolder_AndKeepsTheOldOnesUntilCleanUp()
    {
        Installed("SMAD-X.exe", "SMAG-X.exe");
        var (github, release) = Windows023();
        var tested = new List<string>();
        var installer = new UpdateInstaller(new HttpClient(github), SuitePlatform.WindowsX64, _install)
        {
            SelfTest = (exe, _) =>
            {
                tested.Add(Path.GetFileName(exe));
                return Task.FromResult(true);
            }
        };
        var stages = new List<UpdateStage>();

        var files = await installer.InstallAsync(release, new SyncProgress(p => stages.Add(p.Stage)));

        Assert.Equal(["SMAD-X.exe", "SMAG-X.exe", "LICENSE"], files);
        Assert.Equal(["SMAD-X.exe", "SMAG-X.exe"], tested);
        Assert.Equal("smad 0.23", Read("SMAD-X.exe"));
        Assert.Equal("smag 0.23", Read("SMAG-X.exe"));
        Assert.Equal("licence 0.23", Read("LICENSE"));
        // Un dossier qui n'avait pas SMAR-X ne le reçoit pas
        Assert.False(File.Exists(Path.Combine(_install, "SMAR-X.exe")));
        // Les anciens restent à côté (sous Windows, celui qui tourne ne peut pas être effacé), le dossier de travail non
        Assert.Equal("SMAG-X.exe 0.22", Read("SMAG-X.exe.old"));
        Assert.False(Directory.Exists(Path.Combine(_install, UpdateInstaller.StagingFolder)));
        Assert.Equal([UpdateStage.Download, UpdateStage.Verify, UpdateStage.Install], stages.Distinct());

        File.WriteAllText(Path.Combine(_install, "notes.old"), "à moi");
        UpdateInstaller.CleanUp(_install, SuitePlatform.WindowsX64);
        Assert.Equal(["LICENSE", "SMAD-X.exe", "SMAG-X.exe", "notes.old"],
            Directory.GetFiles(_install).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Install_ChangesNothing_WhenTheChecksumDiffers()
    {
        Installed("SMAG-X.exe");
        var (github, release) = Windows023(Encoding.UTF8.GetBytes(Sums(("SMA-X-Windows.zip", [0]))));
        var installer = new UpdateInstaller(new HttpClient(github), SuitePlatform.WindowsX64, _install) { SelfTest = (_, _) => Task.FromResult(true) };

        var failure = await Assert.ThrowsAsync<UpdateException>(() => installer.InstallAsync(release));

        Assert.Equal(UpdateFailure.Checksum, failure.Failure);
        Assert.Equal(["SMAG-X.exe"], Directory.GetFileSystemEntries(_install).Select(f => Path.GetFileName(f)!).ToArray());
        Assert.Equal("SMAG-X.exe 0.22", Read("SMAG-X.exe"));
    }

    [Fact]
    public async Task Install_ChangesNothing_WhenANewExecutableFailsItsSelfTest()
    {
        Installed("SMAD-X.exe", "SMAG-X.exe");
        var (github, release) = Windows023();
        var installer = new UpdateInstaller(new HttpClient(github), SuitePlatform.WindowsX64, _install)
        {
            SelfTest = (exe, _) => Task.FromResult(!exe.EndsWith("SMAG-X.exe"))
        };

        var failure = await Assert.ThrowsAsync<UpdateException>(() => installer.InstallAsync(release));

        Assert.Equal(UpdateFailure.SelfTest, failure.Failure);
        Assert.Equal("SMAD-X.exe 0.22", Read("SMAD-X.exe"));
        Assert.Equal("SMAG-X.exe 0.22", Read("SMAG-X.exe"));
        Assert.False(File.Exists(Path.Combine(_install, "LICENSE")));
    }

    [Fact]
    public async Task Install_PutsTheOldFilesBack_WhenOneCannotBeReplaced()
    {
        Installed("SMAG-X.exe");
        // Un dossier « LICENSE » empêche de poser la licence, après l'échange de SMAG-X.exe
        Directory.CreateDirectory(Path.Combine(_install, "LICENSE"));
        var (github, release) = Windows023();
        var installer = new UpdateInstaller(new HttpClient(github), SuitePlatform.WindowsX64, _install) { SelfTest = (_, _) => Task.FromResult(true) };

        var failure = await Assert.ThrowsAsync<UpdateException>(() => installer.InstallAsync(release));

        Assert.Equal(UpdateFailure.Replace, failure.Failure);
        Assert.Equal("SMAG-X.exe 0.22", Read("SMAG-X.exe"));
        Assert.False(File.Exists(Path.Combine(_install, "SMAG-X.exe.old")));
    }

    [Fact]
    public async Task Install_Refuses_AnArchiveWithoutTheProgramsOfTheFolder()
    {
        Installed("SMAG-X.exe");
        var archive = Zip(("SMAD-X.exe", "smad 0.23"), ("LICENSE", "licence"));
        var github = new FakeGitHub();
        github.Bytes(Download("v0.23.0", "SMA-X-Windows.zip"), archive);
        github.Bytes(Download("v0.23.0", "SHA256SUMS.txt"), Encoding.UTF8.GetBytes(Sums(("SMA-X-Windows.zip", archive))));
        var installer = new UpdateInstaller(new HttpClient(github), SuitePlatform.WindowsX64, _install) { SelfTest = (_, _) => Task.FromResult(true) };

        var failure = await Assert.ThrowsAsync<UpdateException>(() => installer.InstallAsync(ReleaseInfo.FromTag("v0.23.0", SuitePlatform.WindowsX64)!));

        Assert.Equal(UpdateFailure.Archive, failure.Failure);
        Assert.Equal("SMAG-X.exe 0.22", Read("SMAG-X.exe"));
    }

    [Fact]
    public void Platforms_NameTheirArchivesAndExecutables()
    {
        Assert.Equal("SMAG-X.exe", SuitePlatform.WindowsX64.Executable("SMAG-X"));
        Assert.Equal("SMAG-X", SuitePlatform.LinuxX64.Executable("SMAG-X"));
        Assert.Equal(("SMA-X-macOS.zip", "Apple Silicon"), (SuitePlatform.MacArm.ArchiveName, SuitePlatform.MacArm.Folder));
        Assert.Equal(("SMA-X-macOS.zip", "Intel"), (SuitePlatform.MacIntel.ArchiveName, SuitePlatform.MacIntel.Folder));
        Assert.True(SuitePlatform.WindowsX64.IsSuiteFile("THIRD-PARTY-NOTICES.md"));
        Assert.False(SuitePlatform.WindowsX64.IsSuiteFile("SMAG-X"));
        Assert.False(SuitePlatform.WindowsX64.IsSuiteFile("SMAD-X.Studio.exe"));
        // Les tests ne tournent pas dans un exécutable publié : pas de mise à jour pour eux
        Assert.False(SuitePlatform.IsPublishedCopy(Environment.ProcessPath));
        Assert.Equal(typeof(SuitePlatform).Assembly.GetName().Version!.ToString(3), SuitePlatform.CurrentVersion.ToString());
    }

    /// <summary>Un IProgress qui rapporte tout de suite, sur le fil appelant (Progress&lt;T&gt; passe par un contexte).</summary>
    private sealed class SyncProgress(Action<(UpdateStage Stage, double Fraction)> report) : IProgress<(UpdateStage Stage, double Fraction)>
    {
        public void Report((UpdateStage Stage, double Fraction) value) => report(value);
    }
}
