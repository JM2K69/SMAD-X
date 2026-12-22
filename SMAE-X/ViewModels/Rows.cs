using CommunityToolkit.Mvvm.ComponentModel;
using SMAEX.Snapshots;

namespace SMAEX.App.ViewModels;

/// <summary>Un sujet qui diffère (un compte, un dossier, une GPO…) : son en-tête dans la liste, et ses propriétés.</summary>
public sealed partial class SubjectRow : ObservableObject
{
    private bool _updating;

    public SubjectRow(SubjectChange change)
    {
        Change = change;
        Properties = change.Properties.Select(p => new PropertyRow(this, p)).ToList();
    }

    public SubjectChange Change { get; }
    public IReadOnlyList<PropertyRow> Properties { get; }

    [ObservableProperty] private string _label = "";
    [ObservableProperty] private string _kindText = "";
    [ObservableProperty] private string _areaText = "";

    public string KindClass => Change.Kind switch
    {
        SubjectChangeKind.Added => "added",
        SubjectChangeKind.Removed => "removed",
        _ => "modified"
    };

    public bool IsAdded => Change.Kind == SubjectChangeKind.Added;
    public bool IsRemoved => Change.Kind == SubjectChangeKind.Removed;
    public bool IsModified => Change.Kind == SubjectChangeKind.Modified;

    /// <summary>Coché si toutes ses propriétés le sont, décoché si aucune, indéterminé entre les deux ; le cocher coche tout.</summary>
    public bool? IsChecked
    {
        get
        {
            var n = Properties.Count(p => p.IsChecked);
            return n == 0 ? false : n == Properties.Count ? true : null;
        }
        set
        {
            _updating = true;
            foreach (var p in Properties) p.IsChecked = value == true;
            _updating = false;
            OnPropertyChanged();
        }
    }

    internal void ChildChanged()
    {
        if (!_updating) OnPropertyChanged(nameof(IsChecked));
    }

    public void Relabel(bool french)
    {
        Label = FactText.Subject(Change.Area, Change.Machine, Change.Subject, french);
        AreaText = FactText.AreaName(Change.Area, french);
        KindText = SmaexText.Instance[$"Kind.{Change.Kind}"];
        foreach (var p in Properties) { p.Relabel(french); p.QuestionRenamed(); }
    }

    /// <summary>Le texte où chercher : le sujet, ses propriétés et leurs valeurs.</summary>
    public bool Matches(string search) =>
        search.Length == 0
        || Label.Contains(search, StringComparison.OrdinalIgnoreCase)
        || Change.Subject.Contains(search, StringComparison.OrdinalIgnoreCase)
        || Properties.Any(p => p.Label.Contains(search, StringComparison.OrdinalIgnoreCase) || p.Values.Contains(search, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Une propriété qui diffère : à cocher pour en faire une vérification, avec ses points.</summary>
public sealed partial class PropertyRow(SubjectRow parent, PropertyChange change) : ObservableObject
{
    public SubjectRow Parent { get; } = parent;
    public PropertyChange Change { get; } = change;

    [ObservableProperty] private bool _isChecked;
    [ObservableProperty] private decimal? _points = 1;
    /// <summary>La question du barème où la vérification est rangée ; null : hors question.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(QuestionText))] private QuestionRow? _question;

    public string QuestionText => Question?.Title is { Length: > 0 } title ? title : "+ " + SmaexText.Instance["Scheme.Question"];

    internal void QuestionRenamed() => OnPropertyChanged(nameof(QuestionText));
    [ObservableProperty] private string _label = "";
    [ObservableProperty] private string _values = "";

    public string Key => Evaluation.EvalCheck.KeyOf(Parent.Change.Area, Parent.Change.Machine, Parent.Change.Subject, Change.Property);

    partial void OnIsCheckedChanged(bool value) => Parent.ChildChanged();

    public void Relabel(bool french)
    {
        var area = Parent.Change.Area;
        Label = FactText.Property(area, Change.Property, french);
        Values = $"{FactText.Value(area, Change.Property, Change.Before, french)}  →  {FactText.Value(area, Change.Property, Change.After, french)}";
    }
}

/// <summary>Une question du barème : son titre, ses points, au prorata ou en tout ou rien.</summary>
public sealed partial class QuestionRow(string id) : ObservableObject
{
    public string Id { get; } = id;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private decimal? _points = 1;
    [ObservableProperty] private bool _allOrNothing;
    [ObservableProperty] private string _countText = "";
}

/// <summary>Un filtre par domaine (Tout, Active Directory, GPO…), avec le nombre de sujets qui diffèrent.</summary>
public sealed partial class AreaFilter(string? area) : ObservableObject
{
    public string? Area { get; } = area;
    [ObservableProperty] private string _label = "";
}
