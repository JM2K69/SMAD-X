using SMAGX.Fidelity;
using SMAGX.Forge;
using SMAGX.Machine;
using SMAGX.Ssh;

namespace SMAGX.Labs;

/// <summary>
/// Le départ d'un scénario, joué avant que l'élève ne prenne la main : projets créés sur la forge, commits poussés par
/// le formateur (un poste caché), fichiers et dépôts préparés sur les postes des rôles. Sur deux SMAG-X, celui qui sert
/// la forge prépare la forge et son rôle ; celui qui la rejoint ne prépare que son rôle.
/// </summary>
public static class SmagxLabSetup
{
    public const string Trainer = "formateur";

    /// <summary>Le second poste caché : une personne de l'équipe, qui ouvre des issues et des pull requests à relire.</summary>
    public const string Colleague = "camille";

    /// <summary>
    /// Le poste d'un rôle : l'identité du rôle (celle de l'élève pour « moi »), son dossier ~/projet, les forges qu'il
    /// joint. C'est le poste que crée l'application ; le correcteur et les tests le créent de même.
    /// </summary>
    public static Workstation NewStation(SmagxRole role, IEnumerable<IForge> forges, string? name = null, string? email = null, string? login = null)
    {
        var ws = new Workstation(role.Login ?? login ?? "eleve", "poste") { FullName = role.Name ?? name, Email = role.Email ?? email };
        ws.Network.AddRange(forges);
        ws.EnsureDirectory(ws.Home + "/projet");
        ws.Cwd = ws.Home + "/projet";
        return ws;
    }

    /// <param name="stations">Les postes des rôles présents sur ce SMAG-X.</param>
    /// <param name="forges">Les forges de ce SMAG-X, à préparer ; null s'il rejoint celles d'un camarade.</param>
    /// <returns>Les commandes du départ qui ont échoué (pour les tests des scénarios), avec leur sortie.</returns>
    public static List<string> Apply(SmagxLab lab, IReadOnlyDictionary<string, Workstation> stations,
        IReadOnlyList<SMAGX.Forge.Forge>? forges, DateTimeOffset start)
    {
        var failures = new List<string>();
        var shells = new Dictionary<Workstation, Shell>();
        var hidden = new Dictionary<string, Workstation>(StringComparer.Ordinal);
        Workstation? current = stations.GetValueOrDefault(lab.Roles.FirstOrDefault()?.Id ?? "");
        var minute = 0;

        Workstation Hidden(string login)
        {
            if (hidden.TryGetValue(login, out var known)) return known;
            var ws = hidden[login] = new Workstation(login, "poste") { Interactive = false, Ask = (_, _) => "yes", Random = new Random(login == Trainer ? 1 : 2) };
            ws.Network.AddRange(forges!);
            Run(ws, $"ssh-keygen -q -N \"\" -f /home/{login}/.ssh/id_ed25519");
            RegisterKey(ws);
            return ws;
        }

        // « hôte:groupe/projet », ou « groupe/projet » sur gitlab.example
        (SMAGX.Forge.Forge? Forge, string Project) Target(string argument)
        {
            var colon = argument.IndexOf(':');
            var host = colon > 0 ? argument[..colon] : "gitlab.example";
            return (forges!.FirstOrDefault(f => f.Host == host), argument[(colon + 1)..]);
        }

        void Run(Workstation ws, string command)
        {
            if (!shells.TryGetValue(ws, out var shell)) shells[ws] = shell = new Shell(ws);
            var date = start.AddMinutes(minute++);
            var (clock, ask, interactive) = (ws.Clock, ws.Ask, ws.Interactive);
            ws.Clock = () => date;
            ws.Ask = (_, _) => "yes";
            ws.Interactive = false;
            try
            {
                var result = shell.Run(SmagxLabGrader.Expand(command, ws)!);
                if (result.ExitCode != 0) failures.Add($"{ws.User}$ {command}\n{result.Display}");
            }
            finally
            {
                (ws.Clock, ws.Ask, ws.Interactive) = (clock, ask, interactive);
            }
        }

        foreach (var step in Transcript.Parse(lab.Setup))
        {
            switch (step.Kind)
            {
                case "@":
                    current = step.Argument is Trainer or Colleague && lab.Roles.All(r => r.Id != step.Argument)
                        ? forges is null ? null : Hidden(step.Argument)
                        : stations.GetValueOrDefault(step.Argument);
                    continue;
                case "forge":
                {
                    if (forges is null) continue;
                    var (forge, project) = Target(step.Argument);
                    forge?.Create(project);
                    continue;
                }
                case "issue" or "label" or "milestone" or "pull" or "protect":
                {
                    if (forges is null) continue;
                    var (forge, project) = Target(step.Argument);
                    var account = current ?? Hidden(Trainer);
                    var action = Action(step, account);
                    (action.Account, action.At) = (account.User, start.AddMinutes(minute++));
                    var outcome = forge?.Act(project, action) ?? new ForgeOutcome("forge");
                    if (!outcome.Ok) failures.Add($"{step.Kind} {step.Argument}: {outcome.Error}");
                    continue;
                }
            }
            if (current is not { } ws) continue;
            switch (step.Kind)
            {
                case "$":
                    Run(ws, step.Argument);
                    break;
                case "write":
                    ws.WriteText(ws.Resolve(step.Argument), SmagxLabGrader.Expand(step.Content, ws) ?? "");
                    break;
                case "append":
                    var path = ws.Resolve(step.Argument);
                    ws.WriteText(path, (ws.FileExists(path) ? ws.ReadText(path) : "") + SmagxLabGrader.Expand(step.Content, ws));
                    break;
                case "delete":
                    ws.DeleteFile(ws.Resolve(step.Argument));
                    break;
                case "mkdir":
                    ws.EnsureDirectory(ws.Resolve(step.Argument));
                    break;
                case "key":
                    if (!RegisterKey(ws)) failures.Add($"{ws.User}: key");
                    break;
                case "trust":
                    Trust(ws, step.Argument);
                    break;
            }
        }
        return failures;
    }

    private static ForgeAction Action(ScenarioStep step, Workstation ws)
    {
        var content = SmagxLabGrader.Expand(step.Content, ws) ?? "";
        if (step.Kind == "label") return new ForgeAction { Kind = ForgeActionKind.CreateLabel, Value = content };
        if (step.Kind == "milestone") return new ForgeAction { Kind = ForgeActionKind.CreateMilestone, Value = content };
        if (step.Kind == "protect")
        {
            var parts = content.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return new ForgeAction { Kind = ForgeActionKind.Protect, Value = parts.FirstOrDefault(), Approvals = parts.Length > 1 && int.TryParse(parts[1], out var n) ? n : 0 };
        }
        string? source = null, target = null;
        if (step.Kind == "pull" && content.Split(' ', 3) is [var from, var into, var rest]) (source, target, content) = (from, into, rest);
        var end = content.IndexOf('\n');
        return new ForgeAction
        {
            Kind = step.Kind == "pull" ? ForgeActionKind.OpenPullRequest : ForgeActionKind.OpenIssue, Source = source, Target = target,
            Title = end < 0 ? content : content[..end], Body = end < 0 ? "" : content[(end + 1)..]
        };
    }

    // La clé publique du poste (~/.ssh/id_ed25519.pub) enregistrée sur les forges qu'il joint, à son nom
    private static bool RegisterKey(Workstation ws)
    {
        var pub = ws.Home + "/.ssh/id_ed25519.pub";
        if (!ws.FileExists(pub)) return false;
        foreach (var forge in ws.Network) forge.AddKey(ws.User, ws.User + "@poste", ws.ReadText(pub).Trim());
        return true;
    }

    // Le serveur déjà accepté : sa clé dans ~/.ssh/known_hosts, comme après un premier « yes »
    private static void Trust(Workstation ws, string host)
    {
        var path = ws.Home + "/.ssh/known_hosts";
        ws.EnsureDirectory(ws.Home + "/.ssh");
        var text = ws.FileExists(path) ? ws.ReadText(path) : "";
        if (KnownHosts.Find(text, host) is null) ws.WriteText(path, text + KnownHosts.Line(host, SshPublicKey.HostKey(host), ws.Random));
    }
}
