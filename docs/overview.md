# IndexedStore — Overview

## What Is It?

**IndexedStore** is a C# library that provides two complementary tools born from the challenge of building reliable, testable state machines in C#:

1. **`IndexedStore<T,TId,TIdxName>`** — An immutable, snapshot-safe in-memory indexed store. Think of it as a read-model database that lives entirely in your process, with O(log N) lookups by any pre-configured key, O(N) full-set iteration, and O(1) snapshot swapping.

2. **PLC-pattern building blocks** — `PlcEngine`, `TimerBlock`, `EdgeDetector`, and `StateMachineBase`, which bring the determinism of industrial PLC (Programmable Logic Controller) programming to C# state machines.

## Why Does It Exist?

The library grew from real pain: a C# system running cyclic state machines (similar to PLC ladder logic) that needed fast lookups into large, frequently-refreshed datasets of Users, Equipment, and Bills of Lading. The naive approach—locking around collections while background threads update them—produced:

- **Race conditions**: a background timer firing mid-cycle would change shared state while logic was halfway through evaluating it.
- **Inconsistent views**: one state-machine block would see 5 BOLs; the next block (running 1 ms later in the same cycle) would see 6.
- **Untestable code**: cyclic loops can't be unit-tested without waiting for real timers.

The fix came from studying how real PLCs work.

## The PLC "Input Image" Pattern

In a real CODESYS/IEC 61131-3 PLC, the runtime:

1. **Reads Inputs** — copies all physical signals into a frozen "Input Image" buffer.
2. **Executes Code** — your logic runs against the frozen buffer. Even if a physical input changes mid-cycle, the buffer doesn't.
3. **Writes Outputs** — results are committed back.
4. **Sleeps** — until the next cycle tick.

This guarantees that every line of code in a single cycle sees exactly the same state — no race conditions by design.

```
Cyclic loop:
  [SNAPSHOT]  →  [EVALUATE (pure logic)]  →  [COMMIT]  →  [SLEEP]
     ↑                                           |
     └──────── Background Thread publishes ──────┘
```

## Applying This to C#

The `PlcEngine<TState>` implements this pattern:

- A background loader thread calls `engine.Publish(newState)` — protected by a short-lived lock.
- The engine loop snapshots `_liveState` at the very start of each cycle, then runs the pure `updateFn` against the frozen copy.
- No locks are held during the update logic.

For large datasets (30 k+ records), the snapshot is not a deep copy — it's a **reference swap** to a newly built `IndexedStore`. The snapshot is O(1) regardless of how many records are in the store.

## What "Snapshot" Actually Means

The word "snapshot" is easy to misunderstand. `PlcEngine<TState>` does **not** recursively clone the entire object graph of your application state.

What it actually does is:

- copy the top-level `TState` value into a local variable at the start of the scan
- run the cycle against that copied value
- publish the next value when the cycle completes

This is enough to make a scan deterministic **only if the data reachable from `TState` is itself immutable or treated as immutable**.

That distinction matters:

- If a field in `TState` is an `int`, `bool`, enum, or another immutable struct, the snapshot is truly frozen for the scan.
- If a field in `TState` points to a mutable `List<T>` or service object shared with another thread, the snapshot only copied the reference. Both threads still see the same mutable object.

In other words: `PlcEngine` freezes the **state value**, not an arbitrary mutable heap graph.

## How the IndexedStore Fits In

```csharp
// Background thread builds a new store when data changes
var newStore = currentStore.Save(updatedEquipment);
engine.Publish(new AppState { Equipment = newStore, ... });

// Cyclic loop - zero locks, zero race conditions
var snapshot = engine.Snapshot;          // O(1) reference read
var motor    = snapshot.Equipment        // O(log N) lookup
    .FindBy(EquipIdx.Serial, "SN-001");
var heavyItems = snapshot.Equipment      // O(log N) index scan
    .Where(EquipIdx.Weight, k => (double)k > 500.0)
    .And(e => e.IsActive)
    .ToList();
```

The store is immutable — once the cyclic loop holds a reference to a snapshot, the entire store (including all its indexes) cannot change. Background threads build a *new* store and swap the reference atomically.

This is why `IndexedStore` fits the PLC-style engine so well:

- the cyclic loop needs a stable read model for one full scan
- background refresh work can happen off to the side without blocking scan logic
- publishing fresh data becomes a single atomic swap instead of an in-place mutation

## Why This Fits This Context

This library exists for systems that behave like software PLCs:

- cyclic execution
- timing-sensitive control flow
- large read-mostly datasets such as equipment, users, and bills of lading
- a need for deterministic behaviour under concurrent background refresh

In that environment, the usual application-style approach of "just lock around writes" is weak:

- readers can still observe half-updated mutable graphs unless they also coordinate
- callbacks and timers can change state mid-scan
- unit tests become coupled to wall-clock time and thread scheduling

The snapshot-driven pattern fixes the actual problem. The scan becomes the owner of time, and published data becomes a point-in-time world image.

## Pros and Cons

### Pros

- **Deterministic scans**: one cycle sees one coherent world view.
- **Simple testing**: `Step()` can be exercised with fixed inputs and explicit `deltaTime`.
- **Minimal lock contention**: the lock is held only for short reads and writes of the live snapshot reference.
- **Scales to large read models**: when state holds immutable stores, snapshot cost is a reference copy rather than a bulk clone.
- **Cleaner design pressure**: timers, edge detection, and machine memory move into explicit state rather than hidden callbacks.

### Cons

- **More discipline required**: mutable shared objects inside state break the snapshot guarantee.
- **Update style changes**: producers must build replacement state and publish it, rather than mutating live structures in place.
- **Possible allocation/rebuild cost on write**: immutable or copy-on-write structures push more work to refresh/update paths.
- **Not a fit for every workload**: if your problem is dominated by constant in-place mutation of shared objects, this pattern can feel unnatural.

Those tradeoffs are appropriate here because the core workload is "read consistently every scan, refresh occasionally in the background," not "mutate a single shared graph continuously from many threads."

## Key Properties

| Property | Value |
|----------|-------|
| **Thread safety** | Snapshot reference read/write is lock-protected; logic runs lock-free |
| **Index lookup** | O(log N) via `ImmutableDictionary` |
| **Full iteration** | O(N) via `ImmutableArray` (cache-friendly contiguous memory) |
| **Mutation** | Returns new store — original is never modified |
| **Snapshot cost** | O(1) reference swap |
| **Persistence** | JSON serialise/deserialise with index rebuild on load |
| **Testing** | `PlcEngine.Step()` is a pure function — no threads, no `Task.Delay` needed |
