using System.Text;
using SMADX.Models;
using SMADX.Services;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Les chaînes que le script d'import écrit dans le JSON : un caractère de contrôle dans une seule description (le saut
/// de ligne manuel de Word, U+000B, par exemple) rendait tout le fichier illisible.
/// </summary>
public class ImportScriptJsonTests
{
    private static async Task<string> ScriptAsync()
    {
        var path = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(path));
        return await File.ReadAllTextAsync(path);
    }

    [Fact]
    public async Task ConvertToJsonString_EscapesEveryControlCharacter()
    {
        var script = await ScriptAsync();

        Assert.Contains("[regex]::Replace($str, '[\\x00-\\x1F]', { param($m) '\\u{0:x4}' -f [int]$m.Value[0] })", script);
    }

    /// <summary>
    /// La fonction du script, exécutée sur une description qui contient U+000B, U+0001, U+0000, U+001F et une séquence
    /// ANSI : SMAD-X relit le fichier et retrouve la description à l'identique.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task Description_WithControlCharacters_IsReadBackIntact(string shell)
    {
        var script = await ScriptAsync();
        var helpers = script[script.IndexOf("function ConvertTo-JsonString", StringComparison.Ordinal)..script.IndexOf("# ── 4. Collect GPOs", StringComparison.Ordinal)];
        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine(helpers)
            .AppendLine("$s = 'Ligne 1' + [char]11 + 'Ligne 2' + [char]1 + [char]0 + [char]31 + \"`n`r`t\" + '\"\\' + [char]27 + '[8m fin'")
            .AppendLine("ConvertTo-JsonString $s");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        var escaped = (await PowerShellRunner.RunAsync(shell, "-File", harnessPath)).TrimEnd('\r', '\n');
        var path = TempFile(".smad-x.json");
        await File.WriteAllTextAsync(path,
            $"{{\"Version\":{ADRootDocument.CurrentVersion},\"Domain\":{{\"Name\":\"corp.local\",\"Type\":\"Domain\"," +
            $"\"DistinguishedName\":\"DC=corp,DC=local\",\"Description\":\"{escaped}\",\"Children\":[]}}}}");

        var result = await new ADDataService().LoadDocumentAsync(path);

        Assert.True(result.Status == DocumentLoadStatus.Loaded, result.Error);
        Assert.Equal("Ligne 1\vLigne 2\u0001\0\u001f\n\r\t\"\\\u001b[8m fin", result.Document!.Domain.Description);
    }
}
