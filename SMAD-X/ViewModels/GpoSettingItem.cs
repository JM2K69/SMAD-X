using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using SMADX.Models;
using SMADX.Services;

namespace SMADX.ViewModels
{
    /// <summary>
    /// Un paramètre dans l'éditeur d'une GPO : non configuré, activé ou désactivé, ou une valeur à saisir. Une valeur que le
    /// paramètre ne prend pas (du texte pour un nombre) est refusée, l'ancienne reste.
    /// </summary>
    public sealed class GpoSettingItem(GpoSetting setting, ADObject gpo, Action changed) : ObservableObject
    {
        private static LocalizationService Loc => LocalizationService.Instance;

        public string Name => setting.Name.Resolve(Loc.CurrentCulture.Name);
        public string Side => Loc[setting.Side == GpoSettingSide.Computer ? "Rsop.ComputerHalf" : "Rsop.UserHalf"];
        public string NotConfigured => Loc["Gpo.NotConfigured"];
        public bool IsChoice => setting.Choices.Count > 0;

        public IReadOnlyList<string> Choices { get; } =
            setting.Choices.Select(c => setting.Display(c, Loc.CurrentCulture.Name)).Prepend(Loc["Gpo.NotConfigured"]).ToList();

        private string? Value => gpo.GpoSettings?.GetValueOrDefault(setting.Id);

        public int ChoiceIndex
        {
            get => Value is { } value ? setting.Choices.ToList().IndexOf(value) + 1 : 0;
            set
            {
                if (value >= 0) Set(value == 0 ? null : setting.Choices[value - 1]);
            }
        }

        public string Text
        {
            get => Value ?? string.Empty;
            set => Set(string.IsNullOrWhiteSpace(value) ? null : value.Trim());
        }

        private void Set(string? value)
        {
            if (value != Value && (value == null || setting.Accepts(value)))
            {
                var settings = gpo.GpoSettings ?? new SortedDictionary<string, string>(StringComparer.Ordinal);
                if (value == null) settings.Remove(setting.Id);
                else settings[setting.Id] = value;
                gpo.GpoSettings = settings.Count > 0 ? settings : null;
                changed();
            }
            OnPropertyChanged(IsChoice ? nameof(ChoiceIndex) : nameof(Text));
        }
    }
}
