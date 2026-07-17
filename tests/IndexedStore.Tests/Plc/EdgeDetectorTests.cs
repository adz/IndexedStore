using IndexedStore.Plc;
using Xunit;

namespace IndexedStore.Tests.Plc;

public class EdgeDetectorTests
{
    // ── construction ──────────────────────────────────────────────────────────

    [Fact]
    public void NewDetector_QIsFalse()
    {
        var det = new EdgeDetector();
        Assert.False(det.Q);
    }

    [Fact]
    public void NewDetector_NQIsFalse()
    {
        var det = new EdgeDetector();
        Assert.False(det.NQ);
    }

    // ── rising edge ───────────────────────────────────────────────────────────

    [Fact]
    public void RisingEdge_Q_TrueOnTransitionFalseToTrue()
    {
        var det = new EdgeDetector();
        det = det.Tick(false);
        det = det.Tick(true);  // transition: false → true
        Assert.True(det.Q);
    }

    [Fact]
    public void RisingEdge_Q_FalseWhenAlreadyTrue()
    {
        var det = new EdgeDetector();
        det = det.Tick(true); // first tick with true from default false = rising
        det = det.Tick(true); // second tick — no edge
        Assert.False(det.Q);
    }

    [Fact]
    public void RisingEdge_Q_FalseWhenInputAlwaysFalse()
    {
        var det = new EdgeDetector();
        det = det.Tick(false);
        det = det.Tick(false);
        Assert.False(det.Q);
    }

    // ── falling edge ──────────────────────────────────────────────────────────

    [Fact]
    public void FallingEdge_NQ_TrueOnTransitionTrueToFalse()
    {
        var det = new EdgeDetector();
        det = det.Tick(true);
        det = det.Tick(false); // transition: true → false
        Assert.True(det.NQ);
    }

    [Fact]
    public void FallingEdge_NQ_FalseWhenAlreadyFalse()
    {
        var det = new EdgeDetector();
        det = det.Tick(false);
        det = det.Tick(false);
        Assert.False(det.NQ);
    }

    [Fact]
    public void FallingEdge_NQ_FalseWhenInputAlwaysTrue()
    {
        var det = new EdgeDetector();
        det = det.Tick(true);
        det = det.Tick(true);
        det = det.Tick(true);
        Assert.False(det.NQ);
    }

    // ── no edge ───────────────────────────────────────────────────────────────

    [Fact]
    public void BothFalse_WhenInputUnchangedTrue()
    {
        var det = new EdgeDetector();
        det = det.Tick(true);  // rising here
        det = det.Tick(true);  // stable
        Assert.False(det.Q);
        Assert.False(det.NQ);
    }

    [Fact]
    public void BothFalse_WhenInputUnchangedFalse()
    {
        var det = new EdgeDetector();
        det = det.Tick(false);
        det = det.Tick(false);
        Assert.False(det.Q);
        Assert.False(det.NQ);
    }

    // ── sequence test ─────────────────────────────────────────────────────────

    [Fact]
    public void Sequence_FalseToTrueToTrueToFalse_CorrectEdges()
    {
        var det = new EdgeDetector();

        // tick 1: false (no edge from initial state)
        det = det.Tick(false);
        Assert.False(det.Q);
        Assert.False(det.NQ);

        // tick 2: true → rising edge
        det = det.Tick(true);
        Assert.True(det.Q);
        Assert.False(det.NQ);

        // tick 3: true → stable, no edge
        det = det.Tick(true);
        Assert.False(det.Q);
        Assert.False(det.NQ);

        // tick 4: false → falling edge
        det = det.Tick(false);
        Assert.False(det.Q);
        Assert.True(det.NQ);

        // tick 5: false → stable
        det = det.Tick(false);
        Assert.False(det.Q);
        Assert.False(det.NQ);
    }

    // ── immutability ──────────────────────────────────────────────────────────

    [Fact]
    public void Tick_ReturnsNewInstance_DoesNotMutateOriginal()
    {
        var original = new EdgeDetector();
        var next = original.Tick(true);

        // original should still have Q = false
        Assert.False(original.Q);
        // next should have Q = true (false → true transition from default false state)
        Assert.True(next.Q);
    }

    // ── click counter simulation ──────────────────────────────────────────────

    [Fact]
    public void SimulateButtonHeld_CountsOnce()
    {
        var det = new EdgeDetector();
        int clickCount = 0;

        // Simulate button held for 5 ticks then released
        bool[] inputs = [false, true, true, true, true, true, false];
        foreach (var input in inputs)
        {
            det = det.Tick(input);
            if (det.Q) clickCount++;
        }

        Assert.Equal(1, clickCount);
    }

    [Fact]
    public void SimulateMultipleClicks_CountsCorrectly()
    {
        var det = new EdgeDetector();
        int clickCount = 0;

        // Three separate button presses
        bool[] inputs = [false, true, false, true, false, true, false];
        foreach (var input in inputs)
        {
            det = det.Tick(input);
            if (det.Q) clickCount++;
        }

        Assert.Equal(3, clickCount);
    }
}
