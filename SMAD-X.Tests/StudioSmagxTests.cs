using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.Studio;
using SMADX.Studio.ViewModels;
using SMAGX.Forge;
using SMAGX.Labs;
using SMAGX.Machine;
using SMARX.Labs;

namespace SMADX.Tests;

/// <summary>
/// SMAD-X Studio et les scénarios SMAG-X : un examen créé à partir d'un scénario fourni est rangé par rôle, son sujet n'a
/// pas les vérifications, et la copie scellée d'un élève, ajoutée dans l'onglet Copies, est rangée puis corrigée avec
/// l'exemplaire du formateur.
/// </summary>
public class StudioSmagxTests
{
    public StudioSmagxTests() => StudioText.Instance.Culture = "fr-FR";

    private sealed class Dialogs : IStudioDialogs
    {
        public string? Folder { get; set; }
        public SmagxLab? Scenario { get; set; }
        public Task<string?> OpenFileAsync(string title, string filterName, string pattern) => Task.FromResult<string?>(null);
        public Task<IReadOnlyList<string>> OpenFilesAsync(string title, string filterName, string pattern) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<string?> PickFolderAsync(string title, string? startFolder = null) => Task.FromResult(Folder);
        public Task<string?> SaveFileAsync(string title, string suggestedName, string filterName, string pattern) => Task.FromResult<string?>(null);
        public Task<RecipeRequest?> ChooseRecipeAsync() => Task.FromResult<RecipeRequest?>(null);
        public Task<SmarxRecipeRequest?> ChooseSmarxRecipeAsync() => Task.FromResult<SmarxRecipeRequest?>(null);
        public Task<SmagxLab?> ChooseSmagxScenarioAsync() => Task.FromResult(Scenario);
        public Task<UnsavedChoice> AskUnsavedAsync() => Task.FromResult(UnsavedChoice.Cancel);
        public Task ShowFolderAsync(string folder) => Task.CompletedTask;
        public bool ConfirmAnswer { get; set; } = true;
        public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) => Task.FromResult(ConfirmAnswer);
    }

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "smadx-studio-smagx-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void ScenarioPicker_TurnsAScenarioIntoAnExam_WithItsOwnId()
    {
        var picker = new SmagxScenarioPickerViewModel();
        Assert.Equal(SmagxBuiltInLabs.Everything().Count, picker.Scenarios.Count);
        picker.Selected = picker.Scenarios.Single(s => s.Lab.Id == "publier");
        Assert.True(picker.IsPractice);

        var practice = picker.Create();
        Assert.Equal("publier", practice.Id);
        Assert.False(practice.Exam);

        picker.IsExam = true;
        var exam = picker.Create();
        Assert.Equal("publier-examen", exam.Id);
        Assert.True(exam.Exam);
        Assert.False(exam.ExamCheck);
        Assert.NotSame(picker.Selected.Lab.Objectives, exam.Objectives); // une copie, pas le scénario fourni
        Assert.False(picker.Selected.Lab.Exam);
    }

    [Fact]
    public async Task Studio_CreatesASmagxExam_AndGradesASealedCopy()
    {
        var folder = TempDir();
        try
        {
            var picker = new SmagxScenarioPickerViewModel { IsExam = true };
            picker.Selected = picker.Scenarios.Single(s => s.Lab.Id == "publier");
            var studio = new StudioViewModel(new Dialogs { Folder = folder, Scenario = picker.Create() });

            await studio.NewSmagxFromScenarioCommand.ExecuteAsync(null);

            var smagx = studio.Smagx!;
            Assert.DoesNotContain(smagx.Issues, i => i.Issue.Level == LabIssueLevel.Error);
            var project = smagx.Project!;
            Assert.Equal(folder, project.Root.TrimEnd(Path.DirectorySeparatorChar));
            Assert.Equal(project.LabPath("publier-examen"), smagx.FilePath);
            Assert.True(File.Exists(project.ReadMePath));

            // L'exemplaire garde les vérifications ; le sujet d'un examen sans « Vérifier » ne les a pas
            var trainer = SmagxLabService.Parse(File.ReadAllText(smagx.FilePath!));
            Assert.True(trainer.Exam);
            Assert.Contains("\"Check\"", File.ReadAllText(smagx.FilePath!));
            var subjectJson = File.ReadAllText(project.SubjectPath(smagx.FilePath!));
            Assert.DoesNotContain("\"Check\"", subjectJson);
            var subject = SmagxLabService.Parse(subjectJson);
            Assert.True(subject.ChecksWithheld);

            // L'élève joue le sujet dans SMAG-X et enregistre sa copie, hors du dossier de l'exercice
            var copy = Path.Combine(TempDir(), SmagxLabService.SubmissionFileName(subject.Id, "Alice Martin"));
            File.WriteAllText(copy, SmagxLabService.SerializeSubmission(Play(subject, "Alice Martin")));

            smagx.AddSubmissions([copy]);

            var row = smagx.Submissions.Single();
            Assert.StartsWith(project.SubmissionsFolder, row.Graded.Path);
            Assert.Equal(trainer.MaxPoints, row.Points);
            Assert.DoesNotContain(row.Graded.Issues, i => i.Level == LabIssueLevel.Error);

            await smagx.ExportGradesCommand.ExecuteAsync(null);
            Assert.True(File.Exists(project.GradesPath));

            // Le compte rendu de l'élève : sa note et ses objectifs, sans les remarques réservées au formateur
            var report = SmagxClassGrader.StudentReport(trainer, row.Graded, "fr-FR");
            Assert.Contains($"{trainer.MaxPoints} / {trainer.MaxPoints}, soit 20 / 20", report);
            Assert.Equal(trainer.Objectives.Count(o => !o.Guard), report.Split("| ✔ |").Length - 1);
            Directory.Delete(Path.GetDirectoryName(copy)!, recursive: true);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Une étape du parcours de certification dans Studio : ses questions s'éditent (explication et domaine compris), ses
    /// vérifications de la forge ont leurs champs, et le sujet part sans corrigé ni explication.
    /// </summary>
    [Fact]
    public async Task Studio_EditsQuestionsAndForgeChecks_AndTheSubjectHasNoExplanation()
    {
        var folder = TempDir();
        try
        {
            var picker = new SmagxScenarioPickerViewModel();
            picker.Selected = picker.Scenarios.Single(s => s.Lab.Id == "certification-projets-et-communaute");
            Assert.Equal("C5", picker.Selected.Step);
            var studio = new StudioViewModel(new Dialogs { Folder = folder, Scenario = picker.Create() });
            await studio.NewSmagxFromScenarioCommand.ExecuteAsync(null);
            var smagx = studio.Smagx!;
            Assert.Equal(6, smagx.Questions.Count);
            var before = smagx.TotalPoints;

            smagx.AddQuestionCommand.Execute(null);
            var question = smagx.SelectedQuestion!;
            Assert.Equal("q7", question.Id);
            question.Title = "Où ferme-t-on un doublon ?";
            question.Choices[0].Text = "Dans l'issue";
            question.Choices[1].Text = "Dans le terminal";
            question.Choices[0].Correct = true;
            question.Explanation = "Un doublon se ferme après un renvoi vers l'autre issue.";
            question.Topic = "Projets";
            Assert.Equal(before + 1, smagx.TotalPoints);
            smagx.QuestionChecks = 3;

            var issue = smagx.Objectives.Single(o => o.Model.Id == "bug");
            Assert.True(issue is { ShowState: true, ShowIssueFields: true, ShowProject: true, ShowHost: true, ShowText: true, ShowRepo: false, ShowApprovals: false });
            Assert.Equal(3, issue.States.Count);
            issue.StateChoice = issue.States[1];
            Assert.Equal(SmagxForgeState.Open, issue.Model.Check.State);
            smagx.AddObjectiveCommand.Execute(null);
            var protection = smagx.SelectedObjective!;
            protection.Title = "main est protégée";
            protection.TypeChoice = smagx.CheckTypes.Single(c => c.Value == SmagxCheckType.ForgeProtected);
            Assert.True(protection is { ShowApprovals: true, ShowBranch: true, ShowRole: false, ShowState: false });
            (protection.Project, protection.Host, protection.Branch, protection.Approvals) = ("classe/festival", "github.example", "main", 2);
            Assert.All(smagx.CheckTypes, c => Assert.DoesNotContain("Smagx.Check", c.ToString()));

            smagx.Save(smagx.FilePath!);
            await smagx.ExportSubjectAsync();
            var saved = SmagxLabService.Parse(File.ReadAllText(smagx.FilePath!));
            Assert.Equal(2, saved.Objectives[^1].Check.Count);
            Assert.Equal(3, saved.QuestionChecks);
            Assert.Equal("Projets", saved.Questions[^1].Topic!.Resolve("fr-FR"));
            Assert.Contains("renvoi vers l'autre issue", saved.Questions[^1].Explanation!.Resolve("fr-FR"));
            smagx.IsExam = true;
            await smagx.ExportSubjectAsync();
            var subject = SmagxLabService.Parse(File.ReadAllText(smagx.Project!.SubjectPath(smagx.FilePath!)));
            Assert.All(subject.Questions, q => Assert.True(q.Explanation is null && !q.HasAnswerKey));
            smagx.Validate();
            Assert.DoesNotContain(smagx.Issues, i => i.Issue.Level == LabIssueLevel.Error);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Studio_OpensTheSubject_ButDoesNotGradeWithIt()
    {
        var lab = SmagxBuiltInLabs.All().Single(l => l.Id == "publier");
        lab.Exam = true;
        var studio = new StudioViewModel(new Dialogs());
        studio.LoadSmagx(SmagxLabService.Parse(SmagxLabService.SerializeSubject(lab)), null);
        var copy = Path.Combine(TempDir(), "copie" + SmagxSubmission.FileExtension);
        try
        {
            File.WriteAllText(copy, SmagxLabService.SerializeSubmission(Play(studio.Smagx!.Lab, "Bob Durand")));
            studio.Smagx.AddSubmissions([copy]);
            Assert.Null(studio.Smagx.Submissions.Single().Result);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(copy)!, recursive: true);
        }
    }

    // Le scénario « publier » joué jusqu'au bout sur un poste neuf, comme dans SMAG-X, puis la copie de l'élève
    private static SmagxSubmission Play(SmagxLab subject, string student)
    {
        var forges = new List<SMAGX.Forge.Forge> { new("gitlab.example"), new("github.example", ForgeKind.GitHub) };
        var stations = subject.Roles.ToDictionary(r => r.Id, r =>
        {
            var ws = SmagxLabSetup.NewStation(r, forges, student, "eleve@lycee.example", "eleve");
            ws.Interactive = false;
            ws.Ask = (_, _) => "yes";
            ws.Random = new Random(3);
            return ws;
        });
        var start = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.FromHours(1));
        Assert.Empty(SmagxLabSetup.Apply(subject, stations, forges, start));

        var me = stations[subject.Roles[0].Id];
        var shell = new Shell(me);
        var minute = 0;
        void Run(string command)
        {
            var date = start.AddMinutes(10 + minute++);
            me.Clock = () => date;
            shell.Run(command);
        }
        Run("ssh-keygen -t ed25519 -N \"\" -f ~/.ssh/id_ed25519");
        foreach (var forge in me.Network) forge.AddKey(me.User, "", me.ReadText(me.Home + "/.ssh/id_ed25519.pub").Trim());
        Run("ssh -T git@gitlab.example");
        Run("git remote add origin git@gitlab.example:classe/portfolio.git");
        Run("git push -u origin main");

        return new SmagxSubmission
        {
            Student = student, LabId = subject.Id, SessionId = Guid.NewGuid(), StartedOn = start.DateTime,
            SavedAt = start.DateTime.AddMinutes(20), ElapsedMinutes = 20, Lab = subject, Work = SmagxWork.Capture(stations, forges)
        };
    }
}
