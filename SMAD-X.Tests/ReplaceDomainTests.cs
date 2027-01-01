using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>Un travail non enregistré ne disparaît pas sans prévenir : SMAD-X demande avant de remplacer le domaine.</summary>
public class ReplaceDomainTests
{
    private readonly FakeDialogService _dialogs = new();
    private readonly MainWindowViewModel _vm;

    public ReplaceDomainTests()
    {
        LocalizationService.Instance.SetLanguage("fr-FR");
        TierConfigurationService.Instance.ResetToDefaults();
        _vm = new MainWindowViewModel(_dialogs);
    }

    private static string DomainFile()
    {
        var path = TempFile(".smad-x.json");
        new ADDataService().SaveDocumentAsync(new ADRootDocument { Domain = new ADDataService().CreateFreshDomainStructure("fichier.local") }, path).GetAwaiter().GetResult();
        return path;
    }

    private static string SubjectFile()
    {
        var path = TempFile(LabService.FileExtension);
        new LabService().SaveSubject(new LabService().BuiltInLabs().Single(l => l.Id == "05-hygiene-comptes"), path);
        return path;
    }

    private static async Task<string> SubmissionFile()
    {
        var dialogs = new FakeDialogService { SavePath = TempFile(LabSubmissionService.FileExtension) };
        await new MainWindowViewModel(dialogs).OpenStartupFileAsync(SubjectFile());
        dialogs.LastLab!.StudentName = "Lou";
        await dialogs.LastLab.SaveSubmissionCommand.ExecuteAsync(null);
        return dialogs.SavePath!;
    }

    /// <summary>Lance la commande, le fichier ou les options déjà choisis.</summary>
    private async Task Replace(string command)
    {
        switch (command)
        {
            case "exemple":
                await _vm.InitializeSampleDataCommand.ExecuteAsync(null);
                break;
            case "nouveau":
                _dialogs.NewDomain = new NewDomainRequest("neuf.local", false);
                await _vm.CreateNewDomainCommand.ExecuteAsync(null);
                break;
            case "ouvrir":
                _dialogs.OpenPath = DomainFile();
                await _vm.LoadFromFileCommand.ExecuteAsync(null);
                break;
            case "exercice fourni":
                await _vm.OpenBuiltInLabCommand.ExecuteAsync(_vm.BuiltInLabs[0]);
                break;
            case "exercice":
                _dialogs.OpenPath = SubjectFile();
                await _vm.OpenLabFileCommand.ExecuteAsync(null);
                break;
            case "copie":
                _dialogs.OpenPath = await SubmissionFile();
                await _vm.OpenLabFileCommand.ExecuteAsync(null);
                break;
        }
    }

    private void Work() => _vm.RootObject!.Description = "Mon travail";

    public static TheoryData<string> Commands => ["exemple", "nouveau", "ouvrir", "exercice fourni", "exercice", "copie"];

    [Theory]
    [MemberData(nameof(Commands))]
    public async Task UnsavedWork_IsAskedAbout_BeforeBeingReplaced(string command)
    {
        // Rien de changé : rien n'est demandé
        await Replace(command);
        Assert.Equal(0, _dialogs.UnsavedAsked);

        // Annuler : tout reste, l'historique aussi
        Work();
        _vm.RecordHistory();
        var mine = _vm.RootObject;
        var lab = _vm.CurrentLab;
        var status = _vm.StatusMessage;
        _dialogs.UnsavedAnswer = UnsavedChoice.Cancel;
        await Replace(command);
        Assert.Equal(1, _dialogs.UnsavedAsked);
        Assert.Same(mine, _vm.RootObject);
        Assert.Same(lab, _vm.CurrentLab);
        Assert.Equal(status, _vm.StatusMessage);
        Assert.True(_vm.HasUnsavedChanges);
        Assert.True(_vm.UndoCommand.CanExecute(null));

        // Enregistrer, puis fermer le choix du fichier : tout reste
        _dialogs.UnsavedAnswer = UnsavedChoice.Save;
        _dialogs.SavePath = null;
        await Replace(command);
        Assert.Same(mine, _vm.RootObject);

        // Enregistrer : le fichier a le travail, puis le domaine est remplacé
        _dialogs.SavePath = TempFile(".smad-x.json");
        await Replace(command);
        Assert.NotSame(mine, _vm.RootObject);
        Assert.Equal("Mon travail", (await new ADDataService().LoadDocumentAsync(_dialogs.SavePath)).Document!.Domain.Description);
        Assert.False(_vm.HasUnsavedChanges);

        // Ne pas enregistrer
        Work();
        mine = _vm.RootObject;
        _dialogs.UnsavedAnswer = UnsavedChoice.Discard;
        await Replace(command);
        Assert.NotSame(mine, _vm.RootObject);
        Assert.Equal(4, _dialogs.UnsavedAsked);
    }

    /// <summary>La question vient au dernier moment : qui annule le choix du fichier, ou en choisit un illisible, n'y répond pas.</summary>
    [Fact]
    public async Task NothingIsAsked_WhenNothingWouldBeReplaced()
    {
        Work();
        _dialogs.NewDomain = null;
        await _vm.CreateNewDomainCommand.ExecuteAsync(null);
        _dialogs.OpenPath = null;
        await _vm.LoadFromFileCommand.ExecuteAsync(null);
        await _vm.OpenLabFileCommand.ExecuteAsync(null);

        foreach (var extension in new[] { ".smad-x.json", LabService.FileExtension, LabSubmissionService.FileExtension })
        {
            _dialogs.OpenPath = TempFile(extension);
            File.WriteAllText(_dialogs.OpenPath, "illisible");
            await (extension == ".smad-x.json" ? _vm.LoadFromFileCommand : _vm.OpenLabFileCommand).ExecuteAsync(null);
        }

        Assert.Equal(0, _dialogs.UnsavedAsked);
        Assert.Equal("Mon travail", _vm.RootObject!.Description);
    }

    /// <summary>Le travail enregistré dans le fichier qu'on ouvre : c'est lui qui s'ouvre, pas le contenu d'avant.</summary>
    [Fact]
    public async Task SavingOverTheFileBeingOpened_OpensWhatWasSaved()
    {
        _dialogs.OpenPath = _dialogs.SavePath = DomainFile();
        Work();
        _dialogs.UnsavedAnswer = UnsavedChoice.Save;

        await _vm.LoadFromFileCommand.ExecuteAsync(null);

        Assert.Equal(("contoso.com", "Mon travail"), (_vm.RootObject!.Name, _vm.RootObject.Description));
    }

    [Fact]
    public void LookingAround_IsNotAChange()
    {
        // La liste des tiers de la fenêtre rend son index à chaque sélection ; un tier inconnu y est à l'index 0
        var user = Flatten(_vm.RootObject!).First(o => o.Type == ADObjectType.User && o.Tier != null);
        user.Tier = "Tier inconnu";
        typeof(MainWindowViewModel).GetMethod("MarkSaved", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(_vm, null);
        foreach (var o in Flatten(_vm.RootObject!).ToList())
        {
            _vm.SelectObject(o);
            _vm.SelectedObjectTierIndex = _vm.SelectedObjectTierIndex;
        }
        Assert.False(_vm.HasUnsavedChanges);
        Assert.Equal("Tier inconnu", user.Tier);

        LocalizationService.Instance.SetLanguage("en-US");
        Assert.False(_vm.HasUnsavedChanges);

        // Un vrai changement le reste quand la langue change
        Work();
        LocalizationService.Instance.SetLanguage("fr-FR");
        Assert.True(_vm.HasUnsavedChanges);
    }

    // ─── « Recommencer » ────────────────────────────────────────────────────────

    [Fact]
    public async Task StartingOver_AsksFirst_AndKeepsTheAnswersUnsaved()
    {
        await _vm.OpenStartupFileAsync(SubjectFile());
        var lab = _dialogs.LastLab!;
        lab.CheckCommand.Execute(null);
        lab.StudentName = "Lou";

        // Seules les réponses et le nom ont changé : ils restent, rien à demander, et ils restent à enregistrer
        await lab.RestartCommand.ExecuteAsync(null);
        Assert.Equal(0, _dialogs.UnsavedAsked);
        Assert.False(lab.HasBeenChecked);
        Assert.True(_vm.HasUnsavedChanges);

        Work();
        lab.CheckCommand.Execute(null);
        _dialogs.UnsavedAnswer = UnsavedChoice.Cancel;
        await lab.RestartCommand.ExecuteAsync(null);
        Assert.Equal(1, _dialogs.UnsavedAsked);
        Assert.Equal("Mon travail", _vm.RootObject!.Description);
        Assert.True(lab.HasBeenChecked); // la vérification reste affichée

        _dialogs.UnsavedAnswer = UnsavedChoice.Save;
        _dialogs.SavePath = TempFile(LabSubmissionService.FileExtension);
        await lab.RestartCommand.ExecuteAsync(null);
        Assert.Equal("Mon travail", new LabSubmissionService().LoadFile(_dialogs.SavePath).Work.Domain.Description); // la copie, pas le domaine seul
        Assert.NotEqual("Mon travail", _vm.RootObject.Description);
        Assert.False(_vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task StartingOver_WithoutAName_SaysSoInTheLabWindow()
    {
        await _vm.OpenStartupFileAsync(SubjectFile());
        Work();
        _dialogs.UnsavedAnswer = UnsavedChoice.Save;

        await _dialogs.LastLab!.RestartCommand.ExecuteAsync(null);

        Assert.Equal("Mon travail", _vm.RootObject!.Description);
        Assert.Equal(LocalizationService.Instance["Lab.Submission.NeedName"], _dialogs.LastLab.SubmissionStatus);
    }

    // ─── Renommer, puis annuler ─────────────────────────────────────────────────

    [Fact]
    public void RenamingAnAccount_IsUndoneAndRedone_WithEveryReference()
    {
        ADObject Get(string name) => Flatten(_vm.RootObject!).Single(o => o.Name == name);
        Get("SRV-FILE-01").Sessions = ["adm-lmartin"];
        Get("Default Domain Policy").GpoDenyInteractiveLogon = ["adm-lmartin"];
        _vm.RecordHistory();
        void Cites(string name)
        {
            Assert.Equal([name], Get("SRV-FILE-01").Sessions!);
            Assert.Equal([name], Get("Default Domain Policy").GpoDenyInteractiveLogon!);
        }

        _vm.SelectObject(Get("adm-lmartin"));
        _vm.ConfirmRenameCommand.Execute("adm-louis");
        Cites("adm-louis");
        _vm.UndoCommand.Execute(null);
        Cites("adm-lmartin");
        _vm.RedoCommand.Execute(null);
        Cites("adm-louis");
    }

    /// <summary>Exercice ouvert depuis le menu, réponses seules : « Enregistrer » écrit la copie, pas un domaine sans elles.</summary>
    [Fact]
    public async Task AnswersAlone_AreSavedInTheSubmission_BeforeAnotherExercise()
    {
        await _vm.OpenBuiltInLabCommand.ExecuteAsync(_vm.BuiltInLabs[0]);
        Assert.False(_vm.IsLabMode);
        _dialogs.LastLab!.StudentName = "Lou";
        _dialogs.UnsavedAnswer = UnsavedChoice.Save;
        _dialogs.SavePath = TempFile(LabSubmissionService.FileExtension);
        await _vm.OpenBuiltInLabCommand.ExecuteAsync(_vm.BuiltInLabs[1]);
        Assert.Equal(1, _dialogs.UnsavedAsked);
        Assert.Equal("Lou", new LabSubmissionService().LoadFile(_dialogs.SavePath).Student);
    }

    [Fact]
    public async Task SavingTheDomainFile_DoesNotCountTheAnswersAsSaved()
    {
        await _vm.OpenBuiltInLabCommand.ExecuteAsync(_vm.BuiltInLabs[0]);
        _dialogs.LastLab!.StudentName = "Lou";
        Work();
        _dialogs.SavePath = TempFile(".smad-x.json");
        await _vm.SaveToFileCommand.ExecuteAsync(null);
        Assert.True(_vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task ChangingTheLanguage_IsNotWorkOnTheDomain_EvenWithUnsavedAnswers()
    {
        await _vm.OpenBuiltInLabCommand.ExecuteAsync(_vm.BuiltInLabs[0]);
        _dialogs.LastLab!.StudentName = "Lou";
        LocalizationService.Instance.SetLanguage("en-US");
        try
        {
            await _dialogs.LastLab.RestartCommand.ExecuteAsync(null);
            Assert.Equal(0, _dialogs.UnsavedAsked);
            Assert.True(_vm.HasUnsavedChanges); // le nom, lui, n'est toujours pas enregistré
        }
        finally { LocalizationService.Instance.SetLanguage("fr-FR"); }
    }
}
