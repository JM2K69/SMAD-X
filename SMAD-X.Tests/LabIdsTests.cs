using SMADX.Models;
using SMADX.Services.Labs;
using SMAGX.Labs;
using SMARX.Models;
using SMARX.Services.Labs;

namespace SMADX.Tests;

/// <summary>
/// Un exercice reçu d'ailleurs (un forum, un collègue) dont l'identifiant est un chemin : il ne doit ni s'ouvrir, ni faire
/// écrire Studio hors du dossier choisi, ni glisser « ..\ » dans le nom de copie proposé.
/// </summary>
public class LabIdsTests
{
    [Theory]
    [InlineData("ad1-decouverte", true)]
    [InlineData("TP.3_partages", true)]
    [InlineData("sécurité-1", true)]
    [InlineData("a-deux", true)]
    [InlineData("", false)]
    [InlineData("..", false)]
    [InlineData("a..b", false)]
    [InlineData(".cache", false)]
    [InlineData("fin.", false)]
    [InlineData("mon exercice", false)]
    [InlineData("..\\..\\Desktop\\x", false)]
    [InlineData("C:\\Users\\prof\\Projets\\app", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("CON", false)]
    [InlineData("nul.txt", false)]
    public void ValidIds_AreSafeFolderNames(string id, bool valid) => Assert.Equal(valid, LabIds.IsValid(id));

    [Theory]
    [InlineData("ad1-decouverte", "ad1-decouverte")]
    [InlineData("mon exercice", "mon exercice")]
    [InlineData("C:\\Users\\prof", "C__Users_prof")]
    [InlineData("..", "_")]
    [InlineData("CON", "_CON")]
    [InlineData("a\u0000b", "a_b")]
    public void FileNames_KeepHarmlessIds_AndNeutraliseTheOthers(string id, string expected) => Assert.Equal(expected, LabIds.ForFileName(id));

    [Theory]
    [InlineData("..\\..\\Desktop\\x")]
    [InlineData("../../etc")]
    [InlineData("C:\\Users\\prof")]
    [InlineData("\\\\serveur\\partage")]
    public void FileNames_NeverLeaveTheFolder(string id)
    {
        var name = LabIds.ForFileName(id);
        Assert.DoesNotContain("..", name);
        Assert.DoesNotContain(name, c => c is '/' or '\\' or ':');
        Assert.False(LabIds.IsHarmless(id));
    }

    [Theory]
    [InlineData("..\\..\\..\\Desktop\\x")]
    [InlineData("../../../Desktop/x")]
    [InlineData("C:\\Users\\prof\\Projets\\app")]
    public void Studio_WritesUnderTheChosenFolder_WhateverTheId(string id)
    {
        var chosen = Directory.CreateTempSubdirectory("smadx-labids-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(chosen, "README.md"), "à garder");
            foreach (var root in new[] { LabProject.RootFor(chosen, id), LabProject.RootForNew(chosen, id), SmarxLabProject.RootForNew(chosen, id), SmagxLabProject.RootForNew(chosen, id) })
            {
                Assert.True(LabIds.IsInside(chosen, root), root);
                Assert.NotEqual(Path.GetFullPath(chosen), Path.GetFullPath(root));
            }
            Assert.True(LabIds.IsInside(chosen, LabProject.Create(LabProject.RootFor(chosen, id), "fr-FR").LabPath(id)));
            Assert.Equal("à garder", File.ReadAllText(Path.Combine(chosen, "README.md")));
        }
        finally { Directory.Delete(chosen, recursive: true); }
    }

    [Fact]
    public void IsInside_ComparesFullPaths()
    {
        var root = Path.Combine(Path.GetTempPath(), "classe");
        Assert.True(LabIds.IsInside(root, Path.Combine(root, "tp1")));
        Assert.True(LabIds.IsInside(root, root));
        Assert.False(LabIds.IsInside(root, Path.Combine(root, "..", "autre")));
        Assert.False(LabIds.IsInside(root, root + "-voisin"));
    }

    [Fact]
    public void AnExerciseWhoseIdIsAPath_IsRefused_InTheThreeTools()
    {
        var service = new LabService();
        var lab = service.BuiltInLabs()[0];
        var json = service.Serialize(lab);
        var trapped = json.Replace($"\"Id\": \"{lab.Id}\"", "\"Id\": \"..\\\\..\\\\Desktop\\\\x\"");
        Assert.NotEqual(json, trapped);
        Assert.Contains("sortirait", Assert.Throws<LabFormatException>(() => service.Parse(trapped)).Message);

        var smagx = SmagxBuiltInLabs.All()[0];
        smagx.Id = "../../Desktop/x";
        Assert.Throws<InvalidDataException>(() => SmagxLabService.Parse(SmagxLabService.Serialize(smagx)));

        var smarx = new SmarxLab { Id = "C:\\Users\\prof\\app" };
        Assert.Throws<InvalidDataException>(() => SmarxLabService.Parse(SmarxLabService.Serialize(smarx)));
    }

    [Fact]
    public void SuggestedFileNames_KeepOnlyTheSafePart()
    {
        foreach (var name in new[]
                 {
                     LabSubmissionService.SuggestedFileName("..\\..\\x", "Alice Martin"),
                     SmarxLabService.SubmissionFileName("..\\..\\x", "Alice Martin"),
                     SmagxLabService.SubmissionFileName("../../x", "Alice Martin"),
                     LabService.SubjectFileName("..\\x", "fr-FR"),
                 })
        {
            Assert.DoesNotContain("..", name);
            Assert.DoesNotContain(name, c => c is '/' or '\\');
        }
        Assert.Equal("ad1_Alice Martin" + LabSubmissionService.FileExtension, LabSubmissionService.SuggestedFileName("ad1", "Alice Martin"));
    }

    [Fact]
    public void Validators_RejectUnsafeIds()
    {
        var lab = new LabService().BuiltInLabs()[0];
        lab.Id = "a..b";
        Assert.Contains(LabValidator.Validate(lab, "fr-FR", DateTime.Now).Issues, i => i.Level == LabIssueLevel.Error && i.Message.Contains("« .. »"));

        var smagx = SmagxBuiltInLabs.All()[0];
        smagx.Id = "mon exercice";
        Assert.Contains(SmagxLabValidator.Check(smagx, "fr-FR"), i => i.Level == LabIssueLevel.Error && i.Message.Contains("identifiant"));

        Assert.Contains(SmarxLabValidator.Check(new SmarxLab { Id = "x/y" }, null, "fr-FR"), i => i.Level == LabIssueLevel.Error && i.Message.Contains("identifiant"));
    }
}
