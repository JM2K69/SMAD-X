using Avalonia;
using SMADX.Services;
using SMAEX.PowerShell;
using SMAEX.Snapshots;

namespace SMAEX.App;

internal sealed class Program
{
    [STAThread]
    public static int Main(string[] args) => args is ["--self-test"]
        ? SelfTest(Console.Out)
        : BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Configuration d'Avalonia, aussi utilisée par le concepteur visuel
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Sous Linux, pas de menu global : les menus sont dans la fenêtre (voir SMAD-X, issue #8)
            .With(new X11PlatformOptions { UseDBusMenu = false })
            .WithInterFont()
            .WithEmojiFont()
            .LogToTrace();

    /// <summary>
    /// Vérification de l'exécutable publié, lancée par la CI de release (<c>SMAE-X --self-test</c>), sans fenêtre : la
    /// bibliothèque de relevé est embarquée, deux instantanés se comparent, et les textes existent dans les deux langues.
    /// </summary>
    internal static int SelfTest(TextWriter output)
    {
        try
        {
            var library = SmaexScripts.Library.Contains("function Get-SmaexAdFacts") && SmaexScripts.Collector(true).Contains("[string[]]$Dossiers");
            var a = new Snapshot { Facts = [new("ad", "", "user:a", "exists", Fact.True)] };
            var b = new Snapshot { Facts = [new("ad", "", "user:b", "exists", Fact.True)] };
            var diff = SnapshotDiff.Compare(a, b).Count == 2;
            var fr = SmaexText.Instance.Translate("Button.Generate", "fr-FR");
            var en = SmaexText.Instance.Translate("Button.Generate", "en-US");
            var texts = !fr.StartsWith('[') && !en.StartsWith('[') && fr != en;
#if SMAX_PRIVATE
            texts &= Faults.FaultCatalog.All.Count > 0;
            const string faults = ", faults ok";
#else
            const string faults = "";
#endif
            output.WriteLine($"SMAE-X {typeof(Program).Assembly.GetName().Version}: library {(library ? "ok" : "missing")}, diff {(diff ? "ok" : "unexpected")}, texts {(texts ? "ok" : "missing")}{faults}");
            return library && diff && texts ? 0 : 1;
        }
        catch (Exception ex)
        {
            output.WriteLine($"SMAE-X self-test failed: {ex}");
            return 1;
        }
    }
}
