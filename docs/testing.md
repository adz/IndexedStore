# Testing Guide

## Running the Tests

```bash
# Build and run all tests
dotnet test

# Run tests with verbose output
dotnet test --logger "console;verbosity=normal"

# Run a specific test class
dotnet test --filter "FullyQualifiedName~FindByTests"

# Run a specific test method
dotnet test --filter "FullyQualifiedName=IndexedStore.Tests.Plc.TimerBlockTests.Q_IsTrue_WhenAccumulatorReachesPreset"
```

## Test Structure

```
tests/IndexedStore.Tests/
├── Store/
│   ├── TestHelpers.cs         Shared test models (Equipment, EquipIdx, EquipmentStore factory)
│   ├── IndexedStoreTests.cs   Full coverage of store CRUD and queries
│   ├── StoreQueryTests.cs     Chaining, LINQ compatibility, deferred execution
│   └── PersistenceTests.cs    Save/load round-trips, error cases, async
└── Plc/
    ├── TimerBlockTests.cs     Timer accumulation, Q firing, immutability
    ├── EdgeDetectorTests.cs   Rising/falling edges, multi-click simulation
    ├── PlcEngineTests.cs      Step purity, RunAsync, Publish/Snapshot thread safety
    └── StateMachineTests.cs   Full machine lifecycle, 200-cycle startup simulation
```

## Philosophy: Test What the PLC Tests

The primary goal of the PLC pattern is **deterministic testability**. Every component is designed to be tested without real time passing, without real threads, and without mocks.

### Store Tests

The `IndexedStore` is an immutable value object. Tests verify:

- **Construction** — correct item counts, correct primary-key index.
- **FindBy** — success, `NotFound`, `StrategyMismatch`, `MultipleFound` (data integrity violation).
- **Where** — equality, comparison, regex-like, boolean, chaining, LINQ terminal operators.
- **Mutation immutability** — `Save`/`Delete` return a new store; the original is unchanged.
- **Index consistency** — after `Save`, the old key is removed from indexes, the new key is added.

Example:

```csharp
[Fact]
public void Save_ExistingItem_UpdatesSecondaryIndex_OldKeyRemoved()
{
    var store = EquipmentStore.Create(EquipmentStore.SampleData());
    // M1 was Zone_A — move it to Zone_X
    var updated = store.Save(new Equipment("M1", "SN-001", "Zone_X", 550.5, true));

    var zoneA = updated.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).ToList();
    Assert.DoesNotContain(zoneA, e => e.Id == "M1");
}
```

### Timer Tests

Because `TimerBlock` is a struct with no callbacks, tests exercise it by calling `Tick` directly with controlled `deltaTime` values:

```csharp
[Fact]
public void Q_IsTrue_WhenAccumulatorReachesPreset()
{
    var timer = new TimerBlock(5.0);
    timer = timer.Tick(true, 5.0); // Instantly "wait" 5 seconds
    Assert.True(timer.Q);
}
```

**Key insight**: there is no `await Task.Delay(5000)` — the test is instant.

### PlcEngine Tests

`Step()` is a pure function. Tests pass state in and check state out:

```csharp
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
```

`RunAsync` is tested with a very short `CancellationToken` timeout to verify the loop runs and increments `CycleCount`.

### State Machine Tests

The `ExampleMachine` (Idle → Starting → Running → Error) is driven cycle-by-cycle with explicit inputs:

```csharp
[Fact]
public void FullCycle_Simulation()
{
    var machine = new ExampleMachine();

    machine.Step(new MachineInput(true, false, 0), 0.01); // Press start → Starting

    for (int i = 0; i < 200; i++)
        machine.Step(new MachineInput(false, false, i), 0.01); // 200 startup cycles

    Assert.Equal(MachineState.Running, machine.Current);

    machine.Step(new MachineInput(true, true, 0), 0.01); // Error bit → Error
    Assert.Equal(MachineState.Error, machine.Current);

    machine.Reset(MachineState.Idle); // Manual reset
    Assert.Equal(MachineState.Idle, machine.Current);
}
```

## Avoiding Floating-Point Trap in Timer Tests

`300 * 0.01` in IEEE 754 equals `2.9999999999999996`, not `3.0`. A timer with preset `3.0` will **not** fire after 300 ticks of `dt=0.01`.

**Safe approach**: use whole-second increments where possible:

```csharp
// GOOD — 3.0 is exactly representable; sum of three 1.0s is exactly 3.0
timer = timer.Tick(true, 1.0);
timer = timer.Tick(true, 1.0);
timer = timer.Tick(true, 1.0);
Assert.True(timer.Q);

// RISKY — 300 * 0.01 may not exactly equal preset
for (int i = 0; i < 300; i++)
    timer = timer.Tick(true, 0.01);
// Use a slightly lenient preset or add an epsilon to the comparison
```

## Persistence Tests

Persistence tests use `IDisposable` to create temp files and clean them up:

```csharp
public class PersistenceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"Tests_{Guid.NewGuid()}");

    public PersistenceTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);
}
```

This avoids polluting the file system even when tests fail.

## Adding New Tests

When adding a new item type with a different set of indexes:

1. Add the item type and enum to `TestHelpers.cs` (or a new helpers file).
2. Create a factory method similar to `EquipmentStore.Create`.
3. Cover the same test categories: empty, construction, FindBy, Where, Save, Delete, LoadBulk, persistence.
