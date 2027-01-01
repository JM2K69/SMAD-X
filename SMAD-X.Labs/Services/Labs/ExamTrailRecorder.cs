using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Tient la trace d'examen d'une séance de travail (voir <see cref="ExamTrail"/>), commune à SMAD-X, SMAR-X et SMAG-X :
    /// l'ouverture est notée dans le registre du poste, le temps est mesuré aussi par une horloge monotone, et chaque
    /// enregistrement de la copie reprend les séances précédentes, les noms successifs et les autres instances vues.
    /// </summary>
    public sealed class ExamTrailRecorder
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly ExamTrail? _previous;
        private readonly IReadOnlyList<TrailOpening> _openings;
        private readonly InstanceWatch? _watch;
        private readonly List<TrailConnection> _connections = [];
        private List<string>? _savedNames;

        /// <param name="examKey">Clé de l'examen dans le registre du poste : l'outil, l'identifiant et l'empreinte du départ.</param>
        /// <param name="previous">Trace de la copie reprise (null pour une nouvelle session).</param>
        /// <param name="recoveredFrom">Nom de la copie de secours reprise, s'il y en a une.</param>
        public ExamTrailRecorder(string examKey, Guid sessionId, DateTime openedAt, ExamTrail? previous = null, string? recoveredFrom = null,
                                 OpeningsRegistry? registry = null, InstanceWatch? watch = null)
        {
            OpenedAt = openedAt;
            _previous = previous;
            RecoveredFrom = string.IsNullOrWhiteSpace(recoveredFrom) ? null : SafeText.Name(recoveredFrom);
            registry ??= OpeningsRegistry.Default;
            _openings = registry?.Record(examKey, sessionId, openedAt) ?? [];
            _watch = watch ?? InstanceWatch.Current;
        }

        /// <summary>Clé de l'examen dans le registre : outil, identifiant de l'exercice et empreinte de son départ.</summary>
        public static string KeyFor(string tool, string labId, string startFingerprint) => $"{tool}|{labId}|{startFingerprint}";

        /// <summary>
        /// Prépare l'outil au démarrage de l'application : registre des ouvertures dans le profil de l'utilisateur, et
        /// repérage des autres instances.
        /// </summary>
        public static void Configure(string tool)
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            OpeningsRegistry.Default ??= new OpeningsRegistry(Path.Combine(local, tool, "Openings"));
            InstanceWatch.Current ??= new InstanceWatch(tool);
        }

        public DateTime OpenedAt { get; }

        public string? RecoveredFrom { get; }

        /// <summary>Minutes entamées depuis l'ouverture, à l'horloge monotone.</summary>
        public int MonotonicMinutes => (int)Math.Ceiling(_clock.Elapsed.TotalMinutes);

        /// <summary>
        /// Minutes de cette séance : la plus longue des deux mesures, heure du poste et horloge monotone. Reculer
        /// l'horloge du poste ne raccourcit donc plus le temps passé.
        /// </summary>
        public int SittingMinutes(DateTime now) =>
            (int)Math.Ceiling(Math.Max(Math.Max(0, (now - OpenedAt).TotalMinutes), _clock.Elapsed.TotalMinutes));

        /// <summary>SMAG-X : un serveur de forge a été démarré sur ce poste, ou celui d'un camarade rejoint.</summary>
        public void RecordConnection(bool joined, string address, DateTime at) =>
            _connections.Add(new TrailConnection { Joined = joined, Address = address, At = at });

        /// <summary>Trace à sceller dans la copie enregistrée maintenant au nom de <paramref name="student"/>.</summary>
        public ExamTrail Snapshot(string student, DateTime now)
        {
            var sittings = _previous?.Sittings.Where(s => s != null && s.OpenedAt != OpenedAt).ToList() ?? [];
            sittings.Add(new TrailSitting { OpenedAt = OpenedAt, SavedAt = now, MonotonicMinutes = MonotonicMinutes, RecoveredFrom = RecoveredFrom });

            // Après un enregistrement, ses noms (ceux de la copie reprise, puis ceux de la séance) ; sinon ceux de la copie reprise
            var names = _savedNames is { } saved ? [.. saved] : _previous?.Names.Where(n => !string.IsNullOrWhiteSpace(n)).ToList() ?? [];
            if (_savedNames == null && RecoveredFrom is { } recovered && (names.Count == 0 || names[^1] != recovered)) names.Add(recovered);
            var name = SafeText.Name(student);
            if (!string.IsNullOrWhiteSpace(name) && (names.Count == 0 || names[^1] != name)) names.Add(name);

            var openings = (_previous?.Openings ?? []).Where(o => o != null).Concat(_openings)
                .GroupBy(o => (o.SessionId, o.OpenedAt)).Select(g => g.First()).OrderBy(o => o.OpenedAt).TakeLast(OpeningsRegistry.MaxEntries).ToList();

            _watch?.ProbeNow();
            var seen = (_previous?.OtherInstances ?? []).Where(s => s != null).Concat(_watch?.SeenSince(OpenedAt) ?? [])
                .GroupBy(s => s.Tool).Select(g => g.OrderBy(s => s.At).First()).OrderBy(s => s.At).ToList();

            var connections = (_previous?.Connections ?? []).Where(c => c != null).Concat(_connections)
                .GroupBy(c => (c.Joined, c.Address)).Select(g => g.OrderBy(c => c.At).First()).OrderBy(c => c.At).ToList();

            return new ExamTrail
            {
                Sittings = sittings, Openings = openings, Names = names, OtherInstances = seen,
                Connections = connections.Count > 0 ? connections : null
            };
        }

        /// <summary>
        /// La copie vient d'être enregistrée avec cette trace : ses noms restent pour les enregistrements suivants de la
        /// séance (enregistrée au nom de A, puis de B, la copie le dit). Les copies de secours ne passent pas par ici : un
        /// nom en cours de saisie n'est pas retenu.
        /// </summary>
        public void RecordSaved(ExamTrail? trail)
        {
            if (trail != null) _savedNames = trail.Names.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        }
    }
}
