using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace SMADX.Models
{
    /// <summary>Ce qui porte des liens de GPO : le domaine, une OU ou un site.</summary>
    public interface IGpoLinkHolder
    {
        /// <summary>Noms des GPO liées, de la plus prioritaire (ordre de lien 1) à la moins prioritaire.</summary>
        ObservableCollection<string> LinkedGPOs { get; }

        /// <summary>
        /// Parmi les GPO liées, celles dont le lien est appliqué (« Enforced » dans la console, option 2 de gPLink). Null
        /// quand il n'y en a pas.
        /// </summary>
        ObservableCollection<string>? EnforcedGPOs { get; set; }

        /// <summary>
        /// Parmi les GPO liées, celles dont le lien est désactivé (« Lien activé » décoché dans la console, option 1 de
        /// gPLink) : le lien reste, la GPO ne s'applique pas par lui. Null quand il n'y en a pas.
        /// </summary>
        ObservableCollection<string>? DisabledGPOs { get; set; }
    }

    /// <summary>
    /// Liens de GPO appliqués (« Enforced ») : une GPO ainsi liée passe devant toutes celles qui ne le sont pas, et une
    /// OU ne peut plus la contredire. Un nom d'<see cref="IGpoLinkHolder.EnforcedGPOs"/> ne compte que s'il est aussi lié.
    /// </summary>
    public static class GpoLinks
    {
        public static bool IsEnforced(this IGpoLinkHolder holder, string gpo) =>
            holder.EnforcedGPOs is { } enforced && enforced.Contains(gpo, StringComparer.OrdinalIgnoreCase)
            && holder.LinkedGPOs.Contains(gpo, StringComparer.OrdinalIgnoreCase);

        /// <summary>Les GPO liées dont le lien est appliqué, de la plus prioritaire à la moins prioritaire.</summary>
        public static IEnumerable<string> Enforced(this IGpoLinkHolder holder) => holder.LinkedGPOs.Where(holder.IsEnforced);

        /// <summary>La GPO est-elle liée ici par un lien désactivé ?</summary>
        public static bool IsLinkDisabled(this IGpoLinkHolder holder, string gpo) =>
            holder.DisabledGPOs is { } disabled && disabled.Contains(gpo, StringComparer.OrdinalIgnoreCase)
            && holder.LinkedGPOs.Contains(gpo, StringComparer.OrdinalIgnoreCase);

        /// <summary>La GPO est-elle liée ici par un lien activé ?</summary>
        public static bool IsLinkActive(this IGpoLinkHolder holder, string gpo) =>
            holder.LinkedGPOs.Contains(gpo, StringComparer.OrdinalIgnoreCase) && !holder.IsLinkDisabled(gpo);

        /// <summary>Les GPO liées dont le lien est activé, de la plus prioritaire à la moins prioritaire.</summary>
        public static IEnumerable<string> ActiveLinks(this IGpoLinkHolder holder) => holder.LinkedGPOs.Where(g => !holder.IsLinkDisabled(g));

        /// <summary>Les GPO liées dont le lien est désactivé.</summary>
        public static IEnumerable<string> DisabledLinks(this IGpoLinkHolder holder) => holder.LinkedGPOs.Where(holder.IsLinkDisabled);

        /// <summary>« GPO », « GPO (Enforced) », « GPO (lien désactivé) » : le nom affiché d'une GPO liée.</summary>
        public static string LinkLabel(this IGpoLinkHolder holder, string gpo) =>
            gpo + (holder.IsEnforced(gpo) ? " (Enforced)" : "") + (holder.IsLinkDisabled(gpo) ? $" ({Services.LocalizationService.Instance["Gpo.LinkDisabled"]})" : "");

        public static void SetEnforced(this IGpoLinkHolder holder, string gpo, bool enforced) =>
            holder.EnforcedGPOs = With(holder, holder.EnforcedGPOs, gpo, enforced);

        public static void SetLinkDisabled(this IGpoLinkHolder holder, string gpo, bool disabled) =>
            holder.DisabledGPOs = With(holder, holder.DisabledGPOs, gpo, disabled);

        private static ObservableCollection<string>? With(IGpoLinkHolder holder, ObservableCollection<string>? current, string gpo, bool present)
        {
            var names = (current ?? []).Where(n => !Same(n, gpo)).ToList();
            if (present && holder.LinkedGPOs.FirstOrDefault(n => Same(n, gpo)) is { } linked) names.Add(linked);
            return names.Count > 0 ? new(names) : null;
        }

        /// <summary>Lie la GPO par un lien activé : un lien désactivé qui existe déjà est réactivé.</summary>
        public static void LinkActive(this IGpoLinkHolder holder, string gpo)
        {
            if (!holder.LinkedGPOs.Contains(gpo, StringComparer.OrdinalIgnoreCase)) holder.LinkedGPOs.Add(gpo);
            holder.SetLinkDisabled(gpo, false);
        }

        /// <summary>Retire le lien, et ses états (appliqué, désactivé) avec lui : une GPO liée de nouveau repart d'un lien ordinaire.</summary>
        public static bool Unlink(this IGpoLinkHolder holder, string gpo)
        {
            holder.SetEnforced(gpo, false);
            holder.SetLinkDisabled(gpo, false);
            var removed = false;
            for (var i = holder.LinkedGPOs.Count - 1; i >= 0; i--)
            {
                if (!Same(holder.LinkedGPOs[i], gpo)) continue;
                holder.LinkedGPOs.RemoveAt(i);
                removed = true;
            }
            return removed;
        }

        /// <summary>
        /// Avance (vers l'ordre de lien 1) ou recule une GPO dans la liste des liens ; faux si elle est déjà au bout.
        /// </summary>
        public static bool MoveLink(this IGpoLinkHolder holder, string gpo, bool up)
        {
            for (var i = 0; i < holder.LinkedGPOs.Count; i++)
            {
                if (!Same(holder.LinkedGPOs[i], gpo)) continue;
                var to = up ? i - 1 : i + 1;
                if (to < 0 || to >= holder.LinkedGPOs.Count) return false;
                holder.LinkedGPOs.Move(i, to);
                return true;
            }
            return false;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
