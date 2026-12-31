using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using SMADX.Models;
using SMAGX.Labs;

namespace SMADX.Studio.ViewModels
{
    /// <summary>Un scénario fourni avec SMAG-X, dans la liste : son étape, son titre, seul ou à deux, son niveau et sa durée.</summary>
    public sealed class SmagxScenarioItem(SmagxLab lab, string culture)
    {
        public SmagxLab Lab { get; } = lab;
        /// <summary>« 3 » pour le parcours Git, « C3 » pour celui de la certification.</summary>
        public string Step { get; } = lab.Step > 0 ? (lab.Track is null ? "" : "C") + lab.Step : "·";
        public string Title { get; } = lab.Title.Resolve(culture);
        public string Kind { get; } = lab.IsPair ? StudioText.Instance.T("à deux", "by two") : StudioText.Instance.T("seul", "alone");
        public string Level { get; } = lab.Level switch
        {
            LabLevel.Beginner => StudioText.Instance.T("débutant", "beginner"),
            LabLevel.Intermediate => StudioText.Instance.T("intermédiaire", "intermediate"),
            _ => StudioText.Instance.T("avancé", "advanced")
        };
        public string Duration { get; } = $"{lab.DurationMinutes} min";

        /// <summary>Le début de l'énoncé, sans son titre : de quoi reconnaître le scénario.</summary>
        public string Summary { get; } = Excerpt(lab.Statement.Resolve(culture));

        private static string Excerpt(string statement)
        {
            var paragraphs = statement.ReplaceLineEndings("\n").Split("\n\n")
                .Select(p => p.Trim())
                .Where(p => p.Length > 0 && !p.StartsWith('#'))
                .Take(2);
            return string.Join("\n\n", paragraphs).Replace("**", "").Replace("`", "");
        }
    }

    /// <summary>
    /// Fenêtre « Nouvel exercice ou examen SMAG-X » : un des scénarios fournis avec SMAG-X, pris comme exercice
    /// (vérifications et indices à la demande) ou comme examen (ni indice ni score ; « Vérifier » au choix).
    /// </summary>
    public sealed partial class SmagxScenarioPickerViewModel : ObservableObject
    {
        public SmagxScenarioPickerViewModel()
        {
            var culture = StudioText.Instance.Culture;
            foreach (var lab in SmagxBuiltInLabs.Everything()) Scenarios.Add(new SmagxScenarioItem(lab, culture));
            _selected = Scenarios[0];
        }

        public List<SmagxScenarioItem> Scenarios { get; } = new();

        [ObservableProperty] private SmagxScenarioItem _selected;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsPractice))]
        private bool _isExam;

        public bool IsPractice
        {
            get => !IsExam;
            set => IsExam = !value;
        }

        /// <summary>En examen : l'élève peut demander « Vérifier » (il voit quels objectifs sont atteints, sans score).</summary>
        [ObservableProperty] private bool _examCheck;

        /// <summary>
        /// Une copie du scénario choisi, à adapter : un examen prend un identifiant à lui (« publier-examen »), pour que
        /// ses copies ne se confondent pas avec celles de l'exercice du même nom.
        /// </summary>
        public SmagxLab Create()
        {
            var lab = SmagxLabService.Parse(SmagxLabService.Serialize(Selected.Lab));
            lab.Exam = IsExam;
            lab.ExamCheck = IsExam && ExamCheck;
            if (IsExam) lab.Id += StudioText.Instance.T("-examen", "-exam");
            return lab;
        }
    }
}
