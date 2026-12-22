using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SMADX.Services;
using SMARX.Models;
using SMARX.Services;
using SMARX.Services.Labs;
using SMARX.ViewModels;

namespace SMARX.Views
{
    /// <summary>La fenêtre d'un exercice, à côté de la fenêtre principale où l'apprenant travaille.</summary>
    public partial class SmarxLabWindow : Window
    {
        private static readonly FilePickerFileType SubmissionFiles =
            new(SmarxText.Instance.T("Copie SMAR-X", "SMAR-X copy")) { Patterns = ["*" + SmarxSubmission.FileExtension] };

        public SmarxLabWindow()
        {
            InitializeComponent();
        }

        private SmarxLabViewModel? ViewModel => DataContext as SmarxLabViewModel;

        /// <summary>« Vérifier mes réponses » : une des vérifications permises, après confirmation quand elles sont comptées.</summary>
        private async void OnCheckQuestions(object? sender, RoutedEventArgs e)
        {
            if (ViewModel is not { CanRunQuestionCheck: true } vm) return;
            var text = SmarxText.Instance;
            if (vm.QuestionCheckConfirmation is { } message
                && await ChoiceDialog.ShowAsync(this, vm.QuestionCheckConfirmationTitle, message, text["Lab.CheckQuestions.Yes"], text["Lab.CheckQuestions.No"]) != 0)
                return;
            vm.CheckQuestions();
        }

        /// <summary>Enregistre la copie scellée, à rendre au formateur.</summary>
        private async void OnSave(object? sender, RoutedEventArgs e) => await SaveCopyAsync();

        /// <summary>Faux si l'apprenant renonce, ou n'a pas donné son nom.</summary>
        public async Task<bool> SaveCopyAsync()
        {
            if (ViewModel is not { HasStudentName: true } vm) return false;
            SmarxSubmission? submission = null;
            var name = await DocumentWriter.SaveAsync(this,
                new FilePickerSaveOptions { FileTypeChoices = [SubmissionFiles], SuggestedFileName = vm.SuggestedFileName },
                () => SmarxLabService.SerializeSubmission(submission = vm.Submission()),
                SmarxText.Instance.T("Votre copie n'est pas enregistrée.", "Your copy is not saved."));
            if (name == null || submission == null) return false;
            vm.Saved(name, submission);
            return true;
        }
    }
}
