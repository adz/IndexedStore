using IndexedStore.Plc;
using Xunit;

namespace IndexedStore.Tests.Plc;

// A simple state struct for testing
public struct CounterState
{
    public int Value;
    public double Elapsed;

    public override readonly string ToString() => $"Value={Value}, Elapsed={Elapsed:F3}";
}

public class PlcEngineTests
{
    // ── construction ──────────────────────────────────────────────────────────

    [Fact]
    public void NewEngine_SnapshotIsInitialState()
    {
        var initial = new CounterState { Value = 42, Elapsed = 0 };
        var engine = new PlcEngine<CounterState>(initial, (s, _) => s);
        Assert.Equal(42, engine.Snapshot.Value);
    }

    [Fact]
    public void NewEngine_CycleCountIsZero()
    {
        var engine = new PlcEngine<CounterState>(default, (s, _) => s);
        Assert.Equal(0, engine.CycleCount);
    }

    [Fact]
    public void Constructor_ThrowsOnNullUpdateFn()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlcEngine<CounterState>(default, null!));
    }

    // ── step (pure, deterministic) ────────────────────────────────────────────

    [Fact]
    public void Step_IsPure_SameInputSameOutput()
    {
        var engine = new PlcEngine<CounterState>(
            default,
            (s, dt) => s with { Value = s.Value + 1, Elapsed = s.Elapsed + dt });

        var initial = new CounterState { Value = 0, Elapsed = 0 };
        var result1 = engine.Step(initial, 0.01);
        var result2 = engine.Step(initial, 0.01);

        Assert.Equal(result1.Value, result2.Value);
        Assert.Equal(result1.Elapsed, result2.Elapsed);
    }

    [Fact]
    public void Step_DoesNotChangeCycleCount()
    {
        var engine = new PlcEngine<CounterState>(default, (s, _) => s with { Value = s.Value + 1 });
        _ = engine.Step(default, 1.0);
        Assert.Equal(0, engine.CycleCount); // Step is pure, doesn't affect the engine's internal cycle count
    }

    [Fact]
    public void Step_AccumulatesOverMultipleCalls()
    {
        var engine = new PlcEngine<CounterState>(
            default,
            (s, dt) => s with { Value = s.Value + 1, Elapsed = s.Elapsed + dt });

        var state = new CounterState { Value = 0, Elapsed = 0 };
        for (int i = 0; i < 100; i++)
            state = engine.Step(state, 0.01);

        Assert.Equal(100, state.Value);
        Assert.Equal(1.0, state.Elapsed, precision: 5);
    }

    [Fact]
    public void Step_SimulatesTimePassing()
    {
        // A timer inside the state machine
        var engine = new PlcEngine<CounterState>(
            default,
            (s, dt) => s with { Elapsed = s.Elapsed + dt });

        var state = new CounterState { Elapsed = 0 };

        // Simulate 5 seconds in one shot
        state = engine.Step(state, 5.0);
        Assert.Equal(5.0, state.Elapsed, precision: 10);
    }

    // ── publish / snapshot (thread safety) ───────────────────────────────────

    [Fact]
    public void Publish_UpdatesSnapshot()
    {
        var engine = new PlcEngine<CounterState>(default, (s, _) => s);
        engine.Publish(new CounterState { Value = 99 });
        Assert.Equal(99, engine.Snapshot.Value);
    }

    [Fact]
    public void Publish_MultipleValues_LastOneWins()
    {
        var engine = new PlcEngine<CounterState>(default, (s, _) => s);
        engine.Publish(new CounterState { Value = 1 });
        engine.Publish(new CounterState { Value = 2 });
        engine.Publish(new CounterState { Value = 3 });
        Assert.Equal(3, engine.Snapshot.Value);
    }

    [Fact]
    public async Task Publish_ConcurrentAccess_NoException()
    {
        var engine = new PlcEngine<CounterState>(default, (s, _) => s);

        var tasks = Enumerable.Range(0, 100)
            .Select(i => Task.Run(() => engine.Publish(new CounterState { Value = i })))
            .ToArray();

        await Task.WhenAll(tasks);
        // Just verify no exception was thrown — final value is nondeterministic
        Assert.True(engine.Snapshot.Value >= 0 && engine.Snapshot.Value < 100);
    }

    // ── runasync ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task RunAsync_IncrementsCycleCount()
    {
        var engine = new PlcEngine<CounterState>(
            default,
            (s, dt) => s with { Value = s.Value + 1 });

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        try { await engine.RunAsync(10, cts.Token); } catch (OperationCanceledException) { }

        Assert.True(engine.CycleCount > 0);
    }

    [Fact]
    public async Task RunAsync_UpdatesSnapshot_AfterEachCycle()
    {
        var engine = new PlcEngine<CounterState>(
            new CounterState { Value = 0 },
            (s, _) => s with { Value = s.Value + 1 });

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        try { await engine.RunAsync(10, cts.Token); } catch (OperationCanceledException) { }

        Assert.True(engine.Snapshot.Value > 0);
    }

    [Fact]
    public async Task RunAsync_StopsOnCancellation()
    {
        var engine = new PlcEngine<CounterState>(default, (s, _) => s);
        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Cancel immediately

        // Should not throw; should complete quickly
        var task = engine.RunAsync(10, cts.Token);
        await task;
    }

    // ── combined: step + timer simulation ────────────────────────────────────

    [Fact]
    public void Step_WithTimerBlock_SimulatesDelay()
    {
        // State includes a timer. Use dt=1.0 (whole seconds) to avoid floating-point accumulation error.
        var engine = new PlcEngine<(int counter, TimerBlock timer)>(
            (0, new TimerBlock(3.0)),
            (s, dt) =>
            {
                var timer = s.timer.Tick(true, dt);
                var counter = timer.Q ? s.counter + 1 : s.counter;
                return (counter, timer);
            });

        var state = (counter: 0, timer: new TimerBlock(3.0));

        // 2 seconds elapsed — timer preset is 3s, Q should still be false
        state = engine.Step(state, 1.0);
        state = engine.Step(state, 1.0);
        Assert.Equal(0, state.counter);
        Assert.False(state.timer.Q);

        // 1 more second = 3.0 total — timer fires exactly (3.0 is exactly representable in IEEE 754)
        state = engine.Step(state, 1.0);
        Assert.True(state.timer.Q);
        Assert.Equal(1, state.counter);
    }
}
