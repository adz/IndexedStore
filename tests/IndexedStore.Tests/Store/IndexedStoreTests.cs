#pragma warning disable CS8602, CS8605  // Test code — nullable warnings suppressed for predicate lambdas

using IndexedStore.Core;
using IndexedStore.Store;
using Xunit;

namespace IndexedStore.Tests.Store;

// ── Empty store ──────────────────────────────────────────────────────────────

public class EmptyStoreTests
{
    private readonly IndexedStore<Equipment, string, EquipIdx> _store = EquipmentStore.Empty();

    [Fact] public void Items_IsEmpty() => Assert.Empty(_store.Items);
    [Fact] public void ById_IsEmpty() => Assert.Empty(_store.ById);
    [Fact] public void GetAll_IsEmpty() => Assert.Empty(_store.GetAll());

    [Fact]
    public void FindBy_OnEmptyStore_ReturnsNotFound()
    {
        var result = _store.FindBy(EquipIdx.Serial, "SN-001");
        Assert.False(result.IsOk);
        Assert.Equal(LookupError.NotFound, result.Error);
    }

    [Fact]
    public void Where_OnEmptyStore_ReturnsEmptySequence()
    {
        var result = _store.Where(EquipIdx.Zone, _ => true).ToList();
        Assert.Empty(result);
    }
}

// ── Construction ─────────────────────────────────────────────────────────────

public class ConstructionTests
{
    [Fact]
    public void ItemCount_MatchesInputData()
    {
        var store = EquipmentStore.Create(EquipmentStore.SampleData());
        Assert.Equal(5, store.Items.Length);
    }

    [Fact]
    public void ById_ContainsAllItems()
    {
        var store = EquipmentStore.Create(EquipmentStore.SampleData());
        Assert.Equal(5, store.ById.Count);
        Assert.True(store.ById.ContainsKey("M1"));
        Assert.True(store.ById.ContainsKey("M5"));
    }

    [Fact]
    public void Constructor_ThrowsOnNullData()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new IndexedStore<Equipment, string, EquipIdx>(
                null!, e => e.Id, []));
    }

    [Fact]
    public void Constructor_ThrowsOnNullIdSelector()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new IndexedStore<Equipment, string, EquipIdx>(
                [], null!, []));
    }
}

// ── FindBy ───────────────────────────────────────────────────────────────────

public class FindByTests
{
    private readonly IndexedStore<Equipment, string, EquipIdx> _store =
        EquipmentStore.Create(EquipmentStore.SampleData());

    [Fact]
    public void FindBy_UniqueIndex_ReturnsCorrectItem()
    {
        var result = _store.FindBy(EquipIdx.Serial, "SN-001");
        Assert.True(result.IsOk);
        Assert.Equal("M1", result.Value.Id);
    }

    [Fact]
    public void FindBy_UniqueIndex_NotFound_ReturnsNotFound()
    {
        var result = _store.FindBy(EquipIdx.Serial, "NONEXISTENT");
        Assert.False(result.IsOk);
        Assert.Equal(LookupError.NotFound, result.Error);
    }

    [Fact]
    public void FindBy_NonUniqueIndex_ReturnsStrategyMismatch()
    {
        var result = _store.FindBy(EquipIdx.Zone, "Zone_A");
        Assert.False(result.IsOk);
        Assert.Equal(LookupError.StrategyMismatch, result.Error);
    }

    [Fact]
    public void FindBy_NonUniqueIndex_Active_ReturnsStrategyMismatch()
    {
        var result = _store.FindBy(EquipIdx.Active, true);
        Assert.False(result.IsOk);
        Assert.Equal(LookupError.StrategyMismatch, result.Error);
    }

    [Fact]
    public void FindBy_NullKey_ReturnsNotFound()
    {
        var result = _store.FindBy(EquipIdx.Serial, null);
        Assert.False(result.IsOk);
        Assert.Equal(LookupError.NotFound, result.Error);
    }

    [Fact]
    public void FindBy_Deconstruct_WorksOnSuccess()
    {
        var (isOk, value, _) = _store.FindBy(EquipIdx.Serial, "SN-003");
        Assert.True(isOk);
        Assert.Equal("M3", value!.Id);
    }

    [Fact]
    public void FindBy_Deconstruct_WorksOnError()
    {
        var (isOk, _, error) = _store.FindBy(EquipIdx.Serial, "MISSING");
        Assert.False(isOk);
        Assert.Equal(LookupError.NotFound, error);
    }

    [Fact]
    public void FindBy_Value_ThrowsWhenError()
    {
        var result = _store.FindBy(EquipIdx.Serial, "MISSING");
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void FindBy_Error_ThrowsWhenSuccess()
    {
        var result = _store.FindBy(EquipIdx.Serial, "SN-001");
        Assert.Throws<InvalidOperationException>(() => result.Error);
    }

    [Fact]
    public void FindBy_MultipleFound_WhenDuplicateKeysInData()
    {
        // Force duplicate serials to trigger MultipleFound path
        var data = new[]
        {
            new Equipment("X1", "DUP", "Z", 1.0, true),
            new Equipment("X2", "DUP", "Z", 1.0, true),
        };
        var store = EquipmentStore.Create(data);
        var result = store.FindBy(EquipIdx.Serial, "DUP");
        Assert.False(result.IsOk);
        Assert.Equal(LookupError.MultipleFound, result.Error);
    }
}

// ── Where ─────────────────────────────────────────────────────────────────────

public class WhereTests
{
    private readonly IndexedStore<Equipment, string, EquipIdx> _store =
        EquipmentStore.Create(EquipmentStore.SampleData());

    [Fact]
    public void Where_ExactEquality_ReturnsMatchingItems()
    {
        var results = _store.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).ToList();
        Assert.Equal(3, results.Count);
        Assert.All(results, e => Assert.Equal("Zone_A", e.Zone));
    }

    [Fact]
    public void Where_NoMatch_ReturnsEmpty()
    {
        var results = _store.Where(EquipIdx.Zone, k => k.Equals("Zone_Z")).ToList();
        Assert.Empty(results);
    }

    [Fact]
    public void Where_RegexLikePattern_ReturnsMatches()
    {
        var results = _store
            .Where(EquipIdx.Zone, k => k.ToString()!.StartsWith("Zone_A"))
            .ToList();
        Assert.Equal(3, results.Count);
    }

    [Fact]
    public void Where_GreaterThan_ReturnsHeavyItems()
    {
        var results = _store
            .Where(EquipIdx.Weight, k => (double)k > 500.0)
            .ToList();
        Assert.Equal(2, results.Count);
        Assert.All(results, e => Assert.True(e.Weight > 500.0));
    }

    [Fact]
    public void Where_LessThan_ReturnsLightItems()
    {
        var results = _store
            .Where(EquipIdx.Weight, k => (double)k < 300.0)
            .ToList();
        Assert.Equal(2, results.Count);
        Assert.All(results, e => Assert.True(e.Weight < 300.0));
    }

    [Fact]
    public void Where_BooleanIndex_ReturnsActiveItems()
    {
        var results = _store.Where(EquipIdx.Active, k => (bool)k).ToList();
        Assert.Equal(3, results.Count);
        Assert.All(results, e => Assert.True(e.IsActive));
    }

    [Fact]
    public void Where_BooleanIndex_ReturnsInactiveItems()
    {
        var results = _store.Where(EquipIdx.Active, k => !(bool)k).ToList();
        Assert.Equal(2, results.Count);
        Assert.All(results, e => Assert.False(e.IsActive));
    }

    [Fact]
    public void Where_PredicateAlwaysTrue_ReturnsAllItems()
    {
        var results = _store.Where(EquipIdx.Zone, _ => true).ToList();
        Assert.Equal(5, results.Count);
    }

    [Fact]
    public void Where_IsLinqCompatible_OrderBy()
    {
        var ordered = _store
            .Where(EquipIdx.Active, k => (bool)k)
            .OrderBy(e => e.Weight)
            .ToList();
        Assert.Equal(3, ordered.Count);
        Assert.True(ordered[0].Weight <= ordered[1].Weight);
    }

    [Fact]
    public void Where_IsLinqCompatible_Select()
    {
        var ids = _store
            .Where(EquipIdx.Zone, k => k.Equals("Zone_B"))
            .Select(e => e.Id)
            .ToList();
        Assert.Single(ids);
        Assert.Equal("M2", ids[0]);
    }
}

// ── Save ──────────────────────────────────────────────────────────────────────

public class SaveTests
{
    private readonly IndexedStore<Equipment, string, EquipIdx> _store =
        EquipmentStore.Create(EquipmentStore.SampleData());

    [Fact]
    public void Save_NewItem_IncreasesCount()
    {
        var newItem = new Equipment("M99", "SN-099", "Zone_D", 300.0, true);
        var updated = _store.Save(newItem);
        Assert.Equal(6, updated.Items.Length);
    }

    [Fact]
    public void Save_NewItem_AppearsInById()
    {
        var newItem = new Equipment("M99", "SN-099", "Zone_D", 300.0, true);
        var updated = _store.Save(newItem);
        Assert.True(updated.ById.ContainsKey("M99"));
    }

    [Fact]
    public void Save_NewItem_AppearsInSecondaryIndex()
    {
        var newItem = new Equipment("M99", "SN-099", "Zone_D", 300.0, true);
        var updated = _store.Save(newItem);
        var result = updated.FindBy(EquipIdx.Serial, "SN-099");
        Assert.True(result.IsOk);
        Assert.Equal("M99", result.Value.Id);
    }

    [Fact]
    public void Save_ExistingItem_DoesNotIncreaseCount()
    {
        var updated = _store.Save(new Equipment("M1", "SN-001", "Zone_A", 999.0, false));
        Assert.Equal(5, updated.Items.Length);
    }

    [Fact]
    public void Save_ExistingItem_UpdatesValue()
    {
        var updated = _store.Save(new Equipment("M1", "SN-001", "Zone_A", 999.0, false));
        var result = updated.FindBy(EquipIdx.Serial, "SN-001");
        Assert.True(result.IsOk);
        Assert.Equal(999.0, result.Value.Weight);
        Assert.False(result.Value.IsActive);
    }

    [Fact]
    public void Save_ExistingItem_UpdatesSecondaryIndex_OldKeyRemoved()
    {
        // M1 was in Zone_A — change its zone
        var updated = _store.Save(new Equipment("M1", "SN-001", "Zone_X", 550.5, true));
        var zoneA = updated.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).ToList();
        Assert.DoesNotContain(zoneA, e => e.Id == "M1");
    }

    [Fact]
    public void Save_ExistingItem_UpdatesSecondaryIndex_NewKeyAdded()
    {
        var updated = _store.Save(new Equipment("M1", "SN-001", "Zone_X", 550.5, true));
        var zoneX = updated.Where(EquipIdx.Zone, k => k.Equals("Zone_X")).ToList();
        Assert.Contains(zoneX, e => e.Id == "M1");
    }

    [Fact]
    public void Save_DoesNotMutateOriginalStore()
    {
        var newItem = new Equipment("M99", "SN-099", "Zone_D", 300.0, true);
        _ = _store.Save(newItem);
        Assert.Equal(5, _store.Items.Length);
        Assert.False(_store.ById.ContainsKey("M99"));
    }

    [Fact]
    public void Save_ThrowsOnNull()
        => Assert.Throws<ArgumentNullException>(() => _store.Save(null!));
}

// ── Delete ────────────────────────────────────────────────────────────────────

public class DeleteTests
{
    private readonly IndexedStore<Equipment, string, EquipIdx> _store =
        EquipmentStore.Create(EquipmentStore.SampleData());

    [Fact]
    public void Delete_ExistingItem_DecreasesCount()
    {
        var updated = _store.Delete("M1");
        Assert.Equal(4, updated.Items.Length);
    }

    [Fact]
    public void Delete_ExistingItem_NotInById()
    {
        var updated = _store.Delete("M1");
        Assert.False(updated.ById.ContainsKey("M1"));
    }

    [Fact]
    public void Delete_ExistingItem_RemovedFromSecondaryIndex()
    {
        var updated = _store.Delete("M1");
        var result = updated.FindBy(EquipIdx.Serial, "SN-001");
        Assert.False(result.IsOk);
        Assert.Equal(LookupError.NotFound, result.Error);
    }

    [Fact]
    public void Delete_NonExistentId_ReturnsSameStore()
    {
        var updated = _store.Delete("NONEXISTENT");
        Assert.Equal(5, updated.Items.Length);
    }

    [Fact]
    public void Delete_DoesNotMutateOriginalStore()
    {
        _ = _store.Delete("M1");
        Assert.Equal(5, _store.Items.Length);
        Assert.True(_store.ById.ContainsKey("M1"));
    }

    [Fact]
    public void Delete_LastItemInGroup_RemovesGroupFromIndex()
    {
        // Zone_B has only M2
        var updated = _store.Delete("M2");
        var zoneB = updated.Where(EquipIdx.Zone, k => k.Equals("Zone_B")).ToList();
        Assert.Empty(zoneB);
    }
}

// ── LoadBulk ──────────────────────────────────────────────────────────────────

public class LoadBulkTests
{
    [Fact]
    public void LoadBulk_ReplacesAllItems()
    {
        var store = EquipmentStore.Create(EquipmentStore.SampleData());
        var newData = new[] { new Equipment("A1", "SA-001", "Zone_A", 1.0, true) };

        var replaced = store.LoadBulk(newData);
        Assert.Single(replaced.Items);
        Assert.True(replaced.ById.ContainsKey("A1"));
        Assert.False(replaced.ById.ContainsKey("M1"));
    }

    [Fact]
    public void LoadBulk_WithEmpty_ClearsStore()
    {
        var store = EquipmentStore.Create(EquipmentStore.SampleData());
        var empty = store.LoadBulk([]);
        Assert.Empty(empty.Items);
    }

    [Fact]
    public void LoadBulk_RebuildsIndexes()
    {
        var store = EquipmentStore.Create(EquipmentStore.SampleData());
        var newData = new[] { new Equipment("B1", "SB-001", "Zone_B", 99.0, false) };

        var replaced = store.LoadBulk(newData);
        var found = replaced.FindBy(EquipIdx.Serial, "SB-001");
        Assert.True(found.IsOk);
        Assert.Equal("B1", found.Value.Id);
    }
}

// ── GetAll ────────────────────────────────────────────────────────────────────

public class GetAllTests
{
    [Fact]
    public void GetAll_ReturnsAllItems()
    {
        var store = EquipmentStore.Create(EquipmentStore.SampleData());
        Assert.Equal(5, store.GetAll().Count());
    }

    [Fact]
    public void GetAll_IsLinqCompatible()
    {
        var store = EquipmentStore.Create(EquipmentStore.SampleData());
        var heavy = store.GetAll().Where(e => e.Weight > 500).ToList();
        Assert.Equal(2, heavy.Count);
    }
}
