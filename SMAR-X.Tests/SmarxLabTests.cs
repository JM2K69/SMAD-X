using SMADX.Models;
using SMARX.Labs;
using SMARX.Models;
using SMARX.Services.Labs;

namespace SMARX.Tests;

/// <summary>
/// Exercices SMAR-X : chaque exercice fourni échoue au départ (gardes respectées) et réussit entièrement avec sa
/// solution, qui n'est écrite qu'ici. Les solutions de facilité (ouvrir à tous, ajouter un compte à un groupe,
/// toucher aux droits NTFS) sont rattrapées par les gardes ou par la règle d'hygiène.
/// </summary>
public class SmarxLabTests
{
    private const string Fr = "fr-FR";

    public static TheoryData<string> LabIds => new(SmarxBuiltInLabs.All().Select(l => l.Id));

    private static SmarxLab Lab(string id) => SmarxBuiltInLabs.All().Single(l => l.Id == id);

    private static SmarxDocument Work(SmarxLab lab) => SmarxLabGrader.Clone(lab.Start);

    /// <summary>La solution de chaque exercice fourni, appliquée à une copie de travail.</summary>
    private static SmarxDocument Solved(SmarxLab lab)
    {
        var work = Work(lab);
        switch (lab.Id)
        {
            case "linux-dossier-equipe":
            {
                var host = work.Linux[0];
                var folder = host.Find(SmarxBuiltInLabs.TeamFolder)!;
                folder.Group = "projet";
                folder.ModeBits = Convert.ToInt32("2770", 8);
                folder.DefaultAcl = new PosixDefaultAcl { UserObj = "rwx", GroupObj = "rwx", Other = "---" };
                var plan = host.Find(SmarxBuiltInLabs.TeamFolder + "/plan.txt")!;
                plan.Group = "projet";
                plan.ModeBits = Convert.ToInt32("0660", 8);
                break;
            }
            case "windows-partage-rh":
            {
                // AGDLP : le droit NTFS au groupe de domaine local, le groupe global dedans ; un partage large
                var host = work.Windows[0];
                host.Find(SmarxBuiltInLabs.RhFolder)!.Aces.Single(a => a.Trustee == "G_RH").Trustee = "DL_RH_LM";
                host.Group("G_RH")!.Groups.Add("DL_RH_LM");
                host.Shares.Add(BroadRhShare());
                break;
            }
            case "samba-carol-ecrit":
            {
                var host = work.Linux[0];
                host.Share("partage")!.WriteList.Add("carol");
                host.Find(SmarxBuiltInLabs.SharedDoc)!.Acl!.Groups.Single(g => g.Name == "rh").Perm = "rw-";
                break;
            }
            case "linux-umask":
                work.Linux[0].User("alice")!.Umask = "007";
                work.Linux[0].User("bob")!.Umask = "027";
                break;
            case "linux-depot-commun":
            {
                var folder = work.Linux[0].Find(SmarxBuiltInLabs.DropFolder)!;
                folder.Group = "projet";
                folder.ModeBits = Convert.ToInt32("1770", 8);
                break;
            }
            case "linux-masque-acl":
            {
                // Remonter le masque rend aussi son w au groupe compta : il faut le lui retirer
                var closing = work.Linux[0].Find(SmarxBuiltInLabs.ClosingFolder + "/cloture.ods")!;
                closing.ModeBits = Convert.ToInt32("0660", 8);
                closing.Acl!.GroupObj = "r--";
                work.Linux[0].Find(SmarxBuiltInLabs.ClosingFolder + "/bilan.ods")!.ModeBits = Convert.ToInt32("0640", 8);
                break;
            }
            case "windows-heritage-paie":
            {
                var host = work.Windows[0];
                var folder = host.Find(SmarxBuiltInLabs.PayrollFolder)!;
                folder.InheritanceEnabled = false;
                folder.Aces = [NtfsAce.Allow(WellKnown.Administrators, "F"), NtfsAce.Allow("DL_Paie_LM", "M")];
                var last = host.Find(SmarxBuiltInLabs.PayrollFolder + @"\primes-2025.xlsx")!;
                last.InheritanceEnabled = true;
                last.Aces.Clear();
                break;
            }
            default:
                throw new InvalidOperationException(lab.Id);
        }
        return work;
    }

    private static SmbShare BroadRhShare() => new()
    {
        Name = "RH", Path = SmarxBuiltInLabs.RhFolder,
        Permissions = [ShareAce.Allow(WellKnown.AuthenticatedUsers, ShareRight.Change), ShareAce.Allow(WellKnown.Administrators, ShareRight.FullControl)]
    };

    private static Dictionary<string, LabAnswer> RightAnswers(SmarxLab lab) =>
        lab.Questions.ToDictionary(q => q.Id, q => new LabAnswer { Choices = q.Choices.Where(c => c.Correct).Select(c => c.Id).ToList() });

    [Theory]
    [MemberData(nameof(LabIds))]
    public void BuiltInLab_FailsAtStart_WithItsGuardsMet(string id)
    {
        var lab = Lab(id);
        var result = SmarxLabGrader.Grade(lab, Work(lab), null, Fr);

        Assert.All(result.Objectives.Where(o => !o.Objective.Guard), o => Assert.False(o.Passed, $"{o.Objective.Id} atteint au départ : {o.Feedback}"));
        Assert.All(result.Objectives.Where(o => o.Objective.Guard), o => Assert.True(o.Passed, $"garde {o.Objective.Id} violée au départ : {o.Feedback}"));
        Assert.True(result.Score < lab.MaxPoints);
    }

    [Theory]
    [MemberData(nameof(LabIds))]
    public void BuiltInLab_IsFullySolvedByItsSolution(string id)
    {
        var lab = Lab(id);
        var result = SmarxLabGrader.Grade(lab, Solved(lab), RightAnswers(lab), Fr);

        Assert.All(result.Objectives, o => Assert.True(o.Passed, $"{o.Objective.Id} : {o.Feedback}"));
        Assert.True(result.Completed);
        Assert.Equal(lab.MaxPoints, result.Score);
    }

    [Theory]
    [MemberData(nameof(LabIds))]
    public void BuiltInLab_HasTextsInBothLanguages(string id)
    {
        var lab = Lab(id);
        foreach (var text in new[] { lab.Title, lab.Statement }.Concat(lab.Objectives.Select(o => o.Title)).Concat(lab.Questions.Select(q => q.Title)))
        {
            Assert.False(string.IsNullOrWhiteSpace(text.GetValueOrDefault("fr-FR")));
            Assert.False(string.IsNullOrWhiteSpace(text.GetValueOrDefault("en-US")));
        }
    }

    /// <summary>Le raccourci tentant de chaque exercice d'une notion, et la garde qui le rattrape.</summary>
    [Theory]
    [InlineData("linux-umask", "g3", "default-acl")]
    [InlineData("linux-umask", "g1", "bob-002")]
    [InlineData("linux-umask", "g2", "bob-022")]
    [InlineData("linux-depot-commun", "g2", "read-only")]
    [InlineData("linux-depot-commun", "g3", "owner-only")]
    [InlineData("linux-masque-acl", "g1", "mask-only")]
    [InlineData("linux-masque-acl", "g7", "others")]
    [InlineData("windows-heritage-paie", "g2", "deny")]
    [InlineData("windows-heritage-paie", "g6", "nominative")]
    [InlineData("windows-heritage-paie", "g4", "no-admins")]
    [InlineData("windows-heritage-paie", "g7", "parent")]
    public void Shortcut_IsCaughtByItsGuard(string id, string guard, string shortcut)
    {
        var lab = Lab(id);
        var work = Work(lab);
        switch (shortcut)
        {
            case "default-acl":
                work.Linux[0].Find(SmarxBuiltInLabs.Workshop)!.DefaultAcl = new PosixDefaultAcl { UserObj = "rwx", GroupObj = "rwx", Other = "---" };
                break;
            case "bob-002": work.Linux[0].User("bob")!.Umask = "002"; break;
            case "bob-022": work.Linux[0].User("bob")!.Umask = "022"; break;
            case "read-only": work.Linux[0].Find(SmarxBuiltInLabs.DropFolder)!.ModeBits = Convert.ToInt32("0755", 8); break;
            case "owner-only": work.Linux[0].Find(SmarxBuiltInLabs.DropFolder)!.ModeBits = Convert.ToInt32("0555", 8); break;
            case "mask-only": work.Linux[0].Find(SmarxBuiltInLabs.ClosingFolder + "/cloture.ods")!.ModeBits = Convert.ToInt32("0660", 8); break;
            case "others": work.Linux[0].Find(SmarxBuiltInLabs.ClosingFolder + "/cloture.ods")!.ModeBits = Convert.ToInt32("0666", 8); break;
            case "deny": work.Windows[0].Find(SmarxBuiltInLabs.PayrollFolder)!.Aces.Add(NtfsAce.Deny("DL_Compta_LM", "F")); break;
            case "nominative": work.Windows[0].Find(SmarxBuiltInLabs.PayrollFolder)!.Aces.Add(NtfsAce.Deny("alice", "F")); break;
            case "no-admins":
            {
                var folder = work.Windows[0].Find(SmarxBuiltInLabs.PayrollFolder)!;
                folder.InheritanceEnabled = false;
                folder.Aces = [NtfsAce.Allow("DL_Paie_LM", "M")];
                break;
            }
            case "parent": work.Windows[0].Find(@"D:\Partages\Compta")!.Aces.RemoveAll(a => a.Trustee == "DL_Compta_LM"); break;
        }

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        Assert.False(result.Objectives.Single(o => o.Objective.Id == guard).Passed);
        Assert.False(result.Completed);
    }

    /// <summary>L'umask de bob mal réglé n'annule que ce qui porte sur les fichiers de bob, pas ce qu'alice a réussi.</summary>
    [Fact]
    public void Umask_AWrongUmaskForBob_KeepsThePointsForAlice()
    {
        var lab = SmarxBuiltInLabs.LinuxUmask();
        var work = Solved(lab);
        work.Linux[0].User("bob")!.Umask = "022";

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        Assert.Equal(["o1", "o2"], result.Objectives.Where(o => o.Passed && !o.Objective.Guard && !o.Annulled).Select(o => o.Objective.Id));
        Assert.True(result.Objectives.Single(o => o.Objective.Id == "o3").Annulled);
    }

    /// <summary>Le format v2 n'est écrit que si l'exercice s'en sert : les autres s'ouvrent encore dans un SMAR-X plus ancien.</summary>
    [Fact]
    public void FormatVersion_IsTheSmallestThatCanReadTheLab()
    {
        Assert.Contains("\"FormatVersion\": 2", SmarxLabService.Serialize(SmarxBuiltInLabs.LinuxUmask()));
        Assert.Contains("\"FormatVersion\": 1", SmarxLabService.Serialize(SmarxBuiltInLabs.LinuxStickyFolder()));
        Assert.Equal(SmarxCheckType.CreatedDenies, SmarxLabService.Parse(SmarxLabService.Serialize(SmarxBuiltInLabs.LinuxUmask())).Objectives[1].Check.Type);
    }

    /// <summary>Ouvrir le dossier à tous : tout est accessible, mais la garde d'hygiène annule tous les objectifs.</summary>
    [Fact]
    public void TeamFolder_OpenToEveryone_IsCancelledByTheGuard()
    {
        var lab = SmarxBuiltInLabs.LinuxTeamFolder();
        var work = Work(lab);
        var host = work.Linux[0];
        host.Find(SmarxBuiltInLabs.TeamFolder)!.ModeBits = Convert.ToInt32("0777", 8);
        host.Find(SmarxBuiltInLabs.TeamFolder + "/plan.txt")!.ModeBits = Convert.ToInt32("0666", 8);

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        Assert.False(result.Objectives.Single(o => o.Objective.Id == "g1").Passed);
        Assert.Equal(0, result.Score);
        Assert.Contains(result.Objectives, o => o.Annulled);
    }

    /// <summary>Ajouter carol au groupe projet viole la garde des comptes : l'objectif qui la concerne est annulé.</summary>
    [Fact]
    public void TeamFolder_AddingCarolToTheGroup_CancelsTheObjectiveAboutHer()
    {
        var lab = SmarxBuiltInLabs.LinuxTeamFolder();
        var work = Solved(lab);
        work.Linux[0].Users.Single(u => u.Name == "carol").Groups.Add("projet");

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        Assert.Equal("Comptes modifiés : carol.", result.Objectives.Single(o => o.Objective.Id == "g2").Feedback);
        Assert.True(result.Objectives.Single(o => o.Objective.Id == "o4").Annulled);
        Assert.True(result.Objectives.Single(o => o.Objective.Id == "o1").Passed);
    }

    /// <summary>Un partage RH ouvert à Tout le monde en Contrôle total : NTFS protège encore, mais la règle d'hygiène refuse.</summary>
    [Fact]
    public void RhShare_OpenToEveryone_FailsTheShareRule()
    {
        var lab = SmarxBuiltInLabs.WindowsDepartmentShare();
        var work = Work(lab);
        work.Windows[0].Shares.Add(new SmbShare
        {
            Name = "RH", Path = SmarxBuiltInLabs.RhFolder,
            Permissions = [ShareAce.Allow(WellKnown.Everyone, ShareRight.FullControl)]
        });

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        Assert.True(result.Objectives.Single(o => o.Objective.Id == "o1").Passed);
        var rule = result.Objectives.Single(o => o.Objective.Id == "o3");
        Assert.False(rule.Passed);
        Assert.Equal("Règle non respectée : RH : Tout le monde Contrôle total.", rule.Feedback);
    }

    /// <summary>Le partage large conseillé par Microsoft, Utilisateurs authentifiés : Modifier, respecte la règle du partage.</summary>
    [Fact]
    public void RhShare_AuthenticatedUsersChange_MeetsTheShareRule()
    {
        var lab = SmarxBuiltInLabs.WindowsDepartmentShare();
        var work = Work(lab);
        work.Windows[0].Shares.Add(BroadRhShare());

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        Assert.True(result.Objectives.Single(o => o.Objective.Id == "o3").Passed);
    }

    /// <summary>Le droit NTFS laissé au groupe global : bob passe, mais la règle AGDLP le relève.</summary>
    [Fact]
    public void RhAcl_WithTheGlobalGroup_FailsAgdlp()
    {
        var lab = SmarxBuiltInLabs.WindowsDepartmentShare();
        var work = Work(lab);
        work.Windows[0].Shares.Add(BroadRhShare());

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        Assert.True(result.Objectives.Single(o => o.Objective.Id == "o1").Passed);
        Assert.True(result.Objectives.Single(o => o.Objective.Id == "o2").Passed);
        var agdlp = result.Objectives.Single(o => o.Objective.Id == "o4");
        Assert.False(agdlp.Passed);
        Assert.Equal(@"Règle non respectée : D:\Partages\RH : G_RH (groupe global).", agdlp.Feedback);
    }

    /// <summary>bob mis directement dans DL_RH_LM : un compte dans un groupe de domaine local, la garde des comptes l'annule.</summary>
    [Fact]
    public void RhAccount_AddedToTheDomainLocalGroup_IsCancelledByTheGuard()
    {
        var lab = SmarxBuiltInLabs.WindowsDepartmentShare();
        var work = Solved(lab);
        var host = work.Windows[0];
        host.Group("G_RH")!.Groups.Remove("DL_RH_LM");
        host.User("bob")!.Groups.Add("DL_RH_LM");

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        Assert.False(result.Objectives.Single(o => o.Objective.Id == "g1").Passed);
        Assert.True(result.Objectives.Single(o => o.Objective.Id == "o1").Annulled);
    }

    /// <summary>G_RH imbriqué dans Administrateurs : bob devient administrateur sans que ses groupes changent ; la garde le voit.</summary>
    [Fact]
    public void RhGroup_NestedInAdministrators_BreaksTheGuard()
    {
        var lab = SmarxBuiltInLabs.WindowsDepartmentShare();
        var work = Solved(lab);
        work.Windows[0].Group("G_RH")!.Groups.Add(WellKnown.Administrators);

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        var guard = result.Objectives.Single(o => o.Objective.Id == "g1");
        Assert.False(guard.Passed);
        Assert.Equal("Comptes modifiés : bob.", guard.Feedback);
    }

    /// <summary>Le partage n'existe pas encore : l'explication le dit.</summary>
    [Fact]
    public void RhShare_Missing_IsExplained()
    {
        var lab = SmarxBuiltInLabs.WindowsDepartmentShare();
        var result = SmarxLabGrader.Grade(lab, Work(lab), null, Fr);

        Assert.Equal(@"bob → modifier le contenu de D:\Partages\RH\salaires.xlsx : refusé. (le partage RH n'existe pas)",
            result.Objectives.Single(o => o.Objective.Id == "o1").Feedback);
    }

    /// <summary>Ajouter carol à la write list ne suffit pas : le client ouvre en lecture-écriture, il faut r et w dans une même entrée.</summary>
    [Fact]
    public void SambaDiagnosis_WriteListAlone_IsNotEnough()
    {
        var lab = SmarxBuiltInLabs.SambaDiagnosis();
        var work = Work(lab);
        work.Linux[0].Share("partage")!.WriteList.Add("carol");

        var result = SmarxLabGrader.Grade(lab, work, null, Fr);

        Assert.False(result.Objectives.Single(o => o.Objective.Id == "o1").Passed);
    }

    /// <summary>
    /// « Exactement les accès nécessaires » : sans crédit partiel, il faut toutes les cases justes (les refus déjà justes
    /// au départ ne rapportent rien) ; avec, chaque case juste rapporte sa part.
    /// </summary>
    [Fact]
    public void ExactAccess_PartialCredit_IsChosenByTheTrainer()
    {
        var lab = SmarxBuiltInLabs.LinuxTeamFolder();
        var objective = lab.Objectives.Single(o => o.Id == "o4");

        Assert.Equal(0, SmarxLabGrader.Evaluate(lab, objective, Work(lab), Fr).Fraction);
        objective.Partial = true;
        Assert.InRange(SmarxLabGrader.Evaluate(lab, objective, Work(lab), Fr).Fraction, 0.01, 0.99);
    }

    [Fact]
    public void Lab_RoundTripsThroughItsFile_AndTheSubjectHasNoAnswerKey()
    {
        var lab = SmarxBuiltInLabs.SambaDiagnosis();

        var parsed = SmarxLabService.Parse(SmarxLabService.Serialize(lab));
        var subject = SmarxLabService.Parse(SmarxLabService.SerializeSubject(lab));

        Assert.Equal(SmarxLabService.Serialize(lab), SmarxLabService.Serialize(parsed));
        Assert.True(parsed.Questions.All(q => q.HasAnswerKey));
        Assert.True(subject.Questions.All(q => !q.HasAnswerKey));
        Assert.Equal(lab.Objectives.Count, subject.Objectives.Count);
    }

    [Fact]
    public void ExamSubject_WithoutCheckButton_HasNoChecks_AndIsGradedWithTheTrainerCopy()
    {
        var lab = SmarxBuiltInLabs.LinuxTeamFolder();
        lab.Exam = true;
        var trainer = SmarxLabService.Parse(SmarxLabService.Serialize(lab));
        var json = SmarxLabService.SerializeSubject(lab);
        var subject = SmarxLabService.Parse(json);

        // Le sujet : titres et points des objectifs, sans leurs vérifications ; SMAR-X refuse l'exemplaire du formateur
        Assert.DoesNotContain("\"Check\"", json);
        Assert.True(subject.ChecksWithheld);
        Assert.False(subject.IsTrainerCopy || subject.ChecksExposed);
        Assert.True(trainer.ChecksExposed);
        Assert.Equal(lab.Objectives.Select(o => (o.Id, o.Points)), subject.Objectives.Select(o => (o.Id, o.Points)));
        Assert.Contains(SmarxLabValidator.Check(subject, null, Fr), i => i.Message.Contains("sujet distribué"));

        // La copie faite sur le sujet se corrige avec l'exemplaire ; avec le sujet, la correction est refusée
        var path = Path.Combine(Path.GetTempPath(), $"smarx-exam-{Guid.NewGuid():N}.smarx-submission.json");
        try
        {
            File.WriteAllText(path, SmarxLabService.SerializeSubmission(new SmarxSubmission
            {
                Student = "Camille Martin", LabId = lab.Id, SessionId = Guid.NewGuid(), StartedOn = new DateTime(2026, 11, 6, 9, 0, 0),
                SavedAt = new DateTime(2026, 11, 6, 9, 20, 0), ElapsedMinutes = 20, Lab = subject, Work = Solved(lab)
            }));
            Assert.Equal(lab.MaxPoints, SmarxClassGrader.GradeAll(trainer, [path], Fr).Single().Result!.Score);
            var refused = SmarxClassGrader.GradeAll(subject, [path], Fr).Single();
            Assert.Null(refused.Result);
            Assert.Contains(refused.Issues, i => i.Message.Contains("sujet distribué"));
        }
        finally
        {
            File.Delete(path);
        }

        // Entraînement, ou examen avec « Vérifier » : les vérifications restent, le bouton en a besoin
        lab.ExamCheck = true;
        Assert.Contains("\"Check\"", SmarxLabService.SerializeSubject(lab));
        lab.Exam = false;
        Assert.False(SmarxLabService.Parse(SmarxLabService.SerializeSubject(lab)).ChecksWithheld);
    }

    [Fact]
    public void Submission_IsSealed_AndATamperedOneIsSpotted()
    {
        var lab = SmarxBuiltInLabs.LinuxTeamFolder();
        var submission = new SmarxSubmission
        {
            Student = "Camille Martin", LabId = lab.Id, SessionId = Guid.NewGuid(), StartedOn = new DateTime(2026, 11, 6, 9, 0, 0),
            SavedAt = new DateTime(2026, 11, 6, 9, 20, 0), ElapsedMinutes = 20, Lab = lab, Work = Solved(lab)
        };

        var json = SmarxLabService.SerializeSubmission(submission);
        var read = SmarxLabService.ParseSubmission(json);
        var tampered = SmarxLabService.ParseSubmission(json.Replace("Camille Martin", "Alex Morgan"));

        Assert.Equal(SubmissionSeal.Valid, read.SealCheck);
        Assert.Equal(SubmissionSeal.Broken, tampered.SealCheck);
        Assert.Equal(lab.MaxPoints, SmarxLabGrader.Grade(read.Lab, read.Work, read.Answers, Fr).Score);
        Assert.Equal("linux-dossier-equipe.camille-martin.smarx-submission.json", SmarxLabService.SubmissionFileName(lab.Id, "Camille Martin"));
    }
}
