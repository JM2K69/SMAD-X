using System;
using System.Security.Cryptography;
using System.Text;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// La marque de session d'une machine d'une copie (serveur SMAR-X, poste SMAG-X) : absente (copie d'une version
    /// antérieure), celle de la session de la copie, celle d'une autre session, ou incomplète (un identifiant retiré :
    /// la copie a été retouchée).
    /// </summary>
    public enum SessionMark { Missing, Own, Foreign, Partial }

    /// <summary>
    /// Session de travail d'un apprenant : chaque session a son identifiant, tiré au hasard, dont sont dérivés
    /// les identifiants des objets de sa copie de travail. Le travail est ainsi marqué dès le départ, ce qui
    /// repère à la correction une copie recopiée ou venue d'une autre session.
    /// </summary>
    public static class WorkSession
    {
        /// <summary>Identifiant d'un objet du départ de l'exercice dans la copie de travail d'une session.</summary>
        public static Guid ObjectId(Guid sessionId, Guid startId)
        {
            var bytes = SHA256.HashData([.. sessionId.ToByteArray(), .. startId.ToByteArray()])[..16];
            bytes[7] = (byte)((bytes[7] & 0x0F) | 0x50); // version 5 (identifiant dérivé)
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // variante RFC 4122
            return new Guid(bytes);
        }

        /// <summary>
        /// 32 octets dérivés de la session pour un usage (« smarx/windows/SRV-FIC ») : le SID d'un serveur SMAR-X,
        /// l'identifiant de machine d'un poste SMAG-X. Deux usages différents donnent des octets sans rapport.
        /// </summary>
        public static byte[] Derive(Guid sessionId, string purpose) =>
            SHA256.HashData([.. sessionId.ToByteArray(), .. Encoding.UTF8.GetBytes(purpose)]);

        /// <summary>
        /// L'identifiant de machine d'un système Linux (/etc/machine-id) dérivé de la session : 32 chiffres hexadécimaux
        /// en minuscules, avec les bits de version 4 et de variante que systemd pose sur celui qu'il tire au hasard.
        /// </summary>
        public static string MachineId(Guid sessionId, string purpose)
        {
            var bytes = Derive(sessionId, purpose)[..16];
            bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
            return Convert.ToHexStringLower(bytes);
        }
    }
}
