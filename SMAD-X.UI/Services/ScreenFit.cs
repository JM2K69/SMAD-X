using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SMADX.Services
{
    /// <summary>
    /// Aucune fenêtre plus grande que l'écran : à l'ouverture, une fenêtre est ramenée à la zone de travail (l'écran sans la
    /// barre des tâches), ses tailles minimales comprises. Sur un 1366×768, ou en 1080p agrandi à 150 %, les boutons du bas
    /// (« Vérifier », « Enregistrer ma copie ») restent ainsi visibles.
    /// </summary>
    public static class ScreenFit
    {
        private static bool _installed;

        /// <summary>À appeler une fois, au démarrage de l'application : vaut pour toutes ses fenêtres.</summary>
        public static void Install()
        {
            if (_installed) return;
            _installed = true;
            Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => Fit(window));
        }

        /// <summary>La taille à donner : celle voulue, sans dépasser la place disponible.</summary>
        public static Size Limit(Size wanted, Size available) =>
            new(Math.Min(wanted.Width, available.Width), Math.Min(wanted.Height, available.Height));

        private static void Fit(Window window)
        {
            if (window.Screens.ScreenFromWindow(window) is not { } screen || screen.Scaling <= 0) return;
            var frame = window.FrameSize is { } outer
                ? new Size(Math.Max(0, outer.Width - window.ClientSize.Width), Math.Max(0, outer.Height - window.ClientSize.Height))
                : default;
            var available = new Size(screen.WorkingArea.Width / screen.Scaling - frame.Width, screen.WorkingArea.Height / screen.Scaling - frame.Height);
            if (available.Width <= 0 || available.Height <= 0) return;

            // Les minimums d'abord : ils empêcheraient de réduire la fenêtre
            window.MinWidth = Math.Min(window.MinWidth, available.Width);
            window.MinHeight = Math.Min(window.MinHeight, available.Height);
            if (window.WindowState != WindowState.Normal) return;

            var size = Limit(window.ClientSize, available);
            if (size == window.ClientSize) return;
            if (size.Width < window.ClientSize.Width) window.Width = size.Width;
            if (size.Height < window.ClientSize.Height)
            {
                if (window.SizeToContent != SizeToContent.Manual) window.MaxHeight = size.Height;
                else window.Height = size.Height;
            }
            // Recentrée dans la zone de travail : son bord haut ou bas dépassait
            var area = screen.WorkingArea;
            var width = (int)((size.Width + frame.Width) * screen.Scaling);
            var height = (int)((size.Height + frame.Height) * screen.Scaling);
            window.Position = new PixelPoint(area.X + Math.Max(0, (area.Width - width) / 2), area.Y + Math.Max(0, (area.Height - height) / 2));
        }
    }
}
