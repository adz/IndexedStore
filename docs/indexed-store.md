# IndexedStore — API Reference

## Concepts

### Primary Key

Every store has exactly one primary key, defined by the `idSelector` function passed to the constructor. This populates `ById`, which gives O(log N) access by the unique identifier.

### Secondary Indexes

Any number of additional indexes can be configured via `IndexDefinition<T, TIdxName>`. Each definition specifies:

- **Name** — an `enum` value that identifies the index. Using an enum prevents typos.
- **Selector** — a function `T -> object?` that extracts the index key from an item.
- **Strategy** — `Unique` (one item per key) or `NonUnique` (many items per key).

Indexes are built at construction time and updated incrementally on `Save`/`Delete`. A full rebuild only happens with `LoadBulk`.

---

## Setting Up a Store

```csharp
// 1. Define your item type
public record Equipment(string Id, string Serial, string Zone, double Weight, bool IsActive);

// 2. Define index names — using an enum prevents typos
public enum EquipIdx { Serial, Zone, Weight, Active }

// 3. Create the store
var store = new IndexedStore<Equipment, string, EquipIdx>(
    data: rawEquipment,
    idSelector: e => e.Id,
    indexDefs: [
        new(EquipIdx.Serial, e => e.Serial,   IndexStrategy.Unique),    // one item per serial
        new(EquipIdx.Zone,   e => e.Zone,     IndexStrategy.NonUnique), // many per zone
        new(EquipIdx.Weight, e => e.Weight,   IndexStrategy.NonUnique),
        new(EquipIdx.Active, e => e.IsActive, IndexStrategy.NonUnique),
    ]);
```

---

## Querying

### `FindBy` — Unique Lookup

Returns `LookupResult<T>`, a discriminated union.

```csharp
var result = store.FindBy(EquipIdx.Serial, "SN-001");

// Pattern-match the result
if (result.IsOk)
    Console.WriteLine(result.Value.Zone);
else
    Console.WriteLine($"Error: {result.Error}"); // NotFound | MultipleFound | StrategyMismatch

// Deconstruct
var (isOk, value, error) = store.FindBy(EquipIdx.Serial, "SN-001");
```

`FindBy` returns `LookupError.StrategyMismatch` if called on a `NonUnique` index.

### `Where` — Flexible Query (Deferred)

Returns a `StoreQuery<T,TId,TIdxName>` — a deferred, chainable query that implements `IEnumerable<T>`. Nothing executes until the query is enumerated.

```csharp
// Exact equality
var zoneA = store.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).ToList();

// Comparison (cast the boxed key to its actual type)
var heavy = store.Where(EquipIdx.Weight, k => (double)k > 500.0).ToList();

// Regex-style partial match
var zones = store.Where(EquipIdx.Zone, k => k.ToString()!.StartsWith("Zone_A")).ToList();

// Boolean index
var active = store.Where(EquipIdx.Active, k => (bool)k).ToList();
```

### Chaining Queries

The first `.Where` uses the index tree to narrow the candidate set. Subsequent `.Where` calls intersect within that set. `.And` adds item-level post-filters.

```csharp
var results = store
    .Where(EquipIdx.Zone,   k => k.Equals("Zone_A"))          // index: Zone_A subset
    .Where(EquipIdx.Active, k => (bool)k)                      // index: intersect active
    .And(e => e.Weight > 400.0)                                // post-filter: item level
    .OrderBy(e => e.Weight)                                    // LINQ: sort
    .ToList();
```

Queries are fully LINQ-compatible:

```csharp
var count   = store.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).Count();
var ids     = store.Where(EquipIdx.Active, k => (bool)k).Select(e => e.Id).ToList();
var any     = store.Where(EquipIdx.Zone, k => k.Equals("Zone_Z")).Any();
var ordered = store.Where(EquipIdx.Active, k => (bool)k).OrderBy(e => e.Weight).First();
```

### `GetAll`

Returns all items as `IEnumerable<T>` for full-set iteration.

```csharp
var all = store.GetAll().Where(e => e.Weight > 500).ToList();
```

---

## Mutation (Immutable Updates)

Every mutation method returns a **new** `IndexedStore`. The original is untouched — pass the new store to callers or publish it via `PlcEngine.Publish`.

### `Save` — Upsert

If the primary key already exists, the item is replaced in-place and all indexes are updated incrementally. If it is new, the item is appended.

```csharp
var updated = store.Save(new Equipment("M1", "SN-001", "Zone_X", 600.0, true));
// store.Items.Length == original; updated.Items.Length == original (replacement)
// store is unchanged; updated has the new value
```

### `Delete`

Removes by primary key. Returns the same store unchanged if the key does not exist.

```csharp
var smaller = store.Delete("M1");
// smaller.Items.Length == store.Items.Length - 1
```

### `LoadBulk`

Replaces all items and rebuilds all indexes from scratch. Use for initial loads or when data sources refresh entirely.

```csharp
var fresh = store.LoadBulk(newItems);
```

---

## Performance Characteristics

| Operation | Complexity | Notes |
|-----------|-----------|-------|
| `FindBy` | O(log N) | `ImmutableDictionary` tree lookup |
| `Where` (first filter) | O(K log N) | K = number of matching index keys |
| `Where` (subsequent) | O(K) | Intersection within already-narrowed set |
| `And` | O(K) | Item-level predicate on narrowed set |
| `GetAll` | O(N) | Iterates `ImmutableArray` |
| `Save` (update) | O(I log N) | I = index count |
| `Delete` | O(I log N) | I = index count |
| `LoadBulk` | O(N log N) | Full rebuild |
| Snapshot | O(1) | Reference assignment |

---

## Type Safety

Using an `enum` for index names means:

- The compiler catches any typos (`EquipIdx.Seria` won't compile).
- `FindBy` can enforce `Unique` strategy at runtime and return a typed error — no silent null returns.
- IDE auto-complete lists valid indexes for a specific store type.

---

## Nulls and Edge Cases

- If `Selector` returns `null` for an item, that item is skipped for that index (not indexed under a null key).
- `FindBy` with a null key returns `LookupError.NotFound`.
- `Where` with a predicate that matches nothing returns an empty `IEnumerable<T>`.
- `Delete` with a non-existent key returns the same store reference unchanged.
