#pragma warning disable CS8602, CS8605  // Test code — nullable warnings suppressed for predicate lambdas

using System.Text.Json;
using IndexedStore.Core;
using IndexedStore.Persistence;
using IndexedStore.Store;
using Xunit;

namespace IndexedStore.Tests.Store;

public class PersistenceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"IndexedStore_Tests_{Guid.NewGuid()}");
    private readonly List<string> _files = [];

    public PersistenceTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        foreach (var f in _files)
            if (File.Exists(f)) File.Delete(f);
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private string TempFile(string name)
    {
        var path = Path.Combine(_tempDir, name);
        _files.Add(path);
        return path;
    }

    private static IndexedStore<Equipment, string, EquipIdx> BuildStore()
        => EquipmentStore.Create(EquipmentStore.SampleData());

    private static IndexedStore<Equipment, string, EquipIdx> Load(string path, JsonSerializerOptions? opts = null)
        => StoreJsonPersistence.LoadFromJson(
            path,
            e => e.Id,
            [
                new IndexDefinition<Equipment, EquipIdx>(EquipIdx.Serial, e => e.Serial,   IndexStrategy.Unique),
                new IndexDefinition<Equipment, EquipIdx>(EquipIdx.Zone,   e => e.Zone,     IndexStrategy.NonUnique),
                new IndexDefinition<Equipment, EquipIdx>(EquipIdx.Weight, e => e.Weight,   IndexStrategy.NonUnique),
                new IndexDefinition<Equipment, EquipIdx>(EquipIdx.Active, e => e.IsActive, IndexStrategy.NonUnique),
            ],
            opts);

    // ── round-trip ────────────────────────────────────────────────────────────

    [Fact]
    public void SaveAndLoad_RoundTrip_SameItemCount()
    {
        var store = BuildStore();
        var path = TempFile("store.json");
        store.SaveToJson(path);

        var loaded = Load(path);
        Assert.Equal(store.Items.Length, loaded.Items.Length);
    }

    [Fact]
    public void SaveAndLoad_RoundTrip_AllItemsPresent()
    {
        var store = BuildStore();
        var path = TempFile("store_items.json");
        store.SaveToJson(path);

        var loaded = Load(path);
        foreach (var original in store.Items)
        {
            Assert.True(loaded.ById.ContainsKey(original.Id));
            var fromLoaded = loaded.ById[original.Id];
            Assert.Equal(original.Serial, fromLoaded.Serial);
            Assert.Equal(original.Zone, fromLoaded.Zone);
            Assert.Equal(original.Weight, fromLoaded.Weight);
            Assert.Equal(original.IsActive, fromLoaded.IsActive);
        }
    }

    [Fact]
    public void SaveAndLoad_RoundTrip_IndexesRebult()
    {
        var store = BuildStore();
        var path = TempFile("store_idx.json");
        store.SaveToJson(path);

        var loaded = Load(path);
        var result = loaded.FindBy(EquipIdx.Serial, "SN-001");
        Assert.True(result.IsOk);
        Assert.Equal("M1", result.Value.Id);
    }

    [Fact]
    public void SaveAndLoad_RoundTrip_SecondaryIndexCorrect()
    {
        var store = BuildStore();
        var path = TempFile("store_secondary.json");
        store.SaveToJson(path);

        var loaded = Load(path);
        var zoneA = loaded.Where(EquipIdx.Zone, k => k.Equals("Zone_A")).ToList();
        Assert.Equal(3, zoneA.Count);
    }

    // ── overwrite ─────────────────────────────────────────────────────────────

    [Fact]
    public void Save_Twice_SecondSaveWins()
    {
        var store = BuildStore();
        var path = TempFile("store_overwrite.json");

        store.SaveToJson(path);

        var updated = store.Save(new Equipment("M99", "SN-099", "Zone_D", 1.0, true));
        updated.SaveToJson(path);

        var loaded = Load(path);
        Assert.Equal(6, loaded.Items.Length);
        Assert.True(loaded.ById.ContainsKey("M99"));
    }

    // ── error cases ───────────────────────────────────────────────────────────

    [Fact]
    public void LoadFromJson_NonExistentPath_ThrowsFileNotFoundException()
    {
        var path = TempFile("doesnotexist.json");
        // Don't create the file — just use the path
        Assert.Throws<FileNotFoundException>(() => Load(path));
    }

    [Fact]
    public void LoadFromJson_InvalidJson_ThrowsJsonException()
    {
        var path = TempFile("bad.json");
        File.WriteAllText(path, "this is not json { }broken[");
        Assert.Throws<JsonException>(() => Load(path));
    }

    [Fact]
    public void SaveToJson_ThrowsOnNullPath()
    {
        var store = BuildStore();
        // ArgumentNullException (subtype of ArgumentException) is thrown for null
        Assert.Throws<ArgumentNullException>(() => store.SaveToJson(null!));
    }

    [Fact]
    public void SaveToJson_ThrowsOnEmptyPath()
    {
        var store = BuildStore();
        Assert.Throws<ArgumentException>(() => store.SaveToJson(string.Empty));
    }

    [Fact]
    public void LoadFromJson_ThrowsOnNullPath()
    {
        // ArgumentNullException (subtype of ArgumentException) is thrown for null
        Assert.Throws<ArgumentNullException>(() => Load(null!));
    }

    // ── empty store ───────────────────────────────────────────────────────────

    [Fact]
    public void Save_EmptyStore_ProducesValidJsonFile()
    {
        var store = EquipmentStore.Empty();
        var path = TempFile("empty.json");
        store.SaveToJson(path);

        Assert.True(File.Exists(path));
        var loaded = Load(path);
        Assert.Empty(loaded.Items);
    }

    // ── custom options ────────────────────────────────────────────────────────

    [Fact]
    public async Task SaveAndLoadAsync_RoundTrip_SameItemCount()
    {
        var store = BuildStore();
        var path = TempFile("store_async.json");

        await store.SaveToJsonAsync(path);

        var loaded = await StoreJsonPersistence.LoadFromJsonAsync(
            path,
            e => e.Id,
            [
                new IndexDefinition<Equipment, EquipIdx>(EquipIdx.Serial, e => e.Serial,   IndexStrategy.Unique),
                new IndexDefinition<Equipment, EquipIdx>(EquipIdx.Zone,   e => e.Zone,     IndexStrategy.NonUnique),
                new IndexDefinition<Equipment, EquipIdx>(EquipIdx.Weight, e => e.Weight,   IndexStrategy.NonUnique),
                new IndexDefinition<Equipment, EquipIdx>(EquipIdx.Active, e => e.IsActive, IndexStrategy.NonUnique),
            ]);

        Assert.Equal(store.Items.Length, loaded.Items.Length);
    }

    [Fact]
    public void SaveAndLoad_WithCamelCaseOptions_RoundTrips()
    {
        var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var store = BuildStore();
        var path = TempFile("store_camel.json");

        store.SaveToJson(path, opts);
        var loaded = Load(path, opts);

        Assert.Equal(store.Items.Length, loaded.Items.Length);
    }
}
