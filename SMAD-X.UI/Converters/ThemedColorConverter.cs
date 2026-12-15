using System;
using System.Globalization;
using Avalonia.Data.Converters;
using SMADX.Services;

namespace SMADX.Converters
{
    /// <summary>
    /// Une couleur d'état donnée en texte (« #27AE60 ») par un modèle, en pinceau qui suit le thème : la teinte d'origine en
    /// sombre, une teinte plus foncée, lisible sur blanc, en clair (voir <see cref="ThemeColors"/>).
    /// </summary>
    public sealed class ThemedColorConverter : IValueConverter
    {
        public static readonly ThemedColorConverter Instance = new();

        /// <summary>Le fond d'une pastille au texte blanc : la teinte foncée dans les deux thèmes.</summary>
        public static readonly ThemedColorConverter Fill = new() { _fill = true };

        private bool _fill;

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is string { Length: > 0 } color ? (_fill ? ThemeColors.Fill(color) : ThemeColors.Text(color)) : null;

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
