using System.Diagnostics;

namespace IndexedStore.Plc;

/// <summary>
/// A PLC-style cyclic execution engine for a state value of type <typeparamref name="TState"/>.
/// </summary>
/// <remarks>
/// <para>
/// Implements the "Input Image" pattern from industrial control:
/// <list type="number">
///   <item><description>Snapshot the live state atomically.</description></item>
///   <item><description>Run pure update logic against the frozen snapshot.</description></item>
///   <item><description>Commit the result back atomically.</description></item>
///   <item><description>Sleep for the remainder of the cycle time.</description></item>
/// </list>
/// </para>
/// <para>
/// Because update logic runs against a frozen copy, background threads can <see cref="Publish"/>
/// new state at any time without data races. The engine will pick up the latest published state
/// at the <em>start</em> of the next cycle — never mid-cycle.
/// </para>
/// <para>
/// For unit testing, call <see cref="Step"/> directly. It is a pure function and does not require
/// a running loop, threads, or timers.
/// </para>
/// </remarks>
/// <typeparam name="TState">
/// A value type (struct) representing the complete machine state. Using a struct ensures
/// that the snapshot copy is a cheap, allocation-free blit.
/// </typeparam>
public sealed class PlcEngine<TState> where TState : struct
{
    private readonly Func<TState, double, TState> _updateFn;
    private TState _liveState;
    private readonly object _lock = new();

    /// <summary>Number of full cycles executed since the engine started.</summary>
    public int CycleCount { get; private set; }

    /// <summary>Initialises the engine with <paramref name="initialState"/> and the update function.</summary>
    /// <param name="initialState">Starting state.</param>
    /// <param name="updateFn">
    /// Pure function: given the current state snapshot and elapsed seconds, returns the next state.
    /// Must not perform I/O, block, or mutate shared data.
    /// </param>
    public PlcEngine(TState initialState, Func<TState, double, TState> updateFn)
    {
        ArgumentNullException.ThrowIfNull(updateFn);
        _liveState = initialState;
        _updateFn = updateFn;
        CycleCount = 0;
    }

    /// <summary>
    /// Atomically reads the current live state. Safe to call from any thread.
    /// </summary>
    public TState Snapshot
    {
        get { lock (_lock) return _liveState; }
    }

    /// <summary>
    /// Atomically publishes a new state. Intended for background loader threads that
    /// update the state (e.g. after loading new data from a database).
    /// </summary>
    public void Publish(TState state)
    {
        lock (_lock) _liveState = state;
    }

    /// <summary>
    /// Runs the update function once against <paramref name="state"/> — no loop, no threads.
    /// </summary>
    /// <remarks>
    /// Use this in unit tests to drive the engine deterministically:
    /// <code>
    /// var next = engine.Step(currentState, deltaTime: 1.0);
    /// </code>
    /// </remarks>
    public TState Step(TState state, double deltaTime) => _updateFn(state, deltaTime);

    /// <summary>
    /// Runs the cyclic loop until <paramref name="ct"/> is cancelled.
    /// </summary>
    /// <param name="cycleMs">Target cycle time in milliseconds (default: 10 ms).</param>
    /// <param name="ct">Cancellation token to stop the loop.</param>
    public async Task RunAsync(int cycleMs = 10, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        while (!ct.IsCancellationRequested)
        {
            var elapsed = sw.Elapsed.TotalSeconds;
            sw.Restart();

            // 1. Snapshot (atomic read)
            TState snapshot;
            lock (_lock) snapshot = _liveState;

            // 2. Evaluate (pure — no locks held)
            var next = _updateFn(snapshot, elapsed);

            // 3. Commit (atomic write)
            lock (_lock) _liveState = next;

            CycleCount++;

            // 4. Sleep for the remainder of the cycle
            var remaining = cycleMs - (int)sw.Elapsed.TotalMilliseconds;
            if (remaining > 0)
                await Task.Delay(remaining, ct).ConfigureAwait(false);
        }
    }
}
