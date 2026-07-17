#pragma warning disable CS8602, CS8605  // Test code — nullable warnings suppressed for predicate lambdas

using IndexedStore.Core;
using IndexedStore.Store;

namespace IndexedStore.Tests.Store;

// ── Shared test models ──────────────────────────────────────────────────────

public record Equipment(string Id, string Serial, string Zone, double Weight, bool IsActive);

public enum EquipIdx { Serial, Zone, Weight, Active }

public static class EquipmentStore
{
    public static readonly IndexDefinition<Equipment, EquipIdx>[] DefaultIndexDefs =
    [
        new(EquipIdx.Serial, e => e.Serial,   IndexStrategy.Unique),
        new(EquipIdx.Zone,   e => e.Zone,     IndexStrategy.NonUnique),
        new(EquipIdx.Weight, e => e.Weight,   IndexStrategy.NonUnique),
        new(EquipIdx.Active, e => e.IsActive, IndexStrategy.NonUnique),
    ];

    public static IndexedStore<Equipment, string, EquipIdx> Create(IEnumerable<Equipment> items)
        => new(items, e => e.Id, DefaultIndexDefs);

    public static IndexedStore<Equipment, string, EquipIdx> Empty()
        => Create([]);

    public static List<Equipment> SampleData() =>
    [
        new("M1", "SN-001", "Zone_A", 550.5, true),
        new("M2", "SN-002", "Zone_B", 120.0, false),
        new("M3", "SN-003", "Zone_A", 800.0, true),
        new("M4", "SN-004", "Zone_C", 200.0, false),
        new("M5", "SN-005", "Zone_A", 450.0, true),
    ];
}
