using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Un exercice en cours : le domaine de départ est préparé une fois, à la date du début, et sert de
    /// référence à la vérification, à « Recommencer » et à la correction de la copie dans Studio.
    /// Chaque session a son identifiant, tiré au hasard : les identifiants internes des objets du domaine
    /// de travail en sont dérivés, ce qui marque le travail de l'apprenant dès le départ (voir
    /// <see cref="SubmissionGrader"/>, qui repère ainsi une copie recopiée ou un domaine venu d'ailleurs).
    /// </summary>
    public sealed class LabSession
    {
        private static readonly LabService Labs = new();

        private LabSession(LabDefinition lab, DateTime startedOn, Guid sessionId, DateTime openedAt, int elapsedBefore)
        {
            Lab = lab;
            StartedOn = startedOn.Date;
            SessionId = sessionId;
            Start = Labs.PrepareStart(lab, StartedOn);
            OpenedAt = openedAt;
            ElapsedBefore = elapsedBefore;
        }

        /// <summary>Ouverture de cette séance de travail : le temps passé se compte à partir d'elle.</summary>
        public DateTime OpenedAt { get; }

        /// <summary>Minutes déjà passées lors des séances précédentes (copie reprise).</summary>
        public int ElapsedBefore { get; }

        /// <summary>
        /// Temps passé sur l'exercice, en minutes entamées, séances reprises comprises. En examen, la séance en cours
        /// compte aussi à l'horloge monotone : reculer l'heure du poste ne la raccourcit pas.
        /// </summary>
        public int ElapsedMinutes(DateTime now) =>
            ElapsedBefore + (Trail?.SittingMinutes(now) ?? (int)Math.Ceiling(Math.Max(0, (now - OpenedAt).TotalMinutes)));

        /// <summary>Trace d'examen de cette séance ; null en entraînement.</summary>
        public ExamTrailRecorder? Trail { get; private init; }

        /// <summary>Clé d'un examen SMAD-X dans le registre des ouvertures du poste.</summary>
        public static string ExamKey(LabDefinition lab) => ExamTrailRecorder.KeyFor("SMAD-X", lab.Id, LabSubmissionService.StartFingerprint(lab));

        public LabDefinition Lab { get; }

        /// <summary>Date de préparation du domaine de départ.</summary>
        public DateTime StartedOn { get; }

        /// <summary>Identifiant de la session ; Guid.Empty pour une copie faite avant les sessions.</summary>
        public Guid SessionId { get; }

        /// <summary>Domaine de départ préparé, référence de la comparaison « non modifié » (identifiants de l'exercice).</summary>
        public ADRootDocument Start { get; }

        public static LabSession Begin(LabDefinition lab, DateTime now, Guid? sessionId = null)
        {
            var id = sessionId ?? Guid.NewGuid();
            return new(lab, now, id, now, 0) { Trail = lab.Exam ? new ExamTrailRecorder(ExamKey(lab), id, now) : null };
        }

        /// <summary>
        /// Reprises de la copie alors que son sceau était rompu ou absent : elles passent dans chaque copie enregistrée
        /// ensuite (voir <see cref="LabSubmission.AlteredResumes"/>).
        /// </summary>
        public IReadOnlyList<AlteredResume> AlteredResumes { get; private init; } = [];

        /// <summary>
        /// Reprend une copie enregistrée : même exercice, même date de départ, même session ; le temps passé continue.
        /// Une copie au sceau rompu ou absent (retouchée hors de SMAD-X) laisse une trace dans les copies suivantes.
        /// </summary>
        /// <param name="recoveredFrom">Nom de la copie de secours reprise (SMAD-X s'était fermé sans enregistrer), sinon null.</param>
        public static LabSession Resume(LabSubmission submission, DateTime? now = null, string? recoveredFrom = null)
        {
            var at = now ?? DateTime.Now;
            var altered = submission.AlteredResumes?.Where(a => a != null).ToList() ?? [];
            if (submission.SealCheck != SubmissionSeal.Valid)
                altered.Add(new AlteredResume { At = at, Seal = submission.SealCheck });
            var trail = submission.Lab.Exam
                ? new ExamTrailRecorder(ExamKey(submission.Lab), submission.SessionId, at, submission.Trail, recoveredFrom)
                : null;
            return new(submission.Lab, submission.StartedOn, submission.SessionId, at, submission.ElapsedMinutes ?? 0) { AlteredResumes = altered, Trail = trail };
        }

        /// <summary>
        /// Nouvelle copie de travail du domaine de départ, aux mêmes dates que la référence et aux identifiants
        /// de la session : « Recommencer » redonne exactement le même domaine.
        /// </summary>
        public ADRootDocument NewWorkingCopy()
        {
            var working = Labs.PrepareStart(Lab, StartedOn);
            if (SessionId != Guid.Empty)
                foreach (var obj in Flatten(working.Domain))
                    obj.Id = WorkSession.ObjectId(SessionId, obj.Id);
            return working;
        }

        public LabSubmission ToSubmission(string student, ADRootDocument work, IEnumerable<string> hintsUsed, DateTime now,
                                          IReadOnlyDictionary<string, LabAnswer>? answers = null, string? studentId = null,
                                          int questionChecksUsed = 0) => new()
        {
            Student = SafeText.Name(student),
            StudentId = string.IsNullOrWhiteSpace(studentId) ? null : SafeText.Name(studentId),
            LabId = Lab.Id,
            SessionId = SessionId,
            StartedOn = StartedOn,
            AlteredResumes = AlteredResumes.Count > 0 ? [.. AlteredResumes] : null,
            Trail = Trail?.Snapshot(student, now),
            SavedAt = now,
            ElapsedMinutes = ElapsedMinutes(now),
            EngineVersion = EngineInfo.Version,
            RulesVersion = EngineInfo.RulesVersion,
            HintsUsed = hintsUsed.Distinct().ToList(),
            Answers = (answers ?? new Dictionary<string, LabAnswer>()).Where(a => !a.Value.IsEmpty).ToDictionary(a => a.Key, a => a.Value),
            QuestionChecksUsed = Math.Max(0, questionChecksUsed),
            Lab = Lab,
            Work = work
        };

        private static IEnumerable<ADObject> Flatten(ADObject root) => new[] { root }.Concat(root.Children.SelectMany(Flatten));
    }
}
