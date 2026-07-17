using IndexedStore.Plc;
using Xunit;

namespace IndexedStore.Tests.Plc;

// ── Example state machine: machine startup / shutdown cycle ─────────────────

public enum MachineState { Idle, Starting, Running, Error }

public record struct MachineInput(bool StartBtn, bool ErrorBit, int CyclesSinceStart);

/// <summary>
/// Example concrete state machine modelling the startup sequence shown in the conversation.
/// IDLE → (Start pressed) → STARTING → (200 cycles) → RUNNING → (error) → ERROR
/// </summary>
public class ExampleMachine : StateMachineBase<MachineState, MachineInput>
{
    private int _startingCycles;

    public ExampleMachine() : base(MachineState.Idle) { }

    protected override MachineState Transition(MachineState current, MachineInput input, double deltaTime) =>
        current switch
        {
            MachineState.Idle =>
                input.StartBtn ? MachineState.Starting : MachineState.Idle,

            MachineState.Starting =>
                ++_startingCycles >= 200 ? MachineState.Running : MachineState.Starting,

            MachineState.Running =>
                input.ErrorBit ? MachineState.Error :
                !input.StartBtn ? MachineState.Idle :
                MachineState.Running,

            MachineState.Error =>
                MachineState.Error, // stuck until manual reset

            _ => MachineState.Idle // default / safety
        };
}

// ── Tests ─────────────────────────────────────────────────────────────────────

public class StateMachineTests
{
    // ── initial state ─────────────────────────────────────────────────────────

    [Fact]
    public void InitialState_IsIdle()
    {
        var machine = new ExampleMachine();
        Assert.Equal(MachineState.Idle, machine.Current);
    }

    // ── idle → starting ───────────────────────────────────────────────────────

    [Fact]
    public void IdleToStarting_WhenStartBtnPressed()
    {
        var machine = new ExampleMachine();
        var next = machine.Step(new MachineInput(StartBtn: true, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        Assert.Equal(MachineState.Starting, next);
    }

    [Fact]
    public void IdleStaysIdle_WhenStartBtnNotPressed()
    {
        var machine = new ExampleMachine();
        var next = machine.Step(new MachineInput(StartBtn: false, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        Assert.Equal(MachineState.Idle, next);
    }

    // ── starting → running ────────────────────────────────────────────────────

    [Fact]
    public void StartingStaysStarting_For199Cycles()
    {
        var machine = new ExampleMachine();
        machine.Step(new MachineInput(StartBtn: true, ErrorBit: false, CyclesSinceStart: 0), 0.01); // → Starting

        // 199 more cycles — _startingCycles will be 199, which is < 200 → stay Starting
        for (int i = 0; i < 199; i++)
            machine.Step(new MachineInput(false, false, i), 0.01);

        Assert.Equal(MachineState.Starting, machine.Current);
    }

    [Fact]
    public void StartingTransitionsToRunning_After200Cycles()
    {
        var machine = new ExampleMachine();
        machine.Step(new MachineInput(StartBtn: true, ErrorBit: false, CyclesSinceStart: 0), 0.01); // → Starting

        // 200 more cycles — _startingCycles reaches 200 → >= 200 → Running
        for (int i = 0; i < 200; i++)
            machine.Step(new MachineInput(false, false, i), 0.01);

        Assert.Equal(MachineState.Running, machine.Current);
    }

    // ── running ────────────────────────────────────────────────────────────────

    [Fact]
    public void RunningStaysRunning_WhenStartBtnHeld_NoError()
    {
        var machine = new ExampleMachine();
        machine.Step(new MachineInput(StartBtn: true, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        for (int i = 0; i < 200; i++)
            machine.Step(new MachineInput(false, false, i), 0.01);

        // Now in Running — hold start, no error
        var next = machine.Step(new MachineInput(StartBtn: true, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        Assert.Equal(MachineState.Running, next);
    }

    [Fact]
    public void RunningToIdle_WhenStartBtnReleased()
    {
        var machine = new ExampleMachine();
        machine.Step(new MachineInput(StartBtn: true, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        for (int i = 0; i < 200; i++)
            machine.Step(new MachineInput(false, false, i), 0.01);

        var next = machine.Step(new MachineInput(StartBtn: false, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        Assert.Equal(MachineState.Idle, next);
    }

    [Fact]
    public void RunningToError_WhenErrorBitSet()
    {
        var machine = new ExampleMachine();
        machine.Step(new MachineInput(StartBtn: true, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        for (int i = 0; i < 200; i++)
            machine.Step(new MachineInput(false, false, i), 0.01);

        var next = machine.Step(new MachineInput(StartBtn: true, ErrorBit: true, CyclesSinceStart: 0), 0.01);
        Assert.Equal(MachineState.Error, next);
    }

    // ── error (latched) ───────────────────────────────────────────────────────

    [Fact]
    public void ErrorStaysError_UntilReset()
    {
        var machine = new ExampleMachine();
        machine.Step(new MachineInput(StartBtn: true, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        for (int i = 0; i < 200; i++)
            machine.Step(new MachineInput(false, false, i), 0.01);
        machine.Step(new MachineInput(StartBtn: true, ErrorBit: true, CyclesSinceStart: 0), 0.01);

        // Error should stay even with different inputs
        var next = machine.Step(new MachineInput(StartBtn: false, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        Assert.Equal(MachineState.Error, next);
    }

    [Fact]
    public void Reset_ForcesStateToIdle()
    {
        var machine = new ExampleMachine();
        machine.Step(new MachineInput(StartBtn: true, ErrorBit: false, CyclesSinceStart: 0), 0.01);
        for (int i = 0; i < 200; i++)
            machine.Step(new MachineInput(false, false, i), 0.01);
        machine.Step(new MachineInput(StartBtn: true, ErrorBit: true, CyclesSinceStart: 0), 0.01);

        machine.Reset(MachineState.Idle);
        Assert.Equal(MachineState.Idle, machine.Current);
    }

    // ── step-by-step simulation ───────────────────────────────────────────────

    [Fact]
    public void FullCycle_Simulation()
    {
        var machine = new ExampleMachine();

        // Phase 1: Idle
        Assert.Equal(MachineState.Idle, machine.Current);

        // Phase 2: Press start → Starting
        machine.Step(new MachineInput(true, false, 0), 0.01);
        Assert.Equal(MachineState.Starting, machine.Current);

        // Phase 3: 200 cycles of starting
        for (int i = 0; i < 200; i++)
            machine.Step(new MachineInput(false, false, i), 0.01);
        Assert.Equal(MachineState.Running, machine.Current);

        // Phase 4: Run normally
        machine.Step(new MachineInput(true, false, 0), 0.01);
        Assert.Equal(MachineState.Running, machine.Current);

        // Phase 5: Error occurs
        machine.Step(new MachineInput(true, true, 0), 0.01);
        Assert.Equal(MachineState.Error, machine.Current);

        // Phase 6: Manual reset
        machine.Reset(MachineState.Idle);
        Assert.Equal(MachineState.Idle, machine.Current);
    }
}
