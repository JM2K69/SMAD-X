using System.Collections.Concurrent;

namespace SMAGX.Tests;

/// <summary>
/// Un seul fil pour tout un test, comme celui de l'interface : les rafraîchissements lancés en tâche de fond par la fenêtre
/// passent entre deux « await » du test, jamais pendant qu'il lit une page à moitié relue.
/// </summary>
internal static class UiThread
{
    public static void Run(Func<Task> test)
    {
        var previous = SynchronizationContext.Current;
        var context = new Context();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var task = test();
            task.ContinueWith(_ => context.Post(_ => { }, null), TaskScheduler.Default); // réveille la boucle à la fin
            while (!task.IsCompleted) context.RunNext();
            task.GetAwaiter().GetResult();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private sealed class Context : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public void RunNext()
        {
            var (callback, state) = _queue.Take();
            callback(state);
        }
    }
}
