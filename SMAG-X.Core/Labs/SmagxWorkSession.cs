using SMADX.Services.Labs;
using SMAGX.Machine;

namespace SMAGX.Labs;

/// <summary>Un poste de la copie, par son rôle, et sa marque de session.</summary>
public sealed record StationMark(string Role, SessionMark Mark);

/// <summary>
/// La marque de la session de travail sur les postes d'un scénario SMAG-X, comme les identifiants des objets dans
/// SMAD-X (<see cref="WorkSession"/>) et les SID des serveurs dans SMAR-X. Au lancement du scénario, chaque poste reçoit
/// son identifiant de machine (/etc/machine-id), dérivé de la session et de son rôle ; il part dans la copie. Studio
/// refait la dérivation pour repérer des postes venus d'une autre session.
/// </summary>
public static class SmagxWorkSession
{
    /// <summary>Identifiant de machine du poste d'un rôle (« moi », « alice ») dans une session.</summary>
    public static string MachineId(Guid sessionId, string role) => WorkSession.MachineId(sessionId, "smagx/station/" + role);

    /// <summary>Marque les postes d'une session, par rôle.</summary>
    public static void Mark(IReadOnlyDictionary<string, Workstation> stations, Guid sessionId)
    {
        foreach (var (role, station) in stations) station.MachineId = MachineId(sessionId, role);
    }

    /// <summary>
    /// La marque de chaque poste de la copie, au regard d'une session : celle de la copie, pour la vérifier, ou celle
    /// d'une autre copie, pour trouver d'où viennent des postes étrangers.
    /// </summary>
    public static IReadOnlyList<StationMark> Marks(SmagxWork work, Guid sessionId) =>
        (work.Stations ?? []).Where(s => s != null)
            .Select(s => new StationMark(s.Role ?? "", s.MachineId is not { } id ? SessionMark.Missing
                : string.Equals(id, MachineId(sessionId, s.Role ?? ""), StringComparison.Ordinal) ? SessionMark.Own : SessionMark.Foreign))
            .ToList();
}
