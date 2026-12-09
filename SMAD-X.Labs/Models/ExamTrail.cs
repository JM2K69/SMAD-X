using System;
using System.Collections.Generic;

namespace SMADX.Models
{
    /// <summary>
    /// Trace d'une copie d'examen, scellée avec elle, commune à SMAD-X, SMAR-X et SMAG-X. Elle aide le formateur à
    /// repérer une copie préparée ailleurs, recommencée, passée d'un apprenant à l'autre ou faite avec un autre outil
    /// ouvert à côté. Rien n'est bloquant : Studio en tire des remarques. Absente hors examen et dans les copies plus
    /// anciennes.
    /// </summary>
    public sealed class ExamTrail
    {
        /// <summary>Séances de travail de cette copie, la dernière comprise.</summary>
        public List<TrailSitting> Sittings { get; set; } = [];

        /// <summary>
        /// Ouvertures de cet exercice sur ce poste, d'après le registre local de l'outil : sessions abandonnées et copies
        /// d'autres apprenants comprises.
        /// </summary>
        public List<TrailOpening> Openings { get; set; } = [];

        /// <summary>Noms successifs de l'apprenant dans cette session, le premier d'abord.</summary>
        public List<string> Names { get; set; } = [];

        /// <summary>Autres instances de SMAD-X, SMAR-X ou SMAG-X vues ouvertes pendant le travail.</summary>
        public List<TrailSighting> OtherInstances { get; set; } = [];
    }

    /// <summary>Une séance : ouverture et dernier enregistrement à l'heure du poste, durée à l'horloge monotone.</summary>
    public sealed class TrailSitting
    {
        public DateTime OpenedAt { get; set; }

        public DateTime SavedAt { get; set; }

        /// <summary>Minutes entamées, mesurées par une horloge que le réglage de l'heure du poste ne change pas.</summary>
        public int MonotonicMinutes { get; set; }

        /// <summary>Reprise d'une copie de secours écrite au nom de cet apprenant (null sinon).</summary>
        public string? RecoveredFrom { get; set; }
    }

    /// <summary>Une ouverture de l'exercice sur le poste.</summary>
    public sealed class TrailOpening
    {
        public Guid SessionId { get; set; }

        public DateTime OpenedAt { get; set; }
    }

    /// <summary>Une autre instance vue ouverte, la première fois.</summary>
    public sealed class TrailSighting
    {
        /// <summary>« SMAD-X », « SMAR-X » ou « SMAG-X ».</summary>
        public string Tool { get; set; } = string.Empty;

        public DateTime At { get; set; }
    }
}
