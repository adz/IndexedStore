namespace IndexedStore.Plc;

/// <summary>
/// A PLC-style on-delay timer (TON equivalent) implemented without callbacks.
/// </summary>
/// <remarks>
/// <para>
/// Unlike <see cref="System.Timers.Timer"/>, this struct never fires asynchronous events.
/// It accumulates elapsed time via successive <see cref="Tick"/> calls using the
/// <c>deltaTime</c> passed from the cyclic loop. This makes it deterministic and trivially
/// testable: you can simulate 5 seconds of elapsed time by calling
/// <c>timer.Tick(true, 5.0)</c> — no <c>await Task.Delay</c> required.
/// </para>
/// <para>
/// As an immutable struct, each <see cref="Tick"/> call returns a new instance.
/// Store it back to the same variable to advance state:
/// <code>timer = timer.Tick(enable, dt);</code>
/// </para>
/// </remarks>
public readonly struct TimerBlock
{
    /// <summary>Preset duration in seconds. The timer fires when <see cref="Accumulator"/> reaches this value.</summary>
    public double Preset { get; }

    /// <summary>Elapsed time in seconds while <c>enable</c> has been continuously <c>true</c>.</summary>
    public double Accumulator { get; }

    /// <summary>Whether the timer input was <c>true</c> on the last <see cref="Tick"/>.</summary>
    public bool IsRunning { get; }

    /// <summary>
    /// Output bit — <c>true</c> once <see cref="Accumulator"/> has reached or exceeded <see cref="Preset"/>
    /// while <c>enable</c> is <c>true</c>.
    /// </summary>
    public bool Q { get; }

    /// <summary>Creates a timer with the given preset (in seconds).</summary>
    public TimerBlock(double presetSeconds)
    {
        Preset = presetSeconds;
        Accumulator = 0;
        IsRunning = false;
        Q = false;
    }

    private TimerBlock(double preset, double accumulator, bool isRunning, bool q)
    {
        Preset = preset;
        Accumulator = accumulator;
        IsRunning = isRunning;
        Q = q;
    }

    /// <summary>
    /// Advances the timer by <paramref name="deltaTime"/> seconds.
    /// </summary>
    /// <param name="enable">
    /// When <c>true</c> the accumulator grows; when <c>false</c> it resets to zero.
    /// </param>
    /// <param name="deltaTime">Elapsed seconds since the last loop iteration.</param>
    /// <returns>A new <see cref="TimerBlock"/> representing the updated state.</returns>
    public TimerBlock Tick(bool enable, double deltaTime)
    {
        if (!enable)
            return new TimerBlock(Preset, 0, false, false);

        var newAcc = Accumulator + deltaTime;
        var fired = newAcc >= Preset;
        return new TimerBlock(Preset, newAcc, true, fired);
    }
}
