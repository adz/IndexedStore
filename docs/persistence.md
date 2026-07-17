# Persistence

## Overview

`IndexedStore` supports JSON-based persistence via the `StoreJsonPersistence` static class in the `IndexedStore.Persistence` namespace. Only the **raw items** are serialised to disk. Indexes are always rebuilt from the items on load — this means the file never contains stale index data.

## Saving

```csharp
using IndexedStore.Persistence;

// Synchronous
store.SaveToJson("/data/equipment.json");

// With custom serialiser options (e.g. camelCase)
var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
store.SaveToJson("/data/equipment.json", opts);

// Asynchronous
await store.SaveToJsonAsync("/data/equipment.json", ct: cancellationToken);
```

The file contains a plain JSON array of items:

```json
[
  { "Id": "M1", "Serial": "SN-001", "Zone": "Zone_A", "Weight": 550.5, "IsActive": true },
  { "Id": "M2", "Serial": "SN-002", "Zone": "Zone_B", "Weight": 120.0, "IsActive": false }
]
```

Saving twice to the same path overwrites the previous file — the last write wins.

## Loading

```csharp
var store = StoreJsonPersistence.LoadFromJson<Equipment, string, EquipIdx>(
    path: "/data/equipment.json",
    idSelector: e => e.Id,
    indexDefs: [
        new(EquipIdx.Serial, e => e.Serial,   IndexStrategy.Unique),
        new(EquipIdx.Zone,   e => e.Zone,     IndexStrategy.NonUnique),
        new(EquipIdx.Weight, e => e.Weight,   IndexStrategy.NonUnique),
        new(EquipIdx.Active, e => e.IsActive, IndexStrategy.NonUnique),
    ]);
```

The same index definitions used when the store was created should be passed on load. All indexes are rebuilt from the deserialised items in O(N log N).

### Asynchronous Load

```csharp
var store = await StoreJsonPersistence.LoadFromJsonAsync<Equipment, string, EquipIdx>(
    path: "/data/equipment.json",
    idSelector: e => e.Id,
    indexDefs: myIndexDefs,
    ct: cancellationToken);
```

## Error Handling

| Situation | Exception thrown |
|-----------|-----------------|
| Path is null | `ArgumentNullException` |
| Path is empty/whitespace | `ArgumentException` |
| File does not exist | `FileNotFoundException` |
| File is not valid JSON | `JsonException` |
| JSON root is not an array | `JsonException` |

## Startup Pattern

A typical startup sequence that loads persisted data and publishes it to a `PlcEngine`:

```csharp
// Load on startup
IndexedStore<Equipment, string, EquipIdx> store;
try
{
    store = StoreJsonPersistence.LoadFromJson<Equipment, string, EquipIdx>(
        path, e => e.Id, indexDefs);
}
catch (FileNotFoundException)
{
    store = new IndexedStore<Equipment, string, EquipIdx>([], e => e.Id, indexDefs);
}

// Publish to engine
engine.Publish(new AppState { Equipment = store });

// Background refresh loop
while (true)
{
    var fresh = await database.LoadEquipmentAsync();
    var newStore = engine.Snapshot.Equipment.LoadBulk(fresh);
    newStore.SaveToJson(path);      // persist before publishing
    engine.Publish(engine.Snapshot with { Equipment = newStore });
    await Task.Delay(TimeSpan.FromMinutes(5));
}
```

## Serialisation Notes

- Uses `System.Text.Json` — no third-party dependencies.
- Records and classes with public properties are serialised by default.
- If your item type has constructors, mark them with `[JsonConstructor]` or use a `record` type.
- Custom `JsonSerializerOptions` (e.g. `JsonNamingPolicy.CamelCase`) must be consistent between save and load, otherwise deserialisation will fail silently (properties won't map).

## Large Datasets

For 100,000 records the synchronous write path serialises to a string in memory before writing, which doubles the peak memory usage. Use `SaveToJsonAsync` / `LoadFromJsonAsync` for large datasets — they stream directly to/from a `FileStream`.

For very large datasets (> 1M records), consider writing a custom persistence layer that uses a binary format (e.g. `System.IO.Pipelines` + MessagePack) to avoid JSON overhead.
