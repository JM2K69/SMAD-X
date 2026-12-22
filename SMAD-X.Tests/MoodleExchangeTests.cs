using System.IO.Compression;
using SMADX.Services.Moodle;

namespace SMADX.Tests;

/// <summary>L'aller-retour Moodle par fichiers : le ZIP des travaux remis, la feuille d'évaluation, le ZIP de feedback.</summary>
public sealed class MoodleExchangeTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("smadx-moodle-tests-").FullName;

    public void Dispose() => Directory.Delete(_work, recursive: true);

    private string Zip(params (string Name, string Text)[] entries)
    {
        var path = Path.Combine(_work, Guid.NewGuid().ToString("N") + ".zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(text);
        }
        return path;
    }

    [Theory]
    [InlineData("Ada Lovelace_123_assignsubmission_file_copie.json", "Ada Lovelace", "123", "copie.json")]
    [InlineData("Ada_B Lovelace_123_assignsubmission_file_", "Ada_B Lovelace", "123", "")]
    [InlineData("Participant_9_assignsubmission_file_a_b.json", "Participant", "9", "a_b.json")]
    public void Participants_AreReadFromMoodlesNames(string name, string student, string id, string file)
    {
        Assert.Equal(new MoodleParticipant(student, id), MoodleParticipant.Parse(name, out var rest));
        Assert.Equal(file, rest);
    }

    [Fact]
    public void Zip_WithOrWithoutFolders_GivesOneFlatFilePerCopy_AndNothingOutsideTheFolder()
    {
        var zip = Zip(("Ada Lovelace_1_assignsubmission_file_/copie.json", "a"), ("Bob_2_assignsubmission_file_copie.json", "b"),
            ("Cléo_3_assignsubmission_file_/rapport.docx", "c"), ("../../evil.json", "e"), ("C:\\temp\\pire.json", "p"), ("con.json", "r"));
        var target = Path.Combine(_work, "sous", "copies");
        var result = MoodleZip.ExtractInto(zip, target, n => n.EndsWith(".json"));
        Assert.Equal(["Ada Lovelace_1_assignsubmission_file_copie.json", "Bob_2_assignsubmission_file_copie.json", "_con.json", "evil.json", "pire.json"],
            Directory.GetFiles(target).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.All(result.Files, f => Assert.Equal(target, Path.GetDirectoryName(f)));
        Assert.Single(result.Skipped);
        Assert.Equal([target], Directory.GetFileSystemEntries(Path.Combine(_work, "sous")));
    }

    [Fact]
    public void Zip_PlayedAgain_AddsOnlyWhatChanged()
    {
        var target = Path.Combine(_work, "copies");
        var name = "Ada_1_assignsubmission_file_copie.smadx-submission.json";
        MoodleZip.ExtractInto(Zip((name, "v1")), target, _ => true);
        MoodleZip.ExtractInto(Zip((name, "v1")), target, _ => true);
        Assert.Single(Directory.GetFiles(target));
        var again = MoodleZip.ExtractInto(Zip((name, "v2")), target, _ => true);
        Assert.Equal("Ada_1_assignsubmission_file_copie (2).smadx-submission.json", Path.GetFileName(again.Files[0]));
        Assert.Equal("1", MoodleParticipant.OfFile(again.Files[0])!.Id);
    }

    [Fact]
    public void Worksheet_KeepsMoodlesColumns_FillsGradesAndComments_AndNamesTheRest()
    {
        var sheet = "\uFEFFIdentifiant,\"Nom complet\",Statut,Note,\"Note maximale\",\"Dernière modification (note)\",\"Feedback par commentaires\"\r\n"
            + "\"Participant 11\",\"Ada Lovelace\",Remis,,\"40,00\",\"lundi 3 novembre 2025, 10:12\",\r\n"
            + "\"Participant 12\",\"Bob, dit \"\"B\"\"\",Remis,\"5,00\",\"40,00\",-,\"déjà\"\r\n";
        var result = MoodleWorksheet.Fill(sheet, [new("11", "Ada", 15.5, 20, "Bien <vu>\nà revoir"), new("99", "Zoé", 3, 20)]);
        var rows = MoodleWorksheet.Read(result.Text, ',');
        Assert.Equal(["Participant 11", "Ada Lovelace", "Remis", "31.00", "40,00", "lundi 3 novembre 2025, 10:12", "Bien &lt;vu&gt;<br>à revoir"], rows[1]);
        Assert.Equal(["Participant 12", "Bob, dit \"B\"", "Remis", "5,00", "40,00", "-", "déjà"], rows[2]);
        Assert.Equal((1, "Zoé", "Bob, dit \"B\""), (result.Filled, Assert.Single(result.NotInSheet), Assert.Single(result.WithoutGrade)));
    }

    [Fact]
    public void Worksheet_InEnglish_OrSavedAgainBySpreadsheet_IsRead()
    {
        var result = MoodleWorksheet.Fill("Identifier;Full name;Grade;Maximum Grade\nParticipant 4;Ada;;20\n", [new("4", "Ada", 12, 20)]);
        Assert.Contains("\"Participant 4\";Ada;12.00;20", result.Text);
        Assert.Throws<InvalidDataException>(() => MoodleWorksheet.Fill("Nom;Prénom\nLovelace;Ada\n", []));
        Assert.Throws<InvalidDataException>(() => MoodleWorksheet.Fill("Nom,Note\nLovelace,12\n", []));
    }

    [Fact]
    public void ANewWorksheet_HasTheColumnsMoodleReads_InBothLanguages()
    {
        MoodleGrade[] grades = [new("4", "Ada", 12, 20, "Bien")];
        Assert.Equal(["Participant 4", "Ada", "12.00", "20.00", "-", "Bien"], MoodleWorksheet.Read(MoodleWorksheet.Create(grades, true).Text, ',')[1]);
        Assert.StartsWith("Identifier,", MoodleWorksheet.Create(grades, false).Text);
        Assert.Equal(1, MoodleWorksheet.Fill(MoodleWorksheet.Create(grades, true).Text, grades).Filled);
    }

    [Fact]
    public void Feedback_IsNamedForEachParticipant()
    {
        var pdf = Path.Combine(_work, "cr.pdf");
        File.WriteAllText(pdf, "x");
        var zip = Path.Combine(_work, "retours.zip");
        Assert.Equal(1, MoodleZip.WriteFeedback(zip, [(new MoodleParticipant("Ada_B", "4"), pdf)]));
        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal("Ada B_4_assignfeedback_file_cr.pdf", archive.Entries.Single().FullName);
    }
}
