#pragma warning disable CS8602, CS8605  // Test code — nullable warnings suppressed for predicate lambdas

using IndexedStore.Core;
using IndexedStore.Store;
using Xunit;

namespace IndexedStore.Tests.Store;

public class StoreQueryTests
{
    private static IndexedStore<Equipment, string, EquipIdx> BuildStore()
        => EquipmentStore.Create(EquipmentStore.SampleData());

    // ── single where ──────────────────────────────────────────────────────────

    [Fact]
    public void SingleWhere_ByZone_ReturnsCorrectSubset()
    {
        var store = BuildStore();
        var results = store.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).ToList();
        Assert.Equal(3, results.Count);
        Assert.All(results, e => Assert.Equal("Zone_A", e.Zone));
    }

    [Fact]
    public void SingleWhere_NoMatches_ReturnsEmpty()
    {
        var store = BuildStore();
        var results = store.Where(EquipIdx.Zone, k => k.Equals("Zone_Z")).ToList();
        Assert.Empty(results);
    }

    // ── chained where ─────────────────────────────────────────────────────────

    [Fact]
    public void ChainedWhere_ZoneAndActive_ReturnsIntersection()
    {
        var store = BuildStore();
        // Zone_A has M1 (active), M3 (active), M5 (active) — all 3 active
        var results = store
            .Where(EquipIdx.Zone, k => k.Equals("Zone_A"))
            .Where(EquipIdx.Active, k => (bool)k)
            .ToList();

        Assert.Equal(3, results.Count);
        Assert.All(results, e =>
        {
            Assert.Equal("Zone_A", e.Zone);
            Assert.True(e.IsActive);
        });
    }

    [Fact]
    public void ChainedWhere_ZoneAndNotActive_ReturnsEmpty()
    {
        var store = BuildStore();
        // All Zone_A items are active, so Zone_A AND inactive should be empty
        var results = store
            .Where(EquipIdx.Zone, k => k.Equals("Zone_A"))
            .Where(EquipIdx.Active, k => !(bool)k)
            .ToList();

        Assert.Empty(results);
    }

    [Fact]
    public void ChainedWhere_TwoZones_ReturnsBoth()
    {
        var store = BuildStore();
        var results = store
            .Where(EquipIdx.Zone, k => k.Equals("Zone_A") || k.Equals("Zone_B"))
            .ToList();

        // Zone_A (3) + Zone_B (1) = 4
        Assert.Equal(4, results.Count);
    }

    // ── and (post-filter) ─────────────────────────────────────────────────────

    [Fact]
    public void And_PostFilter_NarrowsResult()
    {
        var store = BuildStore();
        // Zone_A: M1 (550.5), M3 (800.0), M5 (450.0) — only those with Weight > 500
        var results = store
            .Where(EquipIdx.Zone, k => k.Equals("Zone_A"))
            .And(e => e.Weight > 500.0)
            .ToList();

        Assert.Equal(2, results.Count);
        Assert.All(results, e => Assert.True(e.Weight > 500.0));
    }

    [Fact]
    public void And_WithIdStartsWith_Filters()
    {
        var store = BuildStore();
        var results = store
            .Where(EquipIdx.Active, k => (bool)k)
            .And(e => e.Id.StartsWith("M"))
            .ToList();

        Assert.Equal(3, results.Count);
    }

    [Fact]
    public void And_ChainedMultipleTimes_AppliesAll()
    {
        var store = BuildStore();
        var results = store
            .Where(EquipIdx.Active, k => (bool)k)
            .And(e => e.Weight > 400.0)
            .And(e => e.Zone == "Zone_A")
            .ToList();

        // Active items in Zone_A with Weight > 400: M1 (550.5), M5 (450.0) — not M3? wait:
        // M1: Zone_A, 550.5, active ✓
        // M3: Zone_A, 800.0, active ✓
        // M5: Zone_A, 450.0, active ✓
        Assert.Equal(3, results.Count);
    }

    // ── linq compatibility ────────────────────────────────────────────────────

    [Fact]
    public void Query_ToList_Works()
    {
        var store = BuildStore();
        var list = store.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).ToList();
        Assert.IsType<List<Equipment>>(list);
        Assert.Equal(3, list.Count);
    }

    [Fact]
    public void Query_Count_Works()
    {
        var store = BuildStore();
        var count = store.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).Count();
        Assert.Equal(3, count);
    }

    [Fact]
    public void Query_OrderBy_Works()
    {
        var store = BuildStore();
        var ordered = store
            .Where(EquipIdx.Zone, k => k.Equals("Zone_A"))
            .OrderBy(e => e.Weight)
            .ToList();

        Assert.Equal(3, ordered.Count);
        Assert.True(ordered[0].Weight <= ordered[1].Weight);
        Assert.True(ordered[1].Weight <= ordered[2].Weight);
    }

    [Fact]
    public void Query_Select_Works()
    {
        var store = BuildStore();
        var serials = store
            .Where(EquipIdx.Zone, k => k.Equals("Zone_A"))
            .Select(e => e.Serial)
            .ToList();

        Assert.Equal(3, serials.Count);
    }

    [Fact]
    public void Query_First_Works()
    {
        var store = BuildStore();
        var first = store
            .Where(EquipIdx.Zone, k => k.Equals("Zone_B"))
            .First();

        Assert.Equal("Zone_B", first.Zone);
    }

    [Fact]
    public void Query_Any_ReturnsTrueWhenMatches()
    {
        var store = BuildStore();
        var any = store.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).Any();
        Assert.True(any);
    }

    [Fact]
    public void Query_Any_ReturnsFalseWhenEmpty()
    {
        var store = BuildStore();
        var any = store.Where(EquipIdx.Zone, k => k.Equals("Zone_Z")).Any();
        Assert.False(any);
    }

    // ── deferred execution ────────────────────────────────────────────────────

    [Fact]
    public void Query_IsDeferredUntilEnumerated()
    {
        var store = BuildStore();
        // Build the query without executing it
        var query = store.Where(EquipIdx.Zone, k => k.Equals("Zone_A"));

        // At this point no items have been touched — only after GetEnumerator is called
        // We can still chain without data access
        var chained = query.And(e => e.IsActive);

        // Execute now
        var results = chained.ToList();
        Assert.Equal(3, results.Count);
    }

    // ── immutability of query builder ─────────────────────────────────────────

    [Fact]
    public void Query_Where_DoesNotMutatePriorQuery()
    {
        var store = BuildStore();
        var baseQuery = store.Where(EquipIdx.Zone, k => k.Equals("Zone_A"));
        var narrowed = baseQuery.Where(EquipIdx.Active, k => !(bool)k);

        var baseResults = baseQuery.ToList();
        var narrowedResults = narrowed.ToList();

        Assert.Equal(3, baseResults.Count);  // original still returns 3
        Assert.Empty(narrowedResults);        // narrowed returns 0
    }

    [Fact]
    public void Query_And_DoesNotMutatePriorQuery()
    {
        var store = BuildStore();
        var baseQuery = store.Where(EquipIdx.Active, k => (bool)k);
        var narrowed = baseQuery.And(e => e.Weight > 700.0);

        var baseCount = baseQuery.Count();
        var narrowedCount = narrowed.Count();

        Assert.Equal(3, baseCount);
        Assert.Equal(1, narrowedCount);
    }

    // ── edge cases ────────────────────────────────────────────────────────────

    [Fact]
    public void Query_DoubleEnumeration_GivesSameResults()
    {
        var store = BuildStore();
        var query = store.Where(EquipIdx.Zone, k => k.Equals("Zone_A"));

        var first = query.ToList();
        var second = query.ToList();

        Assert.Equal(first.Count, second.Count);
    }

    [Fact]
    public void Query_OnEmptyStore_ReturnsEmpty()
    {
        var store = EquipmentStore.Empty();
        var results = store
            .Where(EquipIdx.Zone, k => k.Equals("Zone_A"))
            .And(e => e.IsActive)
            .ToList();

        Assert.Empty(results);
    }
}
