using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using SMADX.Services;
using SMADX.Services.Updates;

namespace SMADX.Controls
{
    /// <summary>
    /// Le bouton d'en-tête de la version, commun à SMAD-X, SMAR-X et SMAG-X (style Button.header de Suite.axaml). Il montre
    /// la version de ce poste (« v0.23.1 ») et, cliqué, demande tout de suite à GitHub s'il y a plus récent. Quand une
    /// version plus récente est publiée, il devient « ↑ 0.24.0 », en couleur, et rouvre la fenêtre de mise à jour (après
    /// « Plus tard », ou quand elle n'a pas été montrée pendant un examen).
    /// </summary>
    public class UpdateBadge : Button
    {
        protected override Type StyleKeyOverride => typeof(Button);

        private IDisposable? _foreground;

        public UpdateBadge()
        {
            Classes.Add("header");
            Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(this) is not Window owner) return;
                if (SuiteUpdates.Available is { } release) await SuiteUpdates.ShowAsync(owner, release);
                else await SuiteUpdates.CheckNowAsync(owner);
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
            var french = CopyButton.French();
            var current = SuitePlatform.CurrentVersion.ToString(3);
            _foreground?.Dispose();
            _foreground = Bind(ForegroundProperty, this.GetResourceObservable(release != null ? "Accent" : "TextMuted"));
            FontWeight = release != null ? FontWeight.SemiBold : FontWeight.Normal;
            Content = release != null ? $"↑ {release.Version}" : $"v{current}";
            ToolTip.SetTip(this, release != null
                ? french ? $"SMA-X {release.Version} est disponible : cliquez pour mettre à jour" : $"SMA-X {release.Version} is available: click to update"
                : french ? $"SMA-X {current} : cliquez pour rechercher une mise à jour" : $"SMA-X {current}: click to check for an update");
        }
    }
}
