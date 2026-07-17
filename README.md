# IndexedStore

An immutable, snapshot-safe in-memory indexed store for C#, with PLC-style cyclic-loop building blocks.

## Quick Start

```bash
dotnet build
dotnet test
```

## What's In The Box

| Component | Description |
|-----------|-------------|
| `IndexedStore<T,TId,TIdxName>` | Immutable store with configurable primary + secondary indexes |
| `StoreQuery<T,TId,TIdxName>` | Deferred, chainable query; full LINQ compatibility |
| `PlcEngine<TState>` | Snapshot-driven cyclic loop; `Step()` is pure for unit testing |
| `TimerBlock` | PLC-style on-delay timer — no callbacks, pure `deltaTime` accumulation |
| `EdgeDetector` | Rising/falling edge detection for one-shot events |
| `StateMachineBase<TState,TInput>` | Abstract base for CASE-statement state machines |
| `StoreJsonPersistence` | JSON save/load for any `IndexedStore` |

## Documentation

- [Overview](docs/overview.md) — Why this exists; the PLC Input Image pattern
- [Indexed Store API](docs/indexed-store.md) — Full API reference with examples
- [PLC Patterns](docs/plc-patterns.md) — TimerBlock, EdgeDetector, StateMachineBase, PlcEngine
- [Persistence](docs/persistence.md) — JSON save/load, startup patterns, large dataset notes
- [Testing Guide](docs/testing.md) — How to run and extend the test suite

## Project Structure

```
src/IndexedStore/
├── Core/          IndexStrategy, LookupError, LookupResult<T>, IndexDefinition<T,TIdxName>
├── Store/         IndexedStore<T,TId,TIdxName>, StoreQuery<T,TId,TIdxName>
├── Plc/           PlcEngine<TState>, TimerBlock, EdgeDetector, StateMachineBase<TState,TInput>
└── Persistence/   StoreJsonPersistence

tests/IndexedStore.Tests/
├── Store/         IndexedStoreTests, StoreQueryTests, PersistenceTests
└── Plc/           PlcEngineTests, TimerBlockTests, EdgeDetectorTests, StateMachineTests
```

## Test Results

```
Passed! - Failed: 0, Passed: 139, Skipped: 0, Total: 139
```
