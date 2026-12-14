using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using SMADX.Services;

namespace SMADX.Controls
{
    /// <summary>
    /// Le bouton d'en-tête « ↑ 0.23.0 » : visible quand une version plus récente de la suite est publiée, il rouvre la
    /// fenêtre de mise à jour (après « Plus tard », ou quand elle n'a pas été montrée pendant un examen). Commun à SMAD-X,
    /// SMAR-X et SMAG-X ; il prend le style Button.header de Suite.axaml.
    /// </summary>
    public class UpdateBadge : Button
    {
        protected override Type StyleKeyOverride => typeof(Button);

        public UpdateBadge()
        {
            Classes.Add("header");
            IsVisible = false;
            FontWeight = Avalonia.Media.FontWeight.SemiBold;
            Bind(ForegroundProperty, this.GetResourceObservable("Accent"));
            Click += async (_, _) =>
            {
                if (SuiteUpdates.Available is { } release && TopLevel.GetTopLevel(this) is Window owner)
                    await SuiteUpdates.ShowAsync(owner, release);
            };
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            SuiteUpdates.AvailableChanged += Refresh;
            Refresh();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            SuiteUpdates.AvailableChanged -= Refresh;
            base.OnDetachedFromVisualTree(e);
        }

        private void Refresh()
        {
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Post(Refresh);
                return;
            }
            var release = SuiteUpdates.Available;
            IsVisible = release != null;
            if (release == null) return;
            Content = $"↑ {release.Version}";
            ToolTip.SetTip(this, CopyButton.French()
                ? $"SMA-X {release.Version} est disponible : cliquez pour mettre à jour"
                : $"SMA-X {release.Version} is available: click to update");
        }
    }
}
