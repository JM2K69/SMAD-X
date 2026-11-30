using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SMAGX.Views;

/// <summary>« Enregistrer ma copie » : le nom de l'élève (obligatoire) et son identifiant (facultatif), repris par les notes.</summary>
public partial class CopyWindow : Window
{
    public CopyWindow() => InitializeComponent();

    public CopyWindow(string name) : this()
    {
        NameBox.Text = name;
        Opened += (_, _) => NameBox.Focus();
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text?.Trim() ?? "";
        if (name.Length == 0)
        {
            ErrorText.Text = SmagxText.Instance.T("Indiquez votre prénom et votre nom.", "Enter your first and last name.");
            ErrorText.IsVisible = true;
            return;
        }
        Close(((string Name, string? Id)?)(name, IdBox.Text?.Trim()));
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
