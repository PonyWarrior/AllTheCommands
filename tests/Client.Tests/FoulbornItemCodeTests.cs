using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class FoulbornItemCodeTests
{
    static FbModInfo Mod(string id, int generation, params (int Min, int Max)[] stats) =>
        new(id, id, generation, 1, [], [1], [.. stats.Select((s, i) => new FbStatRange($"{id}_{i}", s.Min, s.Max))], [id], "test", 0);

    static readonly FbBaseInfo Plate = new("Metadata/Items/Armours/BodyArmours/BodyStr15", "Arena Plate", "Body Armour", "Body Armours", 1, 2, 3, true, []);

    const string Chest = """
        ATC:{"base":"Metadata/Items/Armours/BodyArmours/BodyStr15","rarity":"rare","ilvl":84,"quality":20,
        "states":["mirrored","Hunter","bogus"],"sockets":"BRG BRR",
        "mods":[{"id":"FireResist1","v":[25244],"f":true},{"id":"ColdResist1","v":[25244]},{"id":"Impl","s":"i","v":[1,2,3]},
                {"id":"Hybrid","v":[7]},{"id":"Unknown","v":[1]}]}
        """;

    [Fact]
    public void Parses_a_code_with_prefix_states_sockets_and_sections()
    {
        var code = FoulbornItemCode.Parse(Chest, out var error);
        Assert.Null(error);
        Assert.NotNull(code);
        Assert.Null(code.Unique);
        Assert.Equal(Plate.Id, code.BaseId);
        Assert.Equal(["mirrored", "hunter"], code.States);
        Assert.Equal("BRG BRR", code.Sockets);
        Assert.Equal(5, code.Mods.Count);
        Assert.True(code.Mods[0].Fractured);
        Assert.True(code.Mods[2].Implicit);
        Assert.Equal(25244, code.Mods[1].Values[0]);
    }

    [Fact]
    public void Refuses_text_that_is_not_a_code()
    {
        Assert.Null(FoulbornItemCode.Parse("hello", out var e1));
        Assert.NotNull(e1);
        Assert.Null(FoulbornItemCode.Parse("{\"rarity\":\"rare\"}", out var e2));
        Assert.Contains("unique", e2);
        Assert.Null(FoulbornItemCode.Parse("{\"base\":", out var e3));
        Assert.NotNull(e3);
    }

    [Fact]
    public void Apply_puts_the_codes_mods_on_the_draft_in_free_mode()
    {
        var code = FoulbornItemCode.Parse(Chest, out _)!;
        var draft = new FoulbornDraft();
        draft.StartBase(new FbBaseDetailResponse(1, Plate, [Mod("OwnImpl", 3, (1, 2))], 3, 3, null), new Random(1), 84);
        // The server found every id but "Unknown"; Hybrid has two stats, the code gives one.
        draft.ApplyCode(code, [Mod("FireResist1", 2, (6, 11)), Mod("ColdResist1", 2, (6, 11)), Mod("Impl", 3, (0, 9), (0, 9), (0, 9)),
            Mod("Hybrid", 1, (1, 5), (10, 20))]);
        Assert.True(draft.Free);
        Assert.Equal(4, draft.Mods.Count);
        Assert.DoesNotContain(draft.Mods, m => m.Info.Id == "OwnImpl");
        Assert.Equal([25244], draft.Mods[0].Values);
        Assert.True(draft.Mods[0].Fractured);
        Assert.True(draft.Mods[2].IsImplicit);
        Assert.Equal([7, 20], draft.Mods[3].Values);

        var spec = draft.ToSpec();
        Assert.True(spec.Free);
        Assert.Equal(20, spec.Quality);
        Assert.Equal(["mirrored", "hunter"], spec.States);
        Assert.Equal("BRG BRR", spec.Sockets);
    }

    [Fact]
    public void Export_then_import_gives_the_same_item()
    {
        var code = FoulbornItemCode.Parse(Chest, out _)!;
        var draft = new FoulbornDraft();
        draft.StartBase(new FbBaseDetailResponse(1, Plate, [], 3, 3, null), new Random(1), 84);
        var infos = new[] { Mod("FireResist1", 2, (6, 11)), Mod("ColdResist1", 2, (6, 11)), Mod("Impl", 3, (0, 9), (0, 9), (0, 9)),
            Mod("Hybrid", 1, (1, 5), (10, 20)) };
        draft.ApplyCode(code, infos);
        string written = draft.ToCode().Write();
        var again = FoulbornItemCode.Parse(written, out var error)!;
        Assert.Null(error);
        var copy = new FoulbornDraft();
        copy.StartBase(new FbBaseDetailResponse(1, Plate, [], 3, 3, null), new Random(1), 84);
        copy.ApplyCode(again, infos);
        Assert.Equal(draft.ToSpec().Mods.Select(m => (m.Id, m.Role, string.Join(",", m.Values), m.Fractured)),
            copy.ToSpec().Mods.Select(m => (m.Id, m.Role, string.Join(",", m.Values), m.Fractured)));
        Assert.Equal(draft.ToSpec().States, copy.ToSpec().States);
        Assert.Equal(draft.ToSpec().Sockets, copy.ToSpec().Sockets);
    }

    [Fact]
    public void A_unique_code_keeps_the_unique_name()
    {
        var code = FoulbornItemCode.Parse("""{"unique":"Choir of the Storm","mods":[{"id":"X","v":[2]}],"foulborn":true}""", out _)!;
        Assert.Equal("Choir of the Storm", code.Unique);
        Assert.Null(code.BaseId);
        Assert.True(code.Foulborn);
    }

    [Fact]
    public void A_pretty_printed_code_is_one_code()
    {
        string text = "ATC:{\n  \"base\": \"Metadata/Items/Rings/Ring1\",\n  \"rarity\": \"rare\",\n  \"mods\": [\n    {\"id\": \"Life\", \"v\": [5]}\n  ]\n}";
        var lines = FoulbornItemCode.Lines(text);
        Assert.Single(lines);
        Assert.NotNull(FoulbornItemCode.Parse(lines[0], out _));
    }

    [Fact]
    public void Only_slash_command_lines_are_commands()
    {
        string text = "/set_level 100\n// a comment\n/usr/local/bin\n  /gem Precision 21\nATC:{\"gem\":\"Precision\"}\n/";
        Assert.Equal(["/set_level 100", "/gem Precision 21"], FoulbornItemCode.Commands(text));
    }

    [Fact]
    public void Foulborn_off_survives_the_round_trip()
    {
        var code = new FoulbornItemCode(null, "Metadata/Items/Rings/Ring1", "rare", 86, 0, false, false, false, [], null,
            [new FoulbornItemCode.Mod("MutatedUniqueRing1", false, [5], false)]);
        Assert.False(FoulbornItemCode.Parse(code.Write(), out _)!.Foulborn);
    }

    [Fact]
    public void A_code_too_long_or_with_too_many_modifiers_is_refused()
    {
        string mods = string.Join(",", Enumerable.Range(0, FoulbornProtocol.MaxFreeSpecMods + 1).Select(i => $"{{\"id\":\"M{i}\",\"v\":[1]}}"));
        Assert.Null(FoulbornItemCode.Parse($"{{\"base\":\"b\",\"mods\":[{mods}]}}", out string? error));
        Assert.Contains("more than", error);
        Assert.Null(FoulbornItemCode.Parse("{\"base\":\"b\"" + new string(' ', FoulbornProtocol.MaxCodeLength) + "}", out error));
        Assert.Contains("longer than", error);
    }
}
