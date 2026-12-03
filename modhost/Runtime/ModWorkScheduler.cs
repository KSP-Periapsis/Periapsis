// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Threading;
using System.Threading.Tasks;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2008: one mod's task scheduler during the load barrier. Tasks a mod's load code starts with the default options (<c>TaskFactory.StartNew</c>
/// without a scheduler) take <see cref="TaskScheduler.Current"/> as their scheduler, which is this one while the mod's code runs; they run on the thread
/// pool and are counted in <see cref="Outstanding"/> until they finish. <c>Task.Run</c> uses the default scheduler and is not counted.
/// </summary>
public sealed class ModWorkScheduler : TaskScheduler
{
    /// <summary>PERIAPSIS_MOD_TASK_DELAY_MS: a test-only delay (milliseconds) before each queued task runs; 0 (the default) when unset.</summary>
    public const string TaskDelayVariable = "PERIAPSIS_MOD_TASK_DELAY_MS";

    private int _outstanding;

    public ModWorkScheduler(string mod)
    {
        Mod = mod;
        TaskDelayMs = int.TryParse(System.Environment.GetEnvironmentVariable(TaskDelayVariable), out var ms) && ms > 0 ? ms : 0;
    }

    /// <summary>The folder of the mod this scheduler belongs to.</summary>
    public string Mod { get; }

    /// <summary>Milliseconds slept before each queued task runs (the test knob; see <see cref="TaskDelayVariable"/>).</summary>
    public int TaskDelayMs { get; set; }

    /// <summary>Tasks queued to this scheduler that have not finished.</summary>
    public int Outstanding => Volatile.Read(ref _outstanding);

    protected override void QueueTask(Task task)
    {
        Interlocked.Increment(ref _outstanding);
        ThreadPool.UnsafeQueueUserWorkItem<(ModWorkScheduler Scheduler, Task Work)>(static state =>
        {
            var (scheduler, work) = state;
            try
            {
                if (scheduler.TaskDelayMs > 0)
                    Thread.Sleep(scheduler.TaskDelayMs);
                scheduler.TryExecuteTask(work);
            }
            finally
            {
                Interlocked.Decrement(ref scheduler._outstanding);
            }
        }, (this, task), preferLocal: false);
    }

    // A task that was never queued (a RunSynchronously under this scheduler) runs inline on the caller; a queued one only on the pool.
    protected override bool TryExecuteTaskInline(Task task, bool previouslyQueued) => !previouslyQueued && TryExecuteTask(task);

    protected override IEnumerable<Task> GetScheduledTasks() => Array.Empty<Task>();
}
