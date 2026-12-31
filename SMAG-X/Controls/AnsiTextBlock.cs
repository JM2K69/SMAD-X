using Avalonia;
using Avalonia.Controls;

namespace SMAGX.Controls;

/// <summary>Un texte de Git avec ses couleurs (les codes ANSI), à sélectionner et copier : les changements d'une pull request.</summary>
public sealed class AnsiTextBlock : SelectableTextBlock
{
    public static readonly StyledProperty<string?> AnsiProperty = AvaloniaProperty.Register<AnsiTextBlock, string?>(nameof(Ansi));

    public string? Ansi { get => GetValue(AnsiProperty); set => SetValue(AnsiProperty, value); }

    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != AnsiProperty) return;
        Inlines ??= [];
        Inlines.Clear();
        AnsiText.Append(Inlines, (Ansi ?? "").TrimEnd('\n'));
    }
}
