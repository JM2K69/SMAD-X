using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SMADX.Models
{
    /// <summary>
    /// Nœud pour l'affichage dans le TreeView avec support de l'édition
    /// </summary>
    public partial class ADTreeNode : ObservableObject
    {
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(TierColor))]
        private ADObject _data;

        [ObservableProperty]
        private ObservableCollection<ADTreeNode> _children = new ObservableCollection<ADTreeNode>();

        [ObservableProperty]
        private bool _isExpanded;

        [ObservableProperty]
        private bool _isSelected;

        [ObservableProperty]
        private bool _isEditing;

        [ObservableProperty]
        private bool _isVisible = true;

        /// <summary>Badge du dernier audit : gravité du constat le plus grave sur l'objet (null = aucun).</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasAuditFindings))]
        private Services.Audit.AuditSeverity? _auditSeverity;

        /// <summary>Couleur du badge d'audit.</summary>
        [ObservableProperty]
        private string _auditBadgeColor = "#7F8C8D";

        /// <summary>Infobulle du badge : nombre de constats et règles concernées.</summary>
        [ObservableProperty]
        private string _auditTooltip = string.Empty;

        public bool HasAuditFindings => AuditSeverity.HasValue;

        public ADTreeNode? Parent { get; set; }

        public ADTreeNode(ADObject data)
        {
            _data = data;

            // S'abonner aux changements de propriétés de Data
            _data.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(ADObject.TierColor))
                {
                    OnPropertyChanged(nameof(TierColor));
                }
                if (e.PropertyName is nameof(ADObject.EnforcedGPOs) or nameof(ADObject.DisabledGPOs))
                {
                    OnPropertyChanged(nameof(LinkedGPOsSummary));
                }
            };

            // S'abonner aux changements de la collection LinkedGPOs
            _data.LinkedGPOs.CollectionChanged += OnLinkedGPOsChanged;

            // S'abonner aux changements de la collection Delegations
            _data.Delegations.CollectionChanged += OnDelegationsChanged;

            foreach (var child in data.Children)
            {
                var childNode = new ADTreeNode(child)
                {
                    Parent = this
                };
                _children.Add(childNode);
            }
        }

        private void OnLinkedGPOsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            OnPropertyChanged(nameof(HasLinkedGPOs));
            OnPropertyChanged(nameof(LinkedGPOsSummary));
        }

        private void OnDelegationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            OnPropertyChanged(nameof(HasDelegations));
            OnPropertyChanged(nameof(DelegationsSummary));
        }

        /// <summary>
        /// Vrai si cet objet (OU ou Domain) a des GPOs liées
        /// </summary>
        public bool HasLinkedGPOs => Data.LinkedGPOs.Count > 0;

        /// <summary>
        /// Résumé des GPOs liées, affiché en tooltip dans le TreeView
        /// </summary>
        public string LinkedGPOsSummary =>
            Data.LinkedGPOs.Count == 0
                ? string.Empty
                : "🔗 " + string.Join(", ", Data.LinkedGPOs.Select(Data.LinkLabel));

        /// <summary>
        /// Vrai si cet objet a des délégations définies
        /// </summary>
        public bool HasDelegations => Data.Delegations.Count > 0;

        /// <summary>
        /// Résumé des délégations, affiché en tooltip dans le TreeView
        /// </summary>
        public string DelegationsSummary
        {
            get
            {
                if (Data.Delegations.Count == 0) return string.Empty;
                var lines = Data.Delegations.Select(d =>
                    $"👤 {d.TrusteeName} → {d.Right} ({d.RightCategory})");
                return string.Join("\n", lines);
            }
        }

        /// <summary>
        /// Icône basée sur le type d'objet
        /// </summary>
        public string Icon => Data.Type switch
        {
            ADObjectType.Domain => "🌐",
            ADObjectType.OrganizationalUnit => "📁",
            ADObjectType.Container => "📦",
            ADObjectType.User => "👤",
            ADObjectType.Group => "👥",
            ADObjectType.Computer => "💻",
            ADObjectType.GMSA => "🔐",
            ADObjectType.Policy => "📋",
            ADObjectType.PasswordSettingsObject => "🔑",
            _ => "❓"
        };

        /// <summary>
        /// Couleur basée sur le Tier
        /// </summary>
        public string TierColor => Data.TierColor;
    }
}
