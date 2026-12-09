using SMADX.Models;
using SMADX.Services.Labs;
using SMARX.Labs;
using SMARX.Models;
using SMARX.Services.Labs;
using SMARX.ViewModels;

namespace SMARX.Tests;

/// <summary>
/// Les questions d'un exercice SMAR-X se vérifient un nombre limité de fois en entraînement (2 par défaut), puis les
/// réponses sont figées ; les objectifs se vérifient sans limite. Le compte part dans la copie, et le correcteur
/// signale une copie qui dépasse la limite.
/// </summary>
[Collection(InterfaceTests.Name)]
public class SmarxQuestionChecksTests
{
    private const string Fr = "fr-FR";

    public SmarxQuestionChecksTests() => SmarxText.Instance.SetLanguage(Fr);

    /// <summary>L'exercice fourni qui a des questions : q1 (1 point) et q2 (2 points), la bonne réponse est « a ».</summary>
    private static SmarxLab WithQuestions() => SmarxBuiltInLabs.All().Single(l => l.Id == "samba-carol-ecrit");

    private static SmarxLabViewModel Window(SmarxLab lab)
    {
        var work = SmarxLabGrader.Clone(lab.Start);
        return new SmarxLabViewModel(lab, () => work, () => { });
    }

    private static string Score(SmarxLabViewModel vm, double points) => $"{points:0.##} / {vm.Lab.MaxPoints} points";

    [Fact]
    public void CheckMyAnswers_WorksTwice_ThenLocksTheAnswers_WhileTheObjectivesStayCheckable()
    {
        var lab = WithQuestions();
        var vm = Window(lab);
        var atStart = SmarxLabGrader.Grade(lab, SmarxLabGrader.Clone(lab.Start), null, Fr).Objectives.Sum(o => o.EarnedPoints);
        Assert.Equal("Vérifier les objectifs", vm.CheckLabel);
        Assert.Equal("2 vérifications restantes", vm.QuestionChecksStatus);

        // « Vérifier » ne regarde que les objectifs
        vm.Questions[0].Choices[0].IsSelected = true;
        vm.CheckCommand.Execute(null);
        Assert.All(vm.Questions, q => Assert.Null(q.Passed));
        Assert.Equal(Score(vm, atStart), vm.ScoreLabel);

        vm.Questions[0].Choices[1].IsSelected = true;
        Assert.Contains("Il vous reste 2 vérifications", vm.QuestionCheckConfirmation);
        vm.CheckQuestions();
        Assert.False(vm.Questions[0].Passed);
        Assert.False(vm.AnswersLocked);
        Assert.Contains("dernière vérification", vm.QuestionCheckConfirmation);

        vm.Questions[0].Choices[0].IsSelected = true;
        vm.Questions[1].Choices[0].IsSelected = true;
        vm.CheckQuestions();
        Assert.True(vm.AnswersLocked);
        Assert.False(vm.CanRunQuestionCheck);
        Assert.All(vm.Questions, q => Assert.True(q.Passed));
        Assert.All(vm.Questions, q => Assert.True(q.IsLocked));
        Assert.Equal("Vérifications épuisées : vos réponses sont figées.", vm.QuestionChecksStatus);
        Assert.Equal(Score(vm, atStart + 3), vm.ScoreLabel);

        // Une réponse changée malgré tout ne compte pas, et il n'y a plus de vérification
        vm.Questions[0].Choices[1].IsSelected = true;
        Assert.Equal(["a"], vm.Answers["q1"].Choices);
        vm.CheckQuestions();
        Assert.Equal(2, vm.QuestionChecksUsed);

        // Les objectifs se vérifient toujours ; « Recommencer » et la langue ne rendent pas de vérification
        vm.CheckCommand.Execute(null);
        vm.RestartCommand.Execute(null);
        Assert.Equal(2, vm.QuestionChecksUsed);
        Assert.True(vm.Questions[0].Passed);
        Assert.Equal(Score(vm, 3), vm.ScoreLabel);
        try
        {
            SmarxText.Instance.SetLanguage("en-US");
            vm.Relabel();
            Assert.Equal("Check objectives", vm.CheckLabel);
            Assert.All(vm.Questions, q => Assert.True(q.IsLocked && q.Passed == true));
            Assert.Equal(["a"], vm.Answers["q1"].Choices);
        }
        finally
        {
            SmarxText.Instance.SetLanguage(Fr);
        }

        // La copie garde le compte et les réponses vérifiées
        vm.StudentName = "Lou";
        var copy = SmarxLabService.ParseSubmission(SmarxLabService.SerializeSubmission(vm.Submission()));
        Assert.Equal(2, copy.QuestionChecksUsed);
        Assert.Equal(["a"], copy.Answers["q1"].Choices);
        Assert.Equal(SubmissionSeal.Valid, copy.SealCheck);
    }

    [Fact]
    public void TheTrainerChoosesHowManyChecks_AndASubjectWithoutTheKeyLeavesTheAnswersToTheTrainer()
    {
        const string trainer = "Vos réponses seront corrigées par le formateur.";

        var none = WithQuestions();
        none.QuestionChecks = 0;
        var noCheck = Window(none);
        Assert.False(noCheck.CanCheckQuestions);
        Assert.Equal(trainer, noCheck.QuestionChecksStatus);

        // Sans limite : rien à confirmer, jamais figées
        var unlimited = WithQuestions();
        unlimited.QuestionChecks = LabQuestionChecks.Unlimited;
        var free = Window(unlimited);
        for (var i = 0; i < 3; i++)
            free.CheckQuestions();
        Assert.Equal(3, free.QuestionChecksUsed);
        Assert.Null(free.QuestionCheckConfirmation);
        Assert.False(free.AnswersLocked);
        Assert.False(free.HasQuestionChecksStatus);

        // Le sujet n'a pas le corrigé : le formateur corrige
        var subject = Window(SmarxLabService.Parse(SmarxLabService.SerializeSubject(WithQuestions())));
        Assert.False(subject.CanCheckQuestions);
        Assert.Equal(trainer, subject.QuestionChecksStatus);

        // En examen, les questions ne se vérifient jamais ; sans question, « Vérifier » garde son nom
        var exam = WithQuestions();
        exam.Exam = true;
        Assert.False(Window(exam).CanCheckQuestions);
        Assert.False(Window(exam).HasQuestionChecksStatus);
        Assert.Equal("Vérifier", Window(SmarxBuiltInLabs.LinuxTeamFolder()).CheckLabel);
    }

    [Fact]
    public void QuestionChecks_AreWrittenOnlyWhenSet_AndTheGraderSpotsMoreThanAllowed()
    {
        var lab = WithQuestions();
        Assert.DoesNotContain("QuestionChecks", SmarxLabService.Serialize(lab));
        Assert.Equal(LabQuestionChecks.Default, lab.QuestionCheckLimit);

        var path = Path.Combine(Path.GetTempPath(), $"smarx-checks-{Guid.NewGuid():N}.smarx-submission.json");
        try
        {
            void Hand(SmarxLab received, int checks) => File.WriteAllText(path, SmarxLabService.SerializeSubmission(new SmarxSubmission
            {
                Student = "Camille Martin", LabId = lab.Id, SessionId = Guid.NewGuid(), StartedOn = new DateTime(2026, 12, 9, 9, 0, 0),
                SavedAt = new DateTime(2026, 12, 9, 9, 20, 0), ElapsedMinutes = 20, QuestionChecksUsed = checks,
                Lab = received, Work = SmarxLabGrader.Clone(lab.Start)
            }));

            Hand(lab, 0);
            Assert.DoesNotContain("QuestionChecksUsed", File.ReadAllText(path));
            Assert.DoesNotContain(SmarxClassGrader.GradeAll(lab, [path], Fr).Single().Issues, i => i.Message.Contains("QCM"));

            Hand(lab, 3);
            var row = SmarxClassGrader.GradeAll(lab, [path], Fr).Single();
            Assert.Contains(row.Issues, i => i.Level == LabIssueLevel.Error && i.Message.Contains("QCM vérifié 3 fois pour 2 permises"));
            Assert.Contains("**Vérifications du QCM** : 3 / 2", SmarxClassGrader.StudentReport(lab, row, Fr));

            var received = SmarxLabService.Parse(SmarxLabService.Serialize(lab));
            received.QuestionChecks = 10;
            Hand(received, 1);
            Assert.Contains(SmarxClassGrader.GradeAll(lab, [path], Fr).Single().Issues,
                            i => i.Level == LabIssueLevel.Warning && i.Message.Contains("nombre de vérifications du QCM"));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
