using System;
using SMADX.Models;
using SMADX.Services.Labs;
using SMARX.Models;

namespace SMARX.Services.Labs
{
    /// <summary>
    /// Les notes du formateur sur une copie SMAR-X (.smarx-marks.json, à côté d'elle) : les points donnés à la main aux
    /// questions et l'appréciation reprise dans le compte rendu. Le même modèle que SMAD-X, signé de la même façon
    /// (<see cref="MarksKey"/>) ; la copie, scellée, n'est jamais modifiée.
    /// </summary>
    public static class SmarxMarksService
    {
        public const string FileExtension = ".smarx-marks.json";
        public const string Format = "smarx-marks";

        /// <summary>« X.smarx-submission.json » → « X.smarx-marks.json ».</summary>
        public static string MarksPath(string submissionPath) =>
            (submissionPath.EndsWith(SmarxSubmission.FileExtension, StringComparison.OrdinalIgnoreCase)
                ? submissionPath[..^SmarxSubmission.FileExtension.Length]
                : submissionPath) + FileExtension;

        /// <summary>Notes de la copie : signées, non signées (ignorées), ou aucune (absentes, illisibles, d'une autre copie).</summary>
        public static MarksRead Load(string submissionPath, SmarxSubmission submission, MarksKey key) =>
            SignedMarks.Load(MarksPath(submissionPath), Format, submission.LabId, submission.SessionId, SmarxDocument.SerializerOptions, key);

        public static void Save(SubmissionMarks marks, string submissionPath, MarksKey key)
        {
            marks.Format = Format;
            SignedMarks.Save(marks, MarksPath(submissionPath), SmarxDocument.SerializerOptions, key);
        }
    }
}
