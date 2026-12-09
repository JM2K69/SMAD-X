using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SMADX.Models
{
    /// <summary>
    /// Notes du formateur sur une copie, au format .smadx-marks.json, à côté d'elle : les points donnés à la main
    /// aux questions et l'appréciation reprise dans le compte rendu de l'apprenant. La copie, scellée, n'est
    /// jamais modifiée. Les notes sont signées (<see cref="Mac"/>) avec la clé du formateur : sans signature valide,
    /// Studio les ignore.
    /// </summary>
    public sealed class SubmissionMarks
    {
        /// <summary>Version du format écrite par cette version de Studio. v2 : la signature <see cref="Mac"/>.</summary>
        public const int CurrentFormatVersion = 2;

        public string Format { get; set; } = "smadx-marks";
        public int FormatVersion { get; set; } = CurrentFormatVersion;

        /// <summary>Exercice et session de la copie notée : une note ne s'applique pas à une autre copie.</summary>
        public string LabId { get; set; } = string.Empty;
        public Guid SessionId { get; set; }

        /// <summary>Points donnés à la main, par identifiant de question.</summary>
        public Dictionary<string, QuestionMark> Questions { get; set; } = new();

        /// <summary>Appréciation du formateur, reprise dans le compte rendu individuel.</summary>
        public string? Comment { get; set; }

        /// <summary>
        /// Signature : HMAC-SHA256 du fichier sans cette clé, sous forme compacte, avec la clé du formateur
        /// (<see cref="Services.Labs.MarksKey"/>). L'apprenant n'a pas cette clé : il ne peut pas se donner de points.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Mac { get; set; }
    }

    public sealed class QuestionMark
    {
        public double Points { get; set; }

        /// <summary>Réponse notée (<see cref="LabAnswer.Signature"/>) : si l'apprenant rend une autre réponse, la note ne s'applique plus.</summary>
        public string Answer { get; set; } = string.Empty;
    }
}
