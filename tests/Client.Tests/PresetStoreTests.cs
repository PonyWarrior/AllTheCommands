using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class PresetStoreTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "atc-presets-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    static FoulbornPreset Preset(string name)
    {
        var info = new FbModInfo("Orig0", "", 3, 1, ["life"], [2], [new FbStatRange("s", 1, 5)], ["+3 to s"], "u", 0);
        var spec = new FbSpec(FoulbornMode.Unique, "Test Unique", "", "unique", 80, 0, false,
            [new FbModChoice("MutX", FoulbornRole.Mutated, [3], 0)]);
        return new FoulbornPreset(name, spec, new FbUniqueInfo("Test Unique", "b", "B", "c", "C", 1), null, 1, 3, 3, [info], [info]);
    }

    [Fact]
    public void Save_reload_find_delete()
    {
        string path = Path.Combine(_dir, "presets.json");
        var store = new PresetStore(path);
        Assert.Empty(store.All);
        Assert.True(store.Save(Preset("b")));
        Assert.True(store.Save(Preset("a")));
        Assert.True(store.Save(Preset("A")));

        var reloaded = new PresetStore(path);
        Assert.Equal(["A", "b"], reloaded.All.Select(p => p.Name));
        var found = reloaded.Find("a")!;
        Assert.Equal("MutX", found.Spec.Mods[0].Id);
        Assert.Equal(FoulbornRole.Mutated, found.Spec.Mods[0].Role);
        Assert.Equal([3], found.Spec.Mods[0].Values);
        Assert.Equal("Orig0", found.Originals[0]!.Id);

        Assert.Equal("b (2)", reloaded.FreeName("b"));
        Assert.True(reloaded.Delete("b"));
        Assert.Single(new PresetStore(path).All);
    }

    [Fact]
    public void Corrupt_file_reports_error()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "bad.json");
        File.WriteAllText(path, "{ not json");
        var store = new PresetStore(path);
        Assert.Empty(store.All);
        Assert.NotNull(store.LastError);
    }
}
