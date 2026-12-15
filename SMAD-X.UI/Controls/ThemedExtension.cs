using System;
using Avalonia.Markup.Xaml;
using SMADX.Services;

namespace SMADX.Controls
{
    /// <summary>
    /// Une couleur d'état écrite dans le XAML, qui suit le thème : <c>Foreground="{ui:Themed '#27AE60'}"</c> garde ce vert
    /// en thème sombre et prend un vert plus foncé, lisible sur blanc, en thème clair (voir <see cref="ThemeColors"/>).
    /// </summary>
    public sealed class ThemedExtension : MarkupExtension
    {
        public ThemedExtension(string color) => Color = color;

        /// <summary>La couleur du thème sombre, « #RRGGBB » ou « #AARRGGBB ».</summary>
        public string Color { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider) => ThemeColors.Text(Color);
    }

    /// <summary>
    /// Le fond d'une pastille au texte blanc : <c>Background="{ui:Fill '#E67E22'}"</c> prend la teinte foncée dans les deux
    /// thèmes, car le blanc ne se lit pas sur un orange ou un jaune vif.
    /// </summary>
    public sealed class FillExtension : MarkupExtension
    {
        public FillExtension(string color) => Color = color;

        /// <summary>La couleur d'origine, « #RRGGBB ».</summary>
        public string Color { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider) => ThemeColors.Fill(Color);
    }
}
