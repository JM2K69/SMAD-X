namespace SMADX.Models
{
    /// <summary>
    /// Vérifications des questions permises à l'apprenant en entraînement, communes à SMAD-X et SMAR-X : le réglage
    /// d'un exercice (<c>QuestionChecks</c>) est absent pour <see cref="Default"/>, vaut 0 pour aucune, et
    /// <see cref="Unlimited"/> pour lever la limite. Après la dernière vérification, les réponses sont figées.
    /// </summary>
    public static class LabQuestionChecks
    {
        /// <summary>Nombre de vérifications quand l'exercice n'en dit rien, y compris un exercice d'une version précédente.</summary>
        public const int Default = 2;

        /// <summary>Valeur du réglage qui lève la limite.</summary>
        public const int Unlimited = -1;

        /// <summary>Nombre permis selon le réglage de l'exercice ; null = sans limite.</summary>
        public static int? Limit(int? setting) => (setting ?? Default) is var n && n < 0 ? null : n;

        /// <summary>Le réglage à écrire pour un nombre donné : rien pour le défaut, qui ne s'écrit pas dans le fichier.</summary>
        public static int? Setting(int checks) => checks == Default ? null : checks;
    }
}
