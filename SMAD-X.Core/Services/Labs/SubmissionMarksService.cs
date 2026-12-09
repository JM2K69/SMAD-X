using System;
using SMADX.Models;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Lecture et écriture des notes du formateur (.smadx-marks.json), rangées à côté de chaque copie et signées avec la
    /// clé du formateur (<see cref="MarksKey"/>) : des notes sans signature valide ne comptent pas.
    /// </summary>
    public static class SubmissionMarksService
    {
        public const string FileExtension = ".smadx-marks.json";
        public const string Format = "smadx-marks";

        /// <summary>« X.smadx-submission.json » → « X.smadx-marks.json ».</summary>
        public static string MarksPath(string submissionPath) =>
            (submissionPath.EndsWith(LabSubmissionService.FileExtension, StringComparison.OrdinalIgnoreCase)
                ? submissionPath[..^LabSubmissionService.FileExtension.Length]
                : submissionPath) + FileExtension;

        /// <summary>Notes de la copie : signées, non signées (ignorées), ou aucune (absentes, illisibles, d'une autre copie).</summary>
        public static MarksRead Load(string submissionPath, LabSubmission submission, MarksKey key) =>
            SignedMarks.Load(MarksPath(submissionPath), Format, submission.LabId, submission.SessionId, ADDataService.SerializerOptions, key);

        public static void Save(SubmissionMarks marks, string submissionPath, MarksKey key)
        {
            marks.Format = Format;
            SignedMarks.Save(marks, MarksPath(submissionPath), ADDataService.SerializerOptions, key);
        }
    }
}
