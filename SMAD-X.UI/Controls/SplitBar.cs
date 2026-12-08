using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace SMADX.Controls
{
    /// <summary>
    /// Une barre en deux parties : la première à gauche, la seconde à droite sur la même ligne quand les deux tiennent ;
    /// sinon la seconde passe dessous, toujours à droite (une fenêtre étroite, des libellés plus longs dans une autre
    /// langue). Rien ne dépasse du bord : par exemple, le nom de l'apprenant et les boutons d'une fenêtre d'exercice.
    /// </summary>
    public class SplitBar : Panel
    {
        public static readonly StyledProperty<double> SpacingProperty =
            AvaloniaProperty.Register<SplitBar, double>(nameof(Spacing), 16);

        public static readonly StyledProperty<double> RowSpacingProperty =
            AvaloniaProperty.Register<SplitBar, double>(nameof(RowSpacing), 10);

        static SplitBar() => AffectsMeasure<SplitBar>(SpacingProperty, RowSpacingProperty);

        /// <summary>L'écart minimal entre les deux parties sur une même ligne.</summary>
        public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

        /// <summary>L'écart entre les deux lignes, quand la seconde partie passe dessous.</summary>
        public double RowSpacing { get => GetValue(RowSpacingProperty); set => SetValue(RowSpacingProperty, value); }

        /// <summary>Vrai si les deux parties sont sur une seule ligne (au dernier agencement).</summary>
        public bool IsSingleLine { get; private set; } = true;

        private (Control? Left, Control? Right) Parts()
        {
            var visible = Children.Where(c => c.IsVisible).ToList();
            return (visible.ElementAtOrDefault(0), visible.ElementAtOrDefault(1));
        }

        private bool Fits(double width, Size left, Size right) => left.Width + Spacing + right.Width <= width + 0.5;

        protected override Size MeasureOverride(Size availableSize)
        {
            // Chaque partie à sa largeur naturelle : c'est elle qui décide d'une ou de deux lignes
            var natural = new Size(double.PositiveInfinity, availableSize.Height);
            foreach (var child in Children) child.Measure(natural);
            var (left, right) = Parts();
            if (left is null) return default;
            if (right is null) return left.DesiredSize;

            var (l, r) = (left.DesiredSize, right.DesiredSize);
            if (Fits(availableSize.Width, l, r))
                return new Size(l.Width + Spacing + r.Width, Math.Max(l.Height, r.Height));
            return new Size(Math.Min(Math.Max(l.Width, r.Width), availableSize.Width), l.Height + RowSpacing + r.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var (left, right) = Parts();
            if (left is null) return finalSize;
            var l = left.DesiredSize;
            if (right is null)
            {
                left.Arrange(new Rect(0, 0, Math.Min(l.Width, finalSize.Width), finalSize.Height));
                return finalSize;
            }

            var r = right.DesiredSize;
            IsSingleLine = Fits(finalSize.Width, l, r);
            if (IsSingleLine)
            {
                double height = Math.Max(l.Height, r.Height);
                left.Arrange(new Rect(0, (height - l.Height) / 2, l.Width, l.Height));
                right.Arrange(new Rect(finalSize.Width - r.Width, (height - r.Height) / 2, r.Width, r.Height));
            }
            else
            {
                left.Arrange(new Rect(0, 0, Math.Min(l.Width, finalSize.Width), l.Height));
                double width = Math.Min(r.Width, finalSize.Width);
                right.Arrange(new Rect(finalSize.Width - width, l.Height + RowSpacing, width, r.Height));
            }
            return finalSize;
        }
    }
}
