using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Traces du travail lui-même, regardées par Studio sans rien bloquer : en examen, des modifications datées hors des
/// séances de la copie ; entre deux copies, des objets modifiés au même instant ou créés avec le même identifiant, qui
/// trahissent une copie même quand les identifiants de session ont été recalculés.
/// </summary>
public class ForensicTests
{
    private static readonly DateTime Reference = new(2026, 12, 9, 9, 0, 0);
    private readonly LabService _labs = new();
    private readonly LabSubmissionService _submissions = new();

    public ForensicTests()
    {
        TierConfigurationService.Instance.ResetToDefaults();
        LocalizationService.Instance.SetLanguage("fr-FR");
    }

    private LabDefinition Trainer(bool exam = true)
    {
        var lab = _labs.BuiltInLabs().Single(l => l.Id == "05-hygiene-comptes");
        lab.Exam = exam;
        return lab;
    }

    private LabDefinition Subject(LabDefinition lab) => _labs.Parse(_labs.SerializeSubject(lab));

    private static IEnumerable<ADObject> Flatten(ADObject root) => new[] { root }.Concat(root.Children.SelectMany(Flatten));

    private string Submit(LabDefinition received, string student, Action<ADObject> work, int minutes = 30)
    {
        var session = LabSession.Begin(received, Reference);
        var domain = session.NewWorkingCopy();
        work(domain.Domain);
        var path = TempFile(LabSubmissionService.FileExtension);
        _submissions.SaveFile(session.ToSubmission(student, domain, [], Reference.AddMinutes(minutes)), path);
        return path;
    }

    [Fact]
    public void AnExamCopy_ModifiedOutsideItsSittings_IsReported()
    {
        var trainer = Trainer();
        var guest = (ADObject d) => Flatten(d).Single(o => o.Name == "Guest");
        var inside = Submit(Subject(trainer), "Lou", d => guest(d).ModifiedDate = Reference.AddMinutes(12));
        Assert.DoesNotContain(SubmissionGrader.Grade(trainer, inside, "fr-FR").Issues, i => i.Message.Contains("hors des séances"));

        // Travail fait la veille, puis recopié dans la copie de l'examen
        var outside = Submit(Subject(trainer), "Lou", d => guest(d).ModifiedDate = Reference.AddDays(-1).AddHours(8));
        var issue = Assert.Single(SubmissionGrader.Grade(trainer, outside, "fr-FR").Issues, i => i.Message.Contains("hors des séances"));
        Assert.Equal(LabIssueLevel.Warning, issue.Level);
        Assert.Equal("1 objet(s) modifié(s) à une heure hors des séances de travail de la copie (le premier : Guest, le 08/12 17:00) : travail fait ailleurs puis recopié, ou heure du poste changée.", issue.Message);

        // Hors examen, pas de séances : rien n'est dit
        var practice = Trainer(exam: false);
        var training = Submit(practice, "Lou", d => guest(d).ModifiedDate = Reference.AddDays(-1));
        Assert.DoesNotContain(SubmissionGrader.Grade(practice, training, "fr-FR").Issues, i => i.Message.Contains("hors des séances"));
    }

    [Fact]
    public void TwoCopies_SharingAnInstantOrACreatedObject_AreSharedWork()
    {
        var lab = Trainer(exam: false);
        var instant = Reference.AddMinutes(7).AddTicks(1234567);
        var created = Guid.NewGuid();

        var lou = Submit(lab, "Lou", d => Flatten(d).Single(o => o.Name == "Guest").ModifiedDate = instant);
        var sam = Submit(lab, "Sam", d => Flatten(d).Single(o => o.Name == "Guest").ModifiedDate = instant);
        var kim = Submit(lab, "Kim", d => Flatten(d).Single(o => o.Name == "Guest").ModifiedDate = instant.AddTicks(1));
        var rows = SubmissionGrader.GradeAll(lab, [lou, sam, kim], "fr-FR");
        Assert.Contains(rows.Single(r => r.Student == "Lou").Issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Travail commun avec la copie de Sam"));
        Assert.Contains(rows.Single(r => r.Student == "Sam").Issues, i => i.Message.StartsWith("Travail commun avec la copie de Lou"));
        Assert.DoesNotContain(rows.Single(r => r.Student == "Kim").Issues, i => i.Message.StartsWith("Travail commun"));

        // Un objet créé garde l'identifiant tiré à sa création
        ADObject NewUser(ADObject domain)
        {
            var user = new ADObject("stagiaire", ADObjectType.User) { Id = created, ModifiedDate = DateTime.Now, CreatedDate = DateTime.Now };
            domain.Children.Add(user);
            return user;
        }
        var a = Submit(lab, "Alex", d => NewUser(d));
        var b = Submit(lab, "Bea", d => NewUser(d).ModifiedDate = DateTime.Now.AddSeconds(5));
        var pair = SubmissionGrader.GradeAll(lab, [a, b], "fr-FR");
        Assert.All(pair, r => Assert.Contains(r.Issues, i => i.Message.StartsWith("Travail commun")));

        // Deux copies non modifiées, ou faites chacune de leur côté : rien
        var clean = SubmissionGrader.GradeAll(lab, [Submit(lab, "Ana", _ => { }), Submit(lab, "Max", _ => { })], "fr-FR");
        Assert.All(clean, r => Assert.DoesNotContain(r.Issues, i => i.Message.StartsWith("Travail commun")));
    }
}
