using System.Text;
using SMAGX.Fidelity;

namespace SMAGX.Tests;

/// <summary>
/// Les commandes du poste (cp, mv, ls, cat…) de chaque scénario de Fidelity/shell, rejouées sur SMAG-X, donnent ce
/// qu'ont donné un vrai bash et GNU coreutils 9.7 (Fidelity/shell/&lt;scénario&gt;.coreutils.txt, produit par
/// tools/SmagxShellCheck) : messages, codes de retour et état final des fichiers.
/// </summary>
public class ShellFidelityTests
{
    private static string Folder => Path.Combine(AppContext.BaseDirectory, "Fidelity", "shell");

    public static TheoryData<string> Scenarios()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(Folder, "*.txt").Where(f => !f.EndsWith(".coreutils.txt")).Order())
            data.Add(Path.GetFileNameWithoutExtension(file));
        return data;
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void Shell_GivesWhatRealCoreutilsGave(string scenario)
    {
        var steps = Transcript.Parse(File.ReadAllText(Path.Combine(Folder, scenario + ".txt")));
        var expected = Transcript.Read(File.ReadAllText(Path.Combine(Folder, scenario + ".coreutils.txt")));
        var actual = EngineReplay.Run(steps);

        Assert.Equal(expected.Count, actual.Count);
        var differences = new StringBuilder();
        for (var i = 0; i < expected.Count; i++)
        {
            var (e, a) = (expected[i], actual[i]);
            if (e == a) continue;
            differences.Append($"\n── {i + 1}. $ {e.Command}\n");
            if (e.ExitCode != a.ExitCode) differences.Append($"   code : attendu {e.ExitCode}, obtenu {a.ExitCode}\n");
            if (e.Out != a.Out) differences.Append($"   sortie attendue :\n{Show(e.Out)}   sortie obtenue :\n{Show(a.Out)}");
            if (e.Err != a.Err) differences.Append($"   erreur attendue :\n{Show(e.Err)}   erreur obtenue :\n{Show(a.Err)}");
        }
        Assert.True(differences.Length == 0, $"{scenario} diffère de GNU coreutils :{differences}");
    }

    private static string Show(string text) =>
        string.Concat(text.Split('\n').Select(l => "      |" + l.Replace("\t", "\\t") + "\n"));
}
