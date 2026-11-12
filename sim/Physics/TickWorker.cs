// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 1618: one piece of work a physics tick hands to a worker thread and joins at a fixed point of the same tick (the stress pass; the threaded fuel drain of the
/// backlog can use it too). Started with <see cref="Start"/> after the tick's inputs are copied into a snapshot the work alone reads, joined with <see cref="Join"/>
/// before the tick applies what the work decided, so the result does not depend on the threads. When no pool thread has picked the work up by the join (a busy
/// pool), the joining thread runs it itself, so a join never waits on the pool. Runs inline instead when <see cref="Threaded"/> is false
/// (<c>PERIAPSIS_STRESS_THREAD=0</c>). Reuses itself: no allocation per start (the thread pool takes the object as its own work item).
/// </summary>
public sealed class TickWorker : System.Threading.IThreadPoolWorkItem
{
    private const int Idle = 0, Queued = 1, Taken = 2;

    private readonly System.Action _work;
    private readonly System.Threading.ManualResetEventSlim _done = new(true, spinCount: 2000);
    private System.Exception? _error;
    private bool _started;
    private int _state;

    /// <summary>A worker that runs <paramref name="work"/> (a method of the owner, bound once).</summary>
    public TickWorker(System.Action work, bool threaded)
    {
        _work = work;
        Threaded = threaded;
    }

    /// <summary>False runs the work inline in <see cref="Start"/>.</summary>
    public bool Threaded { get; set; }

    /// <summary>True between <see cref="Start"/> and <see cref="Join"/>.</summary>
    public bool Running => _started;

    /// <summary>True when the environment asks for the threaded path (anything but <c>PERIAPSIS_STRESS_THREAD=0</c>).</summary>
    public static bool ThreadedByEnvironment() =>
        System.Environment.GetEnvironmentVariable("PERIAPSIS_STRESS_THREAD") is not "0";

    /// <summary>Starts the work (joins an earlier one first).</summary>
    public void Start()
    {
        Join();
        _started = true;
        _error = null;
        _done.Reset();
        System.Threading.Volatile.Write(ref _state, Queued);
        if (!Threaded)
        {
            RunIfQueued();
            return;
        }
        System.Threading.ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
    }

    /// <summary>Waits for the work started last (nothing when none is running), running it here if no thread has taken it, and rethrows what it threw.</summary>
    public void Join()
    {
        if (!_started)
            return;
        RunIfQueued();
        _done.Wait();
        _started = false;
        if (_error is { } error)
        {
            _error = null;
            throw new System.InvalidOperationException("tick worker failed", error);
        }
    }

    /// <inheritdoc />
    public void Execute() => RunIfQueued();

    private void RunIfQueued()
    {
        // Whoever moves the state from queued to running does the work; the other caller finds it taken.
        if (System.Threading.Interlocked.CompareExchange(ref _state, Taken, Queued) != Queued)
            return;
        try
        {
            _work();
        }
        catch (System.Exception e)
        {
            _error = e;
        }
        finally
        {
            System.Threading.Volatile.Write(ref _state, Idle);
            _done.Set();
        }
    }
}
