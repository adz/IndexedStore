# PLC Patterns in C#

## The Problem with Naive Cyclic Loops

A typical "PLC-style" loop in C# often looks like:

```csharp
// BAD: race conditions everywhere
while (true)
{
    if (_dataService.IsActive)  // _dataService might change mid-cycle
        _machine.Process(_data); // _data might be half-updated
    Thread.Sleep(10);
}
```

Problems:
1. `_dataService.IsActive` is evaluated at time T.
2. Between that check and `_machine.Process`, a background timer fires and changes both `_dataService.IsActive` and `_data`.
3. The second half of the cycle now sees a different world than the first half.
4. No way to unit-test: you'd need real threads and `Task.Delay`.

---

## PlcEngine — The Input Image Pattern

```csharp
// GOOD: snapshot-driven cyclic loop
public class PlcEngine<TState> where TState : struct
```

`PlcEngine<TState>` models the PLC scan cycle:

```
[SNAPSHOT] → [EVALUATE (pure)] → [COMMIT] → [SLEEP]
```

### Usage

```csharp
var engine = new PlcEngine<MyState>(
    initialState: new MyState(),
    updateFn: (state, deltaTime) =>
    {
        // Pure function — no side effects, no shared state
        // 'state' is a frozen snapshot for this cycle
        if (state.ButtonPressed && !state.IsRunning)
            return state with { IsRunning = true };
        // ...
        return state;
    });

// Background thread: publish new data atomically
void OnDataRefresh(MyState newData) => engine.Publish(newData);

// Main loop
await engine.RunAsync(cycleMs: 10, ct: cancellationToken);
```

### Thread Safety

- `Publish(state)` — acquires a short lock to write `_liveState`.
- At the start of each cycle, the engine acquires the same lock to read `_liveState` into a local variable. The lock is released immediately.
- The update function runs with **no lock held** — pure logic only.
- Background threads can call `Publish` at any time without blocking the loop for more than a nanosecond.

### Testing Without Threads

```csharp
var engine = new PlcEngine<MyState>(default, MyUpdateFn);

// Simulate 5 seconds in one shot — no threads, no delays
var state = new MyState { StartBtn = true };
state = engine.Step(state, 5.0); // deltaTime = 5 seconds
Assert.True(state.IsRunning);
```

The `Step` method is a pure function that calls `updateFn(state, deltaTime)` directly.

### What Can Safely Live in `TState`

The `struct` constraint on `PlcEngine<TState>` is necessary, but it is not sufficient by itself.

The engine copies the top-level `TState` value at the start of the cycle. It does **not** deep-clone every referenced object reachable from that value. If a field inside `TState` points at mutable shared state, the scan can still observe mid-cycle mutation through that reference.

The practical rule is:

- store values, immutable structs, and immutable object graphs in `TState`
- do not store mutable shared infrastructure in `TState`

### Safe State Contents

Safe examples:

- primitive values such as `bool`, `int`, `double`
- enums
- immutable structs such as `TimerBlock` and `EdgeDetector`
- record structs whose fields are themselves immutable or value-like
- immutable collections and immutable stores published by replacement
- `IndexedStore<T,TId,TIdxName>`, because it is designed to be frozen and replaced with a new instance

Example:

```csharp
public readonly record struct MachineState(
    bool StartButton,
    bool IsRunning,
    TimerBlock StartDelay,
    EdgeDetector StartEdge,
    IndexedStore<Equipment, Guid, EquipIdx> Equipment);
```

This is safe because each scan sees a stable set of values, and any refreshed equipment data arrives as a newly built store published between scans.

### Unsafe State Contents

Unsafe examples:

- `List<T>`, `Dictionary<TKey,TValue>`, mutable arrays, or mutable custom collections shared across threads
- service objects, repositories, caches, or clients with internal mutable state
- callback-based timers such as `System.Timers.Timer`
- event subscriptions or delegates that mutate shared state as a side effect
- reference types that are "logically state" but still mutated in place by background work

Unsafe example:

```csharp
public struct MachineState
{
    public bool IsRunning { get; init; }
    public List<Equipment> Equipment { get; init; }
}
```

This is unsafe because the snapshot only copies the `List<Equipment>` reference. A background thread that adds or removes items is mutating the same list instance the scan is reading.

### Design Guidance

When modelling PLC-style state in C#, use this split:

- put machine memory, input values, timers, edge detectors, and immutable read models in state
- keep I/O, database access, message handling, network clients, and refresh pipelines outside the state

Those external actors should build a new immutable state fragment and call `Publish(...)`. The scan should only read its frozen snapshot and return the next state.

---

## TimerBlock — No-Callback Timers

In a PLC, timers don't fire asynchronous callbacks. They are just objects that compare an accumulated time to a preset. You call them every loop and check their output.

```csharp
var timer = new TimerBlock(presetSeconds: 3.0);

// Every loop cycle:
timer = timer.Tick(enable: buttonHeld, deltaTime: dt);

if (timer.Q) // true once 3s have elapsed while enable is true
    DoAction();
```

| Property | Meaning |
|----------|---------|
| `Preset` | The duration (seconds) before Q fires |
| `Accumulator` | Elapsed time so far |
| `IsRunning` | Whether the timer is currently counting |
| `Q` | Output bit — true when `Accumulator >= Preset` and enabled |

When `enable` goes false, the accumulator resets to zero and Q clears — ready for the next press.

### Testing Timers

Because the timer uses deltaTime rather than wall-clock time, you can simulate any amount of time instantly:

```csharp
var timer = new TimerBlock(3.0);

// Simulate 2 seconds (no sleep needed)
timer = timer.Tick(true, 1.0);
timer = timer.Tick(true, 1.0);
Assert.False(timer.Q); // not yet

// Simulate 1 more second
timer = timer.Tick(true, 1.0);
Assert.True(timer.Q); // fires!
```

### The "Hold for 3 Seconds" Pattern

```csharp
// Fires exactly once when button has been held for 3+ seconds
var timer = new TimerBlock(3.0);
var edge  = new EdgeDetector();

timer = timer.Tick(buttonHeld, deltaTime);
edge  = edge.Tick(timer.Q);

if (edge.Q) // fires for exactly one cycle, after 3s hold
    TriggerAction();
```

---

## EdgeDetector — One-Shot Events

Because the PLC loop runs continuously, a button held for 500 ms stays `true` for ~50 scan cycles. `EdgeDetector` fires its output for **exactly one cycle** at each transition.

```csharp
var det = new EdgeDetector();

// Every cycle:
det = det.Tick(buttonInput);

if (det.Q)   // rising edge — fires exactly once when button pressed
    clickCount++;

if (det.NQ)  // falling edge — fires exactly once when button released
    LogRelease();
```

| Output | Fires when |
|--------|-----------|
| `Q` | Input transitions false → true |
| `NQ` | Input transitions true → false |

---

## StateMachineBase — CASE-Statement State Machines

```csharp
public abstract class StateMachineBase<TState, TInput> where TState : Enum
```

Mirrors the PLC pattern of a `CASE eState OF … END_CASE` block that runs once per scan.

### Defining a Machine

```csharp
public enum MachineState { Idle, Starting, Running, Error }

public record struct MachineInput(bool StartBtn, bool ErrorBit);

public class DrillerMachine : StateMachineBase<MachineState, MachineInput>
{
    private int _startCycles;

    public DrillerMachine() : base(MachineState.Idle) { }

    protected override MachineState Transition(
        MachineState current, MachineInput input, double deltaTime) => current switch
    {
        MachineState.Idle     => input.StartBtn ? MachineState.Starting : MachineState.Idle,
        MachineState.Starting => ++_startCycles >= 200 ? MachineState.Running : MachineState.Starting,
        MachineState.Running  =>
            input.ErrorBit  ? MachineState.Error :
            !input.StartBtn ? MachineState.Idle  :
                              MachineState.Running,
        MachineState.Error    => MachineState.Error, // latched
        _                     => MachineState.Idle,
    };
}
```

### Driving the Machine

```csharp
var machine = new DrillerMachine();

// Each cycle:
var next = machine.Step(new MachineInput(StartBtn: startSignal, ErrorBit: errorBit), deltaTime);
```

### Testing Without Delays

```csharp
var machine = new DrillerMachine();

// Transition to Starting
machine.Step(new MachineInput(StartBtn: true, ErrorBit: false), 0.01);
Assert.Equal(MachineState.Starting, machine.Current);

// Simulate 200 startup cycles instantly
for (int i = 0; i < 200; i++)
    machine.Step(new MachineInput(StartBtn: false, ErrorBit: false), 0.01);

Assert.Equal(MachineState.Running, machine.Current);
```

### Manual Reset

```csharp
// After an error, maintenance calls reset
machine.Reset(MachineState.Idle);
```

---

## Combining Everything

```csharp
public record struct PlantState
{
    public MachineState Machine;
    public TimerBlock   WarmupTimer;
    public EdgeDetector StartEdge;
    public IndexedStore<Equipment, string, EquipIdx>? Equipment;
}

// Pure update function — tested without any I/O
static PlantState Update(PlantState s, double dt)
{
    var edge  = s.StartEdge.Tick(ReadStartButton());
    var timer = s.WarmupTimer.Tick(s.Machine == MachineState.Starting, dt);

    var nextMachine = s.Machine switch
    {
        MachineState.Idle     => edge.Q ? MachineState.Starting : MachineState.Idle,
        MachineState.Starting => timer.Q ? MachineState.Running : MachineState.Starting,
        MachineState.Running  => MachineState.Running,
        _ => MachineState.Idle
    };

    return s with { Machine = nextMachine, WarmupTimer = timer, StartEdge = edge };
}

// Engine wires it all together
var engine = new PlcEngine<PlantState>(default, Update);
await engine.RunAsync(cycleMs: 10, ct: cts.Token);
```
