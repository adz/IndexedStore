namespace IndexedStore.Plc;

/// <summary>
/// Abstract base for PLC-style CASE-statement state machines.
/// </summary>
/// <remarks>
/// <para>
/// Models the typical PLC pattern: a <c>CASE eState OF … END_CASE</c> block
/// that evaluates once per scan and returns the next state. By making this a
/// <em>pure function</em> (see <see cref="Transition"/>), the machine is trivially
/// testable — no threads, no delays, no mocks required.
/// </para>
/// <example>
/// <code>
/// var machine = new MyMachine(MyState.Idle);
/// var next = machine.Step(new MyInput { StartBtn = true }, deltaTime: 0.01);
/// // next == MyState.Starting
/// </code>
/// </example>
/// </remarks>
/// <typeparam name="TState">An <c>enum</c> listing all possible machine states.</typeparam>
/// <typeparam name="TInput">A snapshot struct carrying all inputs for one iteration.</typeparam>
public abstract class StateMachineBase<TState, TInput> where TState : Enum
{
    /// <summary>Gets the current state of the machine.</summary>
    public TState Current { get; private set; }

    /// <summary>Initialises the machine in <paramref name="initialState"/>.</summary>
    protected StateMachineBase(TState initialState)
    {
        Current = initialState;
    }

    /// <summary>
    /// Pure transition function — given the current state, inputs, and elapsed time,
    /// returns the next state. Must not mutate any external state.
    /// </summary>
    protected abstract TState Transition(TState current, TInput input, double deltaTime);

    /// <summary>
    /// Advances the machine by one cycle and returns the new state.
    /// </summary>
    /// <param name="input">Frozen snapshot of inputs for this iteration.</param>
    /// <param name="deltaTime">Elapsed seconds since the previous call.</param>
    public TState Step(TInput input, double deltaTime)
    {
        Current = Transition(Current, input, deltaTime);
        return Current;
    }

    /// <summary>Resets the machine to <paramref name="state"/> without running a transition.</summary>
    public void Reset(TState state) => Current = state;
}
