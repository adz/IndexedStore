namespace IndexedStore.Plc;

/// <summary>
/// Detects rising and falling edges on a boolean signal — the PLC equivalent of R_TRIG / F_TRIG.
/// </summary>
/// <remarks>
/// <para>
/// Because PLCs run in a cyclic loop, a button held down for 500 ms will read <c>true</c>
/// for ~50 consecutive 10 ms scans. <see cref="EdgeDetector"/> fires its output for exactly
/// <em>one</em> scan when the signal transitions.
/// </para>
/// <para>
/// As an immutable struct, call pattern is:
/// <code>edge = edge.Tick(buttonInput);</code>
/// </para>
/// </remarks>
public readonly struct EdgeDetector
{
    private readonly bool _lastState;

    /// <summary>Rising-edge output — <c>true</c> for exactly one tick when input transitions false → true.</summary>
    public bool Q { get; }

    /// <summary>Falling-edge output — <c>true</c> for exactly one tick when input transitions true → false.</summary>
    public bool NQ { get; }

    /// <summary>Creates a fresh detector with no prior state.</summary>
    public EdgeDetector()
    {
        _lastState = false;
        Q = false;
        NQ = false;
    }

    private EdgeDetector(bool lastState, bool q, bool nq)
    {
        _lastState = lastState;
        Q = q;
        NQ = nq;
    }

    /// <summary>
    /// Processes one loop iteration. Returns a new detector with updated edge outputs.
    /// </summary>
    /// <param name="input">Current value of the signal being monitored.</param>
    public EdgeDetector Tick(bool input)
    {
        var rising = input && !_lastState;
        var falling = !input && _lastState;
        return new EdgeDetector(input, rising, falling);
    }
}
