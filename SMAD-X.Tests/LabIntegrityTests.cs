using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Intégrité des copies et des notes : notes du formateur signées par sa clé, copies piégées ou abîmées corrigées à
/// part, copie retouchée hors de SMAD-X qui ne se reprend pas en examen (et laisse une trace en entraînement),
/// identifiants des associations qui ne livrent pas le corrigé.
/// </summary>
public class LabIntegrityTests
{
    private static readonly DateTime Reference = new(2026, 12, 9, 9, 0, 0);
    private readonly LabService _labs = new();
    private readonly LabSubmissionService _submissions = new();

    public LabIntegrityTests()
    {
        TierConfigurationService.Instance.ResetToDefaults();
        LocalizationService.Instance.SetLanguage("fr-FR");
    }

    private static string Loc(string key) => LocalizationService.Instance[key];

    private static MarksKey NewKey() => MarksKey.FromBytes(RandomNumberGenerator.GetBytes(MarksKey.Length));

    private static LocalizedText Of(string text) => LocalizedText.Of(text, text);

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "smadx-tests", "integrity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Un exercice tiré d'une recette, avec une question écrite à noter à la main : l'exemplaire du formateur.</summary>
    private static LabDefinition Lab(bool exam = true)
    {
        var lab = LabRecipes.CreateLab(LabRecipes.All.Single(r => r.RuleId == "KRB-04"), "fr-FR", "integrity.local", Reference).Lab;
        lab.Exam = exam;
        lab.Questions = [new LabQuestion { Id = "q1", Kind = LabQuestionKind.Text, Points = 2, Title = Of("Quel est le nom de cette attaque ?") }];
        return lab;
    }

    private LabDefinition Subject(LabDefinition lab) => _labs.Parse(_labs.SerializeSubject(lab));

    /// <summary>La copie d'un apprenant, enregistrée par SMAD-X (scellée).</summary>
    private string Submit(LabDefinition received, string student, string answer, string? folder = null)
    {
        var session = LabSession.Begin(received, Reference);
        var path = folder == null ? TempFile(LabSubmissionService.FileExtension)
                                  : Path.Combine(folder, LabSubmissionService.SuggestedFileName(received.Id, student));
        _submissions.SaveFile(session.ToSubmission(student, session.NewWorkingCopy(), [], Reference.AddMinutes(30),
            new Dictionary<string, LabAnswer> { ["q1"] = new() { Text = answer } }), path);
        return path;
    }

    /// <summary>La copie retouchée dans un éditeur de texte : son sceau ne correspond plus.</summary>
    private static void Tamper(string path, Action<JsonObject> change)
    {
        var node = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        change(node);
        File.WriteAllText(path, node.ToJsonString());
    }

    private static SubmissionMarks MarksFor(LabDefinition lab, LabSubmission submission, double points, string? comment = null) => new()
    {
        LabId = lab.Id, SessionId = submission.SessionId, Comment = comment,
        Questions = { ["q1"] = new QuestionMark { Points = points, Answer = submission.Answers["q1"].Signature() } }
    };

    // ─── Notes du formateur signées ──────────────────────────────────────────

    [Fact]
    public void HandMarks_CountOnlyWhenSignedWithTheTrainerKey()
    {
        var lab = Lab();
        var path = Submit(Subject(lab), "Lou", "Une attaque hors ligne sur le ticket.");
        var submission = _submissions.LoadFile(path);
        var key = NewKey();

        // Signées par le formateur : elles comptent (accents, guillemets et espaces insécables compris)
        SubmissionMarksService.Save(MarksFor(lab, submission, 2, "Très bien vu : « hors ligne »."), path, key);
        Assert.Contains("\"Mac\"", File.ReadAllText(SubmissionMarksService.MarksPath(path)));
        var signed = SubmissionGrader.Grade(lab, path, "fr-FR", key);
        Assert.Equal(2, signed.Question(lab.Questions[0])!.EarnedPoints);
        Assert.Equal("Très bien vu : « hors ligne ».", signed.Marks!.Comment);
        Assert.Null(signed.UnsignedMarks);
        Assert.DoesNotContain(signed.Issues, i => i.Message == SubmissionGrader.UnsignedMarksMessage("fr-FR"));

        // Retouchées après coup (2 points devenus 1,5) : la signature ne correspond plus
        Tamper(SubmissionMarksService.MarksPath(path), n => n["Questions"]!["q1"]!["Points"] = 1.5);
        var edited = SubmissionGrader.Grade(lab, path, "fr-FR", key);
        Assert.Null(edited.Marks);
        Assert.Equal(1.5, edited.UnsignedMarks!.Questions["q1"].Points);
        Assert.Equal(1, edited.ToReview);
        Assert.Contains(edited.Issues, i => i.Level == LabIssueLevel.Warning && i.Message == SubmissionGrader.UnsignedMarksMessage("fr-FR"));

        // Forgées par l'apprenant avec sa propre clé, ou sans signature (notes d'une version précédente de Studio)
        SubmissionMarksService.Save(MarksFor(lab, submission, 2), path, NewKey());
        Assert.Null(SubmissionGrader.Grade(lab, path, "fr-FR", key).Marks);
        Tamper(SubmissionMarksService.MarksPath(path), n => { n.Remove("Mac"); n["FormatVersion"] = 1; });
        var unsigned = SubmissionGrader.Grade(lab, path, "fr-FR", key);
        Assert.Null(unsigned.Marks);
        Assert.NotNull(unsigned.UnsignedMarks);
        Assert.Equal(0, unsigned.Question(lab.Questions[0])!.EarnedPoints);

        // Sans clé, les notes ne sont pas lues du tout
        var noKey = SubmissionGrader.Grade(lab, path, "fr-FR");
        Assert.Null(noKey.Marks);
        Assert.Null(noKey.UnsignedMarks);
    }

    [Fact]
    public void MarksKey_LivesInTheTrainerFolder_ElseInTheLocalProfile_AndIsCreatedAtTheFirstMark()
    {
        var project = LabProject.Create(TempDir(), "fr-FR");
        var labPath = Path.Combine(project.TrainerFolder, "examen" + LabService.FileExtension);
        var key = MarksKey.ForLab(labPath);
        Assert.Equal(Path.Combine(project.TrainerFolder, MarksKey.FileNameFr), key.FilePath);
        Assert.Equal(Path.Combine(MarksKey.LocalFolder, MarksKey.FileNameEn), MarksKey.ForLab(TempFile(LabService.FileExtension)).FilePath);
        Assert.Equal(MarksKey.Local().FilePath, MarksKey.ForLab(null).FilePath);
        Assert.False(File.Exists(key.FilePath));

        // Pas de clé : rien ne se vérifie, et la première signature la crée (32 octets tirés au hasard)
        var content = new JsonObject { ["Points"] = 2 };
        content["Mac"] = "00";
        Assert.False(key.Verify(content));
        content["Mac"] = key.Sign(content);
        Assert.Equal(MarksKey.Length, new FileInfo(key.FilePath!).Length);
        Assert.True(MarksKey.ForLab(labPath).Verify(content)); // relue depuis son fichier
        Assert.False(NewKey().Verify(content));
        Assert.DoesNotContain(Directory.EnumerateFiles(project.HandOutFolder, "*", SearchOption.AllDirectories), f => f.EndsWith(".key"));

        // Une clé abîmée ne signe plus et ne vérifie plus rien
        File.WriteAllBytes(key.FilePath!, [1, 2, 3]);
        Assert.Throws<IOException>(() => MarksKey.ForLab(labPath).Sign(new JsonObject()));
        Assert.False(MarksKey.ForLab(labPath).Verify(content));
    }

    // ─── Copies piégées ou abîmées ───────────────────────────────────────────

    [Fact]
    public void TrappedOrDamagedCopies_GetTheirOwnLine_AndTheOthersAreGraded()
    {
        var lab = Lab();
        var folder = TempDir();
        var good = Submit(Subject(lab), "Lou", "Kerberoasting", folder);
        var json = File.ReadAllText(good);
        string Write(string name, string content)
        {
            var path = Path.Combine(folder, name + LabSubmissionService.FileExtension);
            File.WriteAllText(path, content);
            return path;
        }
        string Edit(Action<JsonObject> change)
        {
            var node = JsonNode.Parse(json)!.AsObject();
            change(node);
            return node.ToJsonString();
        }

        var duplicate = Write("double", new Regex("\"Student\"\\s*:").Replace(json, "\"Student\": \"Sam\", \"Student\":", 1));
        var nullHints = Write("indices-null", Edit(n => n["HintsUsed"] = null));
        var nullChildren = Write("enfants-null", Edit(n => n["Work"]!["Domain"]!["Children"] = null));
        var nullAnswers = Write("reponses-null", Edit(n => n["Answers"] = null));
        var array = Write("tableau", "[]");
        var sealNumber = Write("sceau-nombre", Edit(n => n["Seal"] = 1));
        // Plus de 50 Mo : refusée sans être lue (le fichier est réservé sur le disque, pas écrit)
        string Huge(string name)
        {
            var path = Path.Combine(folder, name + LabSubmissionService.FileExtension);
            using (var stream = File.Create(path)) stream.SetLength(StrictJson.MaxFileBytes + 1);
            return path;
        }
        var huge = Huge("trop-gros");
        Assert.Null(StrictJson.TooLarge(good, "fr-FR"));

        var rows = SubmissionGrader.GradeAll(lab, [good, duplicate, nullHints, nullChildren, nullAnswers, array, sealNumber, huge], "fr-FR");

        Assert.Equal(8, rows.Count);
        var graded = Assert.Single(rows, r => r.Path == good); // les lignes sont rangées par nom
        Assert.True(graded.Graded, string.Join(" | ", graded.Issues.Select(i => i.Message)));
        Assert.DoesNotContain(graded.Issues, i => i.Level == LabIssueLevel.Error);
        foreach (var row in rows.Where(r => r.Path != good))
        {
            Assert.False(row.Graded, row.Path);
            Assert.Equal(Path.GetFileName(row.Path), row.Student); // la ligne porte le nom du fichier
            Assert.Contains(row.Issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Copie illisible"));
        }
        // Le sceau lui-même : rompu s'il n'est pas une chaîne, absent s'il est null (plus d'exception)
        Assert.Equal(SubmissionSeal.Broken, SubmissionSealer.Check(new JsonObject { ["Seal"] = 1 }));
        Assert.Equal(SubmissionSeal.Missing, SubmissionSealer.Check(new JsonObject { ["Seal"] = null }));
        Assert.Contains(Assert.Single(rows, r => r.Path == huge).Issues, i => i.Message == "Copie illisible : fichier trop volumineux (51 Mo, 50 Mo au plus).");
        Assert.Null(LabSubmissionService.ReadLabId(huge)); // un lot de copies la range parmi les fichiers illisibles
        File.Delete(huge);
    }

    // ─── Reprise d'une copie retouchée hors de SMAD-X ────────────────────────

    [Fact]
    public void ResumingATamperedCopy_LeavesASealedTrace_ThatTheGraderReports()
    {
        var lab = Lab(exam: false);
        var path = Submit(lab, "Lou", "Kerberoasting");
        Tamper(path, n => n["ElapsedMinutes"] = 5);
        var tampered = _submissions.LoadFile(path);
        Assert.Equal(SubmissionSeal.Broken, tampered.SealCheck);

        // Reprise : le nouveau sceau est valide, la trace est dedans
        var session = LabSession.Resume(tampered, Reference.AddHours(1));
        _submissions.SaveFile(session.ToSubmission("Lou", tampered.Work, [], Reference.AddHours(2), tampered.Answers), path);
        var resaved = _submissions.LoadFile(path);
        Assert.Equal(SubmissionSeal.Valid, resaved.SealCheck);
        var trace = Assert.Single(resaved.AlteredResumes!);
        Assert.Equal(SubmissionSeal.Broken, trace.Seal);
        Assert.Equal(Reference.AddHours(1), trace.At);

        // Une reprise normale garde la trace sans l'allonger ; une copie sans sceau en ajoute une
        Assert.Single(LabSession.Resume(resaved, Reference.AddHours(3)).AlteredResumes);
        Tamper(path, n => n.Remove("Seal"));
        Assert.Equal(new[] { SubmissionSeal.Broken, SubmissionSeal.Missing }, LabSession.Resume(_submissions.LoadFile(path), Reference.AddHours(3)).AlteredResumes.Select(a => a.Seal));

        // Studio la signale en erreur ; retirer la trace à la main rompt le sceau
        _submissions.SaveFile(session.ToSubmission("Lou", tampered.Work, [], Reference.AddHours(2), tampered.Answers), path);
        var row = SubmissionGrader.Grade(lab, path, "fr-FR");
        Assert.Contains(row.Issues, i => i.Level == LabIssueLevel.Error && i.Message.Contains("puis reprise dans SMAD-X (1 fois"));
        Tamper(path, n => n.Remove("AlteredResumes"));
        Assert.Equal(SubmissionSeal.Broken, _submissions.LoadFile(path).SealCheck);

        // Une copie jamais retouchée n'écrit rien de plus
        Assert.DoesNotContain("AlteredResumes", File.ReadAllText(Submit(lab, "Sam", "Kerberoasting")));
    }

    private static MainWindowViewModel NewMain(FakeDialogService dialogs, string? recovery = null) =>
        new(dialogs) { RecoveryFolder = recovery ?? Path.Combine(Path.GetTempPath(), "smadx-tests", "recovery-" + Guid.NewGuid().ToString("N")) };

    [Fact]
    public async Task AnExamCopyEditedOutsideSmadx_IsNotResumed_WhileAPracticeCopyIs_WithATrace()
    {
        // Examen : sceau rompu ou absent, la copie ne se reprend pas (SMAD-X la rescellerait)
        foreach (Action<JsonObject> change in new Action<JsonObject>[] { n => n["ElapsedMinutes"] = 5, n => n.Remove("Seal") })
        {
            var exam = Submit(Subject(Lab()), "Lou", "Kerberoasting");
            Tamper(exam, change);
            var dialogs = new FakeDialogService();
            var main = NewMain(dialogs);
            await main.OpenStartupFileAsync(exam);
            Assert.Null(dialogs.LastLab);
            Assert.False(main.IsLabMode);
            Assert.Equal([Loc("Lab.Altered.ExamRefused")], dialogs.Messages);
            Assert.Equal(Loc("Lab.Altered.ExamRefused.Status"), main.StatusMessage);
        }

        // Une copie d'examen intacte se reprend comme avant
        var intact = new FakeDialogService();
        await NewMain(intact).OpenStartupFileAsync(Submit(Subject(Lab()), "Lou", "Kerberoasting"));
        Assert.NotNull(intact.LastLab);

        // Entraînement : reprise, avec une remarque, et la copie enregistrée en garde la trace scellée
        var practice = Submit(Subject(Lab(exam: false)), "Lou", "Kerberoasting");
        Tamper(practice, n => n["Student"] = "Lou M.");
        var training = new FakeDialogService();
        var resumed = NewMain(training);
        await resumed.OpenStartupFileAsync(practice);
        Assert.NotNull(training.LastLab);
        Assert.EndsWith(Loc("Lab.Altered.Resumed"), resumed.StatusMessage);
        await training.LastLab!.SaveSubmissionCommand.ExecuteAsync(null);
        var saved = _submissions.LoadFile(practice);
        Assert.Equal(SubmissionSeal.Valid, saved.SealCheck);
        Assert.Equal(SubmissionSeal.Broken, Assert.Single(saved.AlteredResumes!).Seal);
    }

    [Fact]
    public async Task ARecoveryCopyOfAnExam_EditedOutsideSmadx_IsNotOffered_NorDeleted()
    {
        var lab = _labs.BuiltInLabs().Single(l => l.Id == "05-hygiene-comptes");
        lab.Exam = true;
        var file = TempFile(LabService.FileExtension);
        _labs.SaveSubject(lab, file);
        var recovery = Path.Combine(Path.GetTempPath(), "smadx-tests", "recovery-" + Guid.NewGuid().ToString("N"));

        var first = new FakeDialogService();
        var main = NewMain(first, recovery);
        await main.OpenStartupFileAsync(file);
        first.LastLab!.StudentName = "Lou";
        Flatten(main.RootObject!).Single(o => o.Name == "Guest").AccountFlags |= ADAccountFlags.AccountDisabled;
        main.AutoSave();
        var copy = Assert.Single(Directory.GetFiles(recovery));

        // Copie de secours retouchée (ou déposée là) : elle n'est pas proposée, l'examen repart du sujet
        Tamper(copy, n => n["Student"] = "Lou M.");
        var dialogs = new FakeDialogService { ConfirmAnswer = true };
        var next = NewMain(dialogs, recovery);
        await next.OpenStartupFileAsync(file);
        Assert.Empty(dialogs.Confirmations);
        Assert.NotNull(dialogs.LastLab);
        Assert.False(Flatten(next.RootObject!).Single(o => o.Name == "Guest").AccountFlags.HasFlag(ADAccountFlags.AccountDisabled));
        Assert.Equal(Loc("Lab.Altered.RecoveryRefused"), next.StatusMessage);
        Assert.True(File.Exists(copy)); // rien n'est effacé sans que l'apprenant l'ait choisi
    }

    // ─── Identifiants des associations ───────────────────────────────────────

    private static LabQuestion Pairs(params (string Prompt, string Match)[] pairs) => new()
    {
        Id = "q1", Kind = LabQuestionKind.Matching, Points = 3, Title = Of("Associez chaque attaque à sa cause."),
        Prompts = [.. pairs.Select(p => new LabPrompt { Id = p.Prompt, Text = Of(p.Prompt), Match = p.Match })],
        Choices = [.. pairs.Select(p => p.Match).Append("zz9").Distinct().Select(c => new LabChoice { Id = c, Text = Of(c) })]
    };

    [Fact]
    public void MatchingIds_ThatFollowThePairs_AreSpotted_AndRandomOnesAreNot()
    {
        Assert.True(MatchingIds.IsGuessable(Pairs(("p1", "a"), ("p2", "b"), ("p3", "c"))));
        Assert.True(MatchingIds.IsGuessable(Pairs(("p3", "c"), ("p1", "a")))); // une paire supprimée, l'ordre de la liste ne compte pas
        Assert.True(MatchingIds.IsGuessable(Pairs(("p1", "y"), ("p2", "z"), ("p3", "c27")))); // après z, Studio numérotait c27…
        Assert.False(MatchingIds.IsGuessable(Pairs(("p1", "b"), ("p2", "a")))); // déjà renumérotées
        Assert.False(MatchingIds.IsGuessable(Pairs(("p1", "a")))); // une seule paire : rien à deviner
        Assert.False(MatchingIds.IsGuessable(Pairs(("k7m2q", "a"), ("p2", "b"))));

        var drawn = new List<string>();
        for (var i = 0; i < 50; i++)
            drawn.Add(MatchingIds.Random(drawn));
        Assert.All(drawn, id => Assert.Matches("^[a-km-np-z2-9]{5}$", id));
        Assert.Equal(drawn.Count, drawn.Distinct().Count());
        Assert.False(MatchingIds.IsGuessable(Pairs((drawn[0], drawn[1]), (drawn[2], drawn[3]))));
    }

    [Fact]
    public void Validator_WarnsAboutAMatchingQuestionThatGivesAwayItsAnswerKey()
    {
        var lab = Lab();
        lab.Questions = [Pairs(("p1", "a"), ("p2", "b"))];
        var warning = Assert.Single(LabValidator.Validate(lab, "fr-FR", Reference).Issues, i => i.Message == MatchingIds.GuessableWarning("fr-FR"));
        Assert.Equal(LabIssueLevel.Warning, warning.Level);
        Assert.Equal("q1", warning.ObjectiveId);
        Assert.Contains("p1↔a", MatchingIds.GuessableWarning("en-US"));

        lab.Questions = [Pairs(("k7m2q", "h3x9w"), ("r4tz8", "b6n2e"))];
        Assert.DoesNotContain(LabValidator.Validate(lab, "fr-FR", Reference).Issues, i => i.Message == MatchingIds.GuessableWarning("fr-FR"));

        // Hors examen, le fichier distribué contient de toute façon le corrigé : pas d'avertissement
        lab.Exam = false;
        lab.Questions = [Pairs(("p1", "a"), ("p2", "b"))];
        Assert.DoesNotContain(LabValidator.Validate(lab, "fr-FR", Reference).Issues, i => i.Message == MatchingIds.GuessableWarning("fr-FR"));
        var discovery = _labs.BuiltInLabs().Where(l => l.Id.StartsWith("decouverte-")).ToList();
        Assert.Contains(discovery, l => l.Questions.Any(MatchingIds.IsGuessable));
        Assert.All(discovery, l => Assert.DoesNotContain(LabValidator.Validate(l, "fr-FR", Reference).Issues, i => i.Message == MatchingIds.GuessableWarning("fr-FR")));
    }
}
