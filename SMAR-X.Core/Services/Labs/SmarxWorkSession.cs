using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Services.Labs;
using SMARX.Models;

namespace SMARX.Services.Labs
{
    /// <summary>Un serveur de la copie, par son nom, et sa marque de session.</summary>
    public sealed record ServerMark(string Server, SessionMark Mark);

    /// <summary>
    /// La marque de la session de travail sur les serveurs d'un exercice SMAR-X, comme les identifiants des objets dans
    /// SMAD-X (<see cref="WorkSession"/>). À l'ouverture de l'exercice, chaque serveur Windows reçoit un SID de machine
    /// et, s'il est membre d'un domaine, un SID de domaine ; chaque serveur Linux, un identifiant de machine
    /// (/etc/machine-id). Un vrai serveur a les siens, uniques : ici, ils sont dérivés de la session, ce qui marque le
    /// travail dès le départ. Studio refait la dérivation pour repérer des serveurs venus d'une autre session.
    /// </summary>
    public static class SmarxWorkSession
    {
        /// <summary>SID de machine d'un serveur Windows : S-1-5-21 suivi de trois nombres de 32 bits, comme Windows le tire.</summary>
        public static string MachineSid(Guid sessionId, string server) => Sid(sessionId, "smarx/windows/" + server.ToUpperInvariant());

        /// <summary>SID d'un domaine (son nom NetBIOS, « CORP ») : le même pour tous les serveurs de la session qui en sont membres.</summary>
        public static string DomainSid(Guid sessionId, string domain) => Sid(sessionId, "smarx/domain/" + domain.ToUpperInvariant());

        /// <summary>Identifiant de machine d'un serveur Linux, celui de /etc/machine-id.</summary>
        public static string MachineId(Guid sessionId, string server) => WorkSession.MachineId(sessionId, "smarx/linux/" + server);

        private static string Sid(Guid sessionId, string purpose)
        {
            var bytes = WorkSession.Derive(sessionId, purpose);
            return $"S-1-5-21-{BitConverter.ToUInt32(bytes, 0)}-{BitConverter.ToUInt32(bytes, 4)}-{BitConverter.ToUInt32(bytes, 8)}";
        }

        /// <summary>Marque les serveurs de travail d'une session (les SID et identifiants déjà présents sont remplacés).</summary>
        public static void Mark(SmarxDocument work, Guid sessionId)
        {
            foreach (var host in work.Windows)
            {
                host.MachineSid = MachineSid(sessionId, host.Name);
                host.DomainSid = host.Domain is { } domain ? DomainSid(sessionId, domain) : null;
            }
            foreach (var host in work.Linux)
                host.MachineId = MachineId(sessionId, host.Name);
        }

        /// <summary>
        /// La marque de chaque serveur de la copie, au regard d'une session : celle de la copie, pour la vérifier, ou
        /// celle d'une autre copie, pour trouver d'où viennent des serveurs étrangers.
        /// </summary>
        public static IReadOnlyList<ServerMark> Marks(SmarxDocument work, Guid sessionId)
        {
            var marks = new List<ServerMark>();
            foreach (var host in (work.Windows ?? []).Where(h => h != null))
            {
                // Le SID de machine, et celui du domaine pour un serveur membre
                var parts = new List<(string? Found, string Expected)> { (host.MachineSid, MachineSid(sessionId, host.Name ?? "")) };
                if (host.Domain != null) parts.Add((host.DomainSid, DomainSid(sessionId, host.Domain)));
                marks.Add(new(host.Name ?? "", Read(parts)));
            }
            foreach (var host in (work.Linux ?? []).Where(h => h != null))
                marks.Add(new(host.Name ?? "", Read([(host.MachineId, MachineId(sessionId, host.Name ?? ""))])));
            return marks;

            static SessionMark Read(IReadOnlyList<(string? Found, string Expected)> parts) =>
                parts.All(p => p.Found == null) ? SessionMark.Missing
                : parts.Any(p => p.Found == null) ? SessionMark.Partial
                : parts.All(p => string.Equals(p.Found, p.Expected, StringComparison.Ordinal)) ? SessionMark.Own
                : SessionMark.Foreign;
        }

        /// <summary>Les serveurs de la copie viennent tous de cette session (et au moins un porte une marque).</summary>
        public static bool FromSession(SmarxDocument work, Guid sessionId) =>
            Marks(work, sessionId) is { Count: > 0 } marks && marks.All(m => m.Mark == SessionMark.Own);
    }
}
