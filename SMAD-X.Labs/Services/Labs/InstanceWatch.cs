using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SMADX.Models;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Repère les autres instances de SMAD-X, SMAR-X et SMAG-X ouvertes sur le poste, pour la trace d'examen : un second
    /// SMAD-X en mode libre donne l'audit et les chemins d'attaque que l'examen a fermés, un second SMAG-X permet de
    /// répéter le scénario. Chaque instance tient un mutex nommé (une « place ») tant qu'elle est ouverte, quel que soit
    /// le nom de son exécutable ; un fil de fond regarde les places des autres toutes les 30 secondes. Rien n'est bloqué.
    /// </summary>
    public sealed class InstanceWatch : IDisposable
    {
        public static readonly IReadOnlyList<string> Tools = ["SMAD-X", "SMAR-X", "SMAG-X"];

        /// <summary>Places par outil : au-delà, une instance de plus n'est pas vue.</summary>
        public const int Slots = 16;

        private const int MaxSightings = 4000;

        private readonly string _tool;
        private readonly string _prefix;
        private readonly TimeSpan _interval;
        private readonly ManualResetEventSlim _stop = new(false);
        private readonly ManualResetEventSlim _ready = new(false);
        private readonly Thread _thread;
        private readonly List<(string Tool, DateTime At)> _sightings = [];
        private readonly Func<DateTime> _clock;
        private int _ownSlot = -1;

        /// <param name="prefix">Préfixe des noms de mutex (les tests en prennent un à eux, pour ne pas voir les vraies instances).</param>
        public InstanceWatch(string tool, TimeSpan? interval = null, string prefix = "SMA-X.instance", Func<DateTime>? clock = null)
        {
            _tool = tool;
            _prefix = prefix;
            _interval = interval ?? TimeSpan.FromSeconds(30);
            _clock = clock ?? (() => DateTime.Now);
            _thread = new Thread(Run) { IsBackground = true, Name = "SMA-X, autres instances" };
            _thread.Start();
            _ready.Wait(TimeSpan.FromSeconds(5));
        }

        /// <summary>L'instance de l'outil en cours, lancée au démarrage de l'application ; null dans les tests.</summary>
        public static InstanceWatch? Current { get; set; }

        /// <summary>Place tenue par cette instance (-1 si toutes étaient prises).</summary>
        public int OwnSlot => _ownSlot;

        /// <summary>Pour chaque outil vu ouvert depuis <paramref name="from"/>, la première fois qu'il l'a été.</summary>
        public IReadOnlyList<TrailSighting> SeenSince(DateTime from)
        {
            lock (_sightings)
                return _sightings.Where(s => s.At >= from).GroupBy(s => s.Tool)
                    .Select(g => new TrailSighting { Tool = g.Key, At = g.Min(s => s.At) })
                    .OrderBy(s => s.At).ToList();
        }

        /// <summary>Regarde tout de suite les autres places (sans attendre le prochain tour).</summary>
        public void ProbeNow()
        {
            // Le fil de fond tient la place de cette instance ; les autres places se testent depuis n'importe quel fil
            var at = _clock();
            foreach (var tool in Tools)
                for (var slot = 0; slot < Slots; slot++)
                    if (!(tool == _tool && slot == _ownSlot) && IsHeld(Name(tool, slot)))
                    {
                        lock (_sightings)
                        {
                            _sightings.Add((tool, at));
                            if (_sightings.Count > MaxSightings) _sightings.RemoveRange(0, _sightings.Count - MaxSightings);
                        }
                        break;
                    }
        }

        private string Name(string tool, int slot) => $"{_prefix}.{tool}.{slot}";

        private void Run()
        {
            Mutex? own = null;
            try
            {
                for (var slot = 0; slot < Slots && own is null; slot++)
                {
                    var mutex = new Mutex(false, Name(_tool, slot));
                    try
                    {
                        if (mutex.WaitOne(0)) { own = mutex; _ownSlot = slot; }
                    }
                    catch (AbandonedMutexException) { own = mutex; _ownSlot = slot; } // l'instance qui la tenait s'est arrêtée
                    if (own is null) mutex.Dispose();
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or PlatformNotSupportedException or System.IO.IOException)
            {
                // Mutex nommés indisponibles : rien n'est repéré
            }
            finally { _ready.Set(); }

            do
            {
                try { ProbeNow(); }
                catch (Exception e) when (e is UnauthorizedAccessException or PlatformNotSupportedException or System.IO.IOException) { }
            }
            while (!_stop.Wait(_interval));

            if (own is not null)
            {
                try { own.ReleaseMutex(); } catch (ApplicationException) { }
                own.Dispose();
            }
        }

        /// <summary>Une place est tenue si son mutex existe et qu'on ne peut pas le prendre.</summary>
        private static bool IsHeld(string name)
        {
            if (!Mutex.TryOpenExisting(name, out var mutex)) return false;
            using (mutex)
            {
                try
                {
                    if (!mutex.WaitOne(0)) return true;
                }
                catch (AbandonedMutexException) { } // tenue par une instance arrêtée : libre
                mutex.ReleaseMutex();
                return false;
            }
        }

        public void Dispose()
        {
            _stop.Set();
            _thread.Join(TimeSpan.FromSeconds(5));
            _stop.Dispose();
            _ready.Dispose();
        }
    }
}
