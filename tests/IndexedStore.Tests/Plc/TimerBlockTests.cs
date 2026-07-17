using IndexedStore.Plc;
using Xunit;

namespace IndexedStore.Tests.Plc;

public class TimerBlockTests
{
    // ── construction ──────────────────────────────────────────────────────────

    [Fact]
    public void NewTimer_HasZeroAccumulator()
    {
        var timer = new TimerBlock(5.0);
        Assert.Equal(0.0, timer.Accumulator);
    }

    [Fact]
    public void NewTimer_QIsFalse()
    {
        var timer = new TimerBlock(5.0);
        Assert.False(timer.Q);
    }

    [Fact]
    public void NewTimer_IsNotRunning()
    {
        var timer = new TimerBlock(5.0);
        Assert.False(timer.IsRunning);
    }

    [Fact]
    public void NewTimer_PresetCorrect()
    {
        var timer = new TimerBlock(3.5);
        Assert.Equal(3.5, timer.Preset);
    }

    // ── accumulation ──────────────────────────────────────────────────────────

    [Fact]
    public void Tick_Enabled_AccumulatesTime()
    {
        var timer = new TimerBlock(5.0);
        timer = timer.Tick(true, 1.0);
        Assert.Equal(1.0, timer.Accumulator);
    }

    [Fact]
    public void Tick_Enabled_Multiple_SumsTime()
    {
        var timer = new TimerBlock(5.0);
        timer = timer.Tick(true, 1.0);
        timer = timer.Tick(true, 1.5);
        timer = timer.Tick(true, 0.5);
        Assert.Equal(3.0, timer.Accumulator, precision: 10);
    }

    [Fact]
    public void Tick_Disabled_DoesNotAccumulate()
    {
        var timer = new TimerBlock(5.0);
        timer = timer.Tick(false, 10.0);
        Assert.Equal(0.0, timer.Accumulator);
    }

    [Fact]
    public void Tick_EnabledThenDisabled_ResetsAccumulator()
    {
        var timer = new TimerBlock(5.0);
        timer = timer.Tick(true, 2.0);
        timer = timer.Tick(false, 1.0);
        Assert.Equal(0.0, timer.Accumulator);
    }

    // ── output (Q) ────────────────────────────────────────────────────────────

    [Fact]
    public void Q_IsFalse_BeforePreset()
    {
        var timer = new TimerBlock(5.0);
        timer = timer.Tick(true, 4.9);
        Assert.False(timer.Q);
    }

    [Fact]
    public void Q_IsTrue_WhenAccumulatorReachesPreset()
    {
        var timer = new TimerBlock(5.0);
        timer = timer.Tick(true, 5.0);
        Assert.True(timer.Q);
    }

    [Fact]
    public void Q_IsTrue_WhenAccumulatorExceedsPreset()
    {
        var timer = new TimerBlock(5.0);
        timer = timer.Tick(true, 10.0);
        Assert.True(timer.Q);
    }

    [Fact]
    public void Q_StaysTrue_OnSubsequentTicks()
    {
        var timer = new TimerBlock(5.0);
        timer = timer.Tick(true, 5.0);
        timer = timer.Tick(true, 1.0); // additional time after firing
        Assert.True(timer.Q);
    }

    [Fact]
    public void Q_IsFalse_WhenDisabledAfterFiring()
    {
        var timer = new TimerBlock(5.0);
        timer = timer.Tick(true, 5.0);
        Assert.True(timer.Q);
        timer = timer.Tick(false, 0.1);
        Assert.False(timer.Q);
    }

    // ── immutability ──────────────────────────────────────────────────────────

    [Fact]
    public void Tick_ReturnsNewInstance()
    {
        var timer = new TimerBlock(5.0);
        var next = timer.Tick(true, 1.0);
        // The original should be unaffected
        Assert.Equal(0.0, timer.Accumulator);
        Assert.Equal(1.0, next.Accumulator);
    }

    // ── isrunning ─────────────────────────────────────────────────────────────

    [Fact]
    public void IsRunning_True_WhenEnabled()
    {
        var timer = new TimerBlock(5.0).Tick(true, 1.0);
        Assert.True(timer.IsRunning);
    }

    [Fact]
    public void IsRunning_False_WhenDisabled()
    {
        var timer = new TimerBlock(5.0).Tick(false, 1.0);
        Assert.False(timer.IsRunning);
    }

    // ── simulation ────────────────────────────────────────────────────────────

    [Fact]
    public void SimulateHoldFor3Seconds()
    {
        // Simulates the "Hold for 3 Seconds" PLC pattern
        var timer = new TimerBlock(3.0);
        bool actionFired = false;
        const double dt = 0.01; // 10ms cycles

        for (int i = 0; i < 500; i++) // 5 seconds total
        {
            timer = timer.Tick(true, dt);
            if (timer.Q && !actionFired)
                actionFired = true;
        }

        Assert.True(actionFired);
    }

    [Fact]
    public void Timer_ZeroPreset_FiresImmediately()
    {
        var timer = new TimerBlock(0.0);
        timer = timer.Tick(true, 0.001);
        Assert.True(timer.Q);
    }
}
