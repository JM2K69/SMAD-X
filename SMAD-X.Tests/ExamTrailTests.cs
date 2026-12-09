using System.Text.Json.Nodes;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Trace d'examen d'une copie (commune aux trois outils) : code de remise, registre des ouvertures sur le poste, horloge
/// monotone, autres fenêtres ouvertes, noms successifs et reprise d'une copie de secours, et les remarques de Studio.
/// </summary>
public class ExamTrailTests
{
    private static readonly DateTime Reference = new(2026, 12, 9, 9, 0, 0);
    private readonly LabService _labs = new();
    private readonly LabSubmissionService _submissions = new();

    public ExamTrailTests()
    {
        TierConfigurationService.Instance.ResetToDefaults();
        LocalizationService.Instance.SetLanguage("fr-FR");
    }

    private static string TempDir() => Directory.CreateTempSubdirectory("smadx-trail-").FullName;

    /// <summary>L'exemplaire du formateur d'un examen.</summary>
    private LabDefinition Trainer()
    {
        var lab = _labs.BuiltInLabs().Single(l => l.Id == "05-hygiene-comptes");
        lab.Exam = true;
        return lab;
    }

    /// <summary>Le sujet d'examen distribué.</summary>
    private LabDefinition Exam() => _labs.Parse(_labs.SerializeSubject(Trainer()));

    [Fact]
    public void HandInCode_HasEightUnambiguousCharacters_DrawnFromTheSeal()
    {
        var seal = new string('0', 64);
        Assert.Equal("AAAA-AAAA", HandInCode.From(seal));
        var code = HandInCode.From("9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08")!;
        Assert.Matches("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$", code);
        Assert.Equal(code, HandInCode.From("9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08"));
        Assert.NotEqual(code, HandInCode.From("9F86D081894C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08"));
        Assert.Null(HandInCode.From(null));
        Assert.Null(HandInCode.From("zz"));
        Assert.Null(HandInCode.From("not-hex-at-all"));
    }

    [Fact]
    public void Registry_KeepsEveryOpening_EvenAbandoned_AndSurvivesADamagedFile()
    {
        var folder = TempDir();
        var registry = new OpeningsRegistry(folder);
        var first = Guid.NewGuid();
        registry.Record("SMAD-X|tp|abc", first, Reference);
        registry.Record("SMAD-X|autre|abc", Guid.NewGuid(), Reference.AddMinutes(1));
        var all = registry.Record("SMAD-X|tp|abc", Guid.NewGuid(), Reference.AddHours(1));
        Assert.Equal(2, all.Count);
        Assert.Equal(first, all[0].SessionId);
        Assert.Equal(2, registry.Read("SMAD-X|tp|abc").Count);

        // Les ouvertures trop anciennes tombent ; un registre abîmé repart de zéro sans bloquer
        Assert.Single(registry.Record("SMAD-X|tp|abc", Guid.NewGuid(), Reference.AddDays(90)));
        foreach (var file in Directory.GetFiles(folder)) File.WriteAllText(file, "{ pas du JSON");
        Assert.Single(registry.Record("SMAD-X|tp|abc", Guid.NewGuid(), Reference));
        // Aucun nom tiré de l'exercice dans le chemin
        Assert.All(Directory.GetFiles(folder), f => Assert.Matches("^[0-9a-f]{24}\\.json$", Path.GetFileName(f)));
    }

    [Fact]
    public void InstanceWatch_SeesTheOtherTools_NotItself()
    {
        var prefix = "SMA-X.test." + Guid.NewGuid().ToString("N");
        var hour = TimeSpan.FromHours(1);
        using var smadx = new InstanceWatch("SMAD-X", hour, prefix);
        Assert.Equal(0, smadx.OwnSlot);
        smadx.ProbeNow();
        Assert.Empty(smadx.SeenSince(DateTime.MinValue));

        var since = DateTime.Now.AddSeconds(-1);
        using (var second = new InstanceWatch("SMAD-X", hour, prefix))
        using (var smagx = new InstanceWatch("SMAG-X", hour, prefix))
        {
            Assert.Equal(1, second.OwnSlot);
            smadx.ProbeNow();
            Assert.Equal(["SMAD-X", "SMAG-X"], smadx.SeenSince(since).Select(s => s.Tool).Order());
            Assert.Contains(smagx.SeenSince(since), s => s.Tool == "SMAD-X");
        }
        // Fermées, elles ne sont plus vues ; ce qui a été vu reste dans la trace
        var later = DateTime.Now.AddMilliseconds(1);
        Thread.Sleep(5);
        smadx.ProbeNow();
        Assert.Empty(smadx.SeenSince(later));
        Assert.Equal(2, smadx.SeenSince(since).Count);
    }

    [Fact]
    public void AnExamCopy_CarriesItsTrail_UnderTheSeal()
    {
        var registry = new OpeningsRegistry(TempDir());
        var lab = Exam();
        var key = LabSession.ExamKey(lab);
        var abandoned = Guid.NewGuid();
        registry.Record(key, abandoned, Reference.AddMinutes(-60)); // sujet lu une heure avant, puis fermé

        var session = LabSession.Begin(lab, Reference);
        Assert.NotNull(session.Trail);
        var trail = new ExamTrailRecorder(key, session.SessionId, Reference, registry: registry).Snapshot("Lou Martin", Reference.AddMinutes(20));
        Assert.Equal(["Lou Martin"], trail.Names);
        Assert.Equal(2, trail.Openings.Count);
        var sitting = Assert.Single(trail.Sittings);
        Assert.Equal(Reference, sitting.OpenedAt);
        Assert.Equal(Reference.AddMinutes(20), sitting.SavedAt);

        // La copie enregistrée garde la trace sous le sceau : la retirer rompt le sceau
        var path = TempFile(LabSubmissionService.FileExtension);
        _submissions.SaveFile(session.ToSubmission("Lou Martin", session.NewWorkingCopy(), [], Reference.AddMinutes(20)), path);
        var saved = _submissions.LoadFile(path);
        Assert.Equal(SubmissionSeal.Valid, saved.SealCheck);
        Assert.Equal(["Lou Martin"], saved.Trail!.Names);
        var node = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        node.Remove("Trail");
        File.WriteAllText(path, node.ToJsonString());
        Assert.Equal(SubmissionSeal.Broken, _submissions.LoadFile(path).SealCheck);

        // Hors examen, pas de trace
        var practice = _labs.BuiltInLabs().Single(l => l.Id == "05-hygiene-comptes");
        var training = LabSession.Begin(practice, Reference);
        Assert.Null(training.Trail);
        Assert.Null(training.ToSubmission("Lou", training.NewWorkingCopy(), [], Reference).Trail);
    }

    [Fact]
    public void SettingTheClockBack_DoesNotShortenTheTime()
    {
        var session = LabSession.Begin(Exam(), Reference);
        // L'horloge du poste reculée d'une heure : la séance compte au moins le temps mesuré (ici, à peine entamé)
        Assert.InRange(session.ElapsedMinutes(Reference.AddHours(-1)), 0, 1);
        Assert.Equal(30, session.ElapsedMinutes(Reference.AddMinutes(30)));
    }

    [Fact]
    public void Resuming_KeepsTheSittings_TheNames_AndTheRecovery()
    {
        var lab = Exam();
        var first = LabSession.Begin(lab, Reference);
        var copy = Roundtrip(first.ToSubmission("Lou Martin", first.NewWorkingCopy(), [], Reference.AddMinutes(10)));

        // Le poste s'arrête ; un autre apprenant reprend la copie de secours de Lou et la rend à son nom
        var second = LabSession.Resume(copy, Reference.AddMinutes(30), recoveredFrom: "Lou Martin");
        var handedIn = Roundtrip(second.ToSubmission("Sam Petit", second.NewWorkingCopy(), [], Reference.AddMinutes(50)));
        Assert.Equal(2, handedIn.Trail!.Sittings.Count);
        Assert.Equal("Lou Martin", handedIn.Trail.Sittings[1].RecoveredFrom);
        Assert.Equal(["Lou Martin", "Sam Petit"], handedIn.Trail.Names);

        var issues = ExamIntegrity.CheckTrail(true, handedIn.Trail, handedIn.SessionId, handedIn.StartedOn, handedIn.SavedAt, "fr-FR");
        Assert.Contains(issues, i => i.Level == LabIssueLevel.Error && i.Message == "Nom changé dans la même session : Lou Martin, puis Sam Petit. La copie est peut-être passée d'un apprenant à l'autre.");
        Assert.Contains(issues, i => i.Message.StartsWith("Copie reprise d'une copie de secours au nom de Lou Martin"));
    }

    [Fact]
    public void SavingUnderTwoNames_InOneSitting_IsKept()
    {
        var session = LabSession.Begin(Exam(), Reference);
        var asLou = session.ToSubmission("Lou Martin", session.NewWorkingCopy(), [], Reference.AddMinutes(10));
        session.Trail!.RecordSaved(asLou.Trail);
        // Une copie de secours, au nom en cours de saisie, ne compte pas
        session.ToSubmission("Sa", session.NewWorkingCopy(), [], Reference.AddMinutes(12));
        var asSam = Roundtrip(session.ToSubmission("Sam Petit", session.NewWorkingCopy(), [], Reference.AddMinutes(15)));
        Assert.Equal(["Lou Martin", "Sam Petit"], asSam.Trail!.Names);
        Assert.Contains(ExamIntegrity.CheckTrail(true, asSam.Trail, asSam.SessionId, asSam.StartedOn, asSam.SavedAt, "fr-FR"),
                        i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Nom changé dans la même session : Lou Martin, puis Sam Petit."));
    }

    private LabSubmission Roundtrip(LabSubmission submission)
    {
        var path = TempFile(LabSubmissionService.FileExtension);
        _submissions.SaveFile(submission, path);
        return _submissions.LoadFile(path);
    }

    [Fact]
    public void Studio_ReadsTheTrail_IntoRemarks()
    {
        var session = Guid.NewGuid();
        var trail = new ExamTrail
        {
            Sittings = [new TrailSitting { OpenedAt = Reference, SavedAt = Reference.AddMinutes(50), MonotonicMinutes = 10 }],
            Openings = [new TrailOpening { SessionId = Guid.NewGuid(), OpenedAt = Reference.AddMinutes(-58) }, new TrailOpening { SessionId = session, OpenedAt = Reference }],
            Names = ["Lou Martin"],
            OtherInstances = [new TrailSighting { Tool = "SMAD-X", At = Reference.AddMinutes(12) }],
        };
        var messages = ExamIntegrity.CheckTrail(true, trail, session, Reference.Date, Reference.AddMinutes(50), "fr-FR").Select(i => i.Message).ToList();
        Assert.Contains("Une autre fenêtre SMAD-X était ouverte pendant l'examen (vue à 9 h 12) : l'apprenant pouvait s'en servir pour s'aider.", messages);
        Assert.Contains("Examen ouvert 2 fois sur ce poste, la première à 8 h 02 le 09/12, dont 1 autre(s) session(s) : sujet lu puis recommencé, ou poste partagé.", messages);
        Assert.Contains("L'heure du poste a changé pendant la séance de 9 h 00 : 50 min à l'heure du poste, 10 min mesurées.", messages);
        Assert.Equal(3, messages.Count);

        var english = ExamIntegrity.CheckTrail(true, trail, session, Reference.Date, Reference.AddMinutes(50), "en-US").Select(i => i.Message).ToList();
        Assert.Contains("Another SMAD-X window was open during the exam (seen at 09:12): the learner could use it for help.", english);

        // Copie enregistrée « avant » le début de sa session ; rien hors examen
        Assert.Single(ExamIntegrity.CheckTrail(true, null, session, Reference.Date, Reference.AddDays(-1), "fr-FR"));
        Assert.Empty(ExamIntegrity.CheckTrail(false, trail, session, Reference.Date, Reference.AddDays(-1), "fr-FR"));
    }

    [Fact]
    public void TheGrader_ReportsTheTrail()
    {
        var session = LabSession.Begin(Exam(), Reference);
        var submission = session.ToSubmission("Lou Martin", session.NewWorkingCopy(), [], Reference.AddMinutes(20));
        submission.Trail!.OtherInstances.Add(new TrailSighting { Tool = "SMAG-X", At = Reference.AddMinutes(5) });
        var path = TempFile(LabSubmissionService.FileExtension);
        _submissions.SaveFile(submission, path);
        var row = SubmissionGrader.Grade(Trainer(), path, "fr-FR");
        Assert.Contains(row.Issues, i => i.Message.StartsWith("Une autre fenêtre SMAG-X était ouverte"));
    }

    [Fact]
    public async Task AnExamWithClosedTools_CannotSaveTheDomain_OnlyTheCopy()
    {
        var lab = _labs.BuiltInLabs().Single(l => l.Id == "05-hygiene-comptes");
        lab.Exam = true;
        lab.ExamClosedTools = LabTools.Audit | LabTools.AttackPaths;
        var file = TempFile(LabService.FileExtension);
        _labs.SaveSubject(lab, file);
        var dialogs = new FakeDialogService();
        var main = new MainWindowViewModel(dialogs) { RecoveryFolder = TempDir() };
        Assert.True(main.SaveToFileCommand.CanExecute(null) || main.RootObject == null);
        await main.OpenStartupFileAsync(file);
        Assert.True(main.IsLabMode);
        Assert.False(main.CanSaveDomain);
        Assert.False(main.SaveToFileCommand.CanExecute(null));
        Assert.False(main.ExportToJsonCommand.CanExecute(null));

        // Un examen aux outils ouverts garde « Enregistrer »
        lab.ExamClosedTools = LabTools.None;
        _labs.SaveSubject(lab, file);
        var open = new MainWindowViewModel(new FakeDialogService()) { RecoveryFolder = TempDir() };
        await open.OpenStartupFileAsync(file);
        Assert.True(open.CanSaveDomain);
    }

    [Fact]
    public async Task TheExamWindow_ShowsTheHandInCode_OfTheLastSave()
    {
        var file = TempFile(LabService.FileExtension);
        var lab = _labs.BuiltInLabs().Single(l => l.Id == "05-hygiene-comptes");
        lab.Exam = true;
        _labs.SaveSubject(lab, file);
        var copy = TempFile(LabSubmissionService.FileExtension);
        var dialogs = new FakeDialogService { SavePath = copy };
        var main = new MainWindowViewModel(dialogs) { RecoveryFolder = TempDir() };
        await main.OpenStartupFileAsync(file);
        var window = dialogs.LastLab!;
        window.StudentName = "Lou Martin";
        Assert.False(window.HasHandInCode);
        await window.SaveSubmissionCommand.ExecuteAsync(null);
        Assert.True(window.HasHandInCode);
        Assert.Equal(HandInCode.From(_submissions.LoadFile(copy).Seal), window.HandInCode);
    }
}
