using System;

namespace SMADX.Models
{
    /// <summary>
    /// Trace d'une copie reprise alors que son sceau n'était pas valide : retouchée hors du simulateur (dans un éditeur de
    /// texte), ou sans sceau. Le simulateur la reprend en entraînement mais garde cette trace dans la copie, d'un
    /// enregistrement à l'autre ; le sceau la couvre, et Studio la signale.
    /// </summary>
    public sealed class AlteredResume
    {
        /// <summary>Date de la reprise.</summary>
        public DateTime At { get; set; }

        /// <summary>État du sceau de la copie reprise : rompu ou absent.</summary>
        public SubmissionSeal Seal { get; set; }
    }
}
