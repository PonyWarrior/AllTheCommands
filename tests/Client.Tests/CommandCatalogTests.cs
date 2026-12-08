using System.Text.RegularExpressions;
using DualMod.AllTheCommands.Client.GmCommands;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed partial class CommandCatalogTests
{
    [Fact]
    public void Warnings_fit_beside_the_parameters_they_share_space_with()
    {
        int width = TextFit.Chars(CommandDetailView.ParamInputWidth, TextFit.Small);
        foreach (string name in CommandCatalog.DescribedNames)
        {
            CommandEntry entry = CommandCatalog.Describe(new CommandInfo(name, "/" + name, []));
            if (entry.Warning is not { } warning) continue;
            Assert.True(entry.Params.Count <= CommandMeta.MaxParamsWithWarning, $"/{name} has a warning and {entry.Params.Count} parameters");
            Assert.DoesNotContain("...", string.Join(" ", UsageText.Wrap(warning, width, 5)));
        }
    }

    [Fact]
    public void Atlas_points_explains_its_invalid_atlas_error()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("atlas_points", "/atlas_points [<n>]", []));
        Assert.Contains("Atlas invalid", entry.Warning);
        Assert.True(entry.Destructive);
    }

    [Fact]
    public void Atlas_complete_is_a_character_command_that_completes_the_whole_atlas_by_default()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("atlas_complete", "/atlas_complete <map name or AtlasNode id | all>", []));
        Assert.Equal(CommandCatalog.Character, entry.Category);
        Assert.Equal("Complete Atlas", entry.Title);
        Assert.Equal("all", Assert.Single(entry.Params).Default);
    }

    [Theory]
    [InlineData("atlas_reset", true)]
    [InlineData("atlas_unlock", false)]
    [InlineData("voidstones", false)]
    [InlineData("atlas_all", false)]
    public void Atlas_module_commands_are_character_commands(string name, bool destructive)
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo(name, "/" + name, []));
        Assert.Equal(CommandCatalog.Character, entry.Category);
        Assert.Empty(entry.Params);
        Assert.Equal(destructive, entry.Destructive);
    }

    [Fact]
    public void Unknown_command_is_listed_under_other_with_its_explanation()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("brand_new", "/brand_new <x> (dev: does something new)", []));
        Assert.Equal(CommandCatalog.Other, entry.Category);
        Assert.Equal("Brand New", entry.Title);
        Assert.Equal("Does something new.", entry.Description);
        Assert.Single(entry.Params);
        Assert.Equal(ParamKind.Text, entry.Params[0].Kind);
        Assert.False(entry.Params[0].Optional);
    }

    [Fact]
    public void Unknown_command_with_an_argument_kind_gets_a_lookup()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("find_npc", "/find_npc <npc>", ["npc"]));
        Assert.Equal(ParamKind.Lookup, entry.Params[0].Kind);
        Assert.Equal("npc", entry.Params[0].LookupKind);
    }

    [Fact]
    public void Unknown_command_without_arguments_has_no_parameters()
    {
        Assert.Empty(CommandCatalog.Describe(new CommandInfo("ping", "/ping (pong)", [])).Params);
    }

    [Fact]
    public void Build_orders_by_category_then_title()
    {
        var entries = CommandCatalog.Build(
        [
            new CommandInfo("zzz_unknown", "/zzz_unknown", []),
            new CommandInfo("item", "/item <name>", ["item"]),
            new CommandInfo("set_level", "/set_level <1 to 100>", []),
            new CommandInfo("add_xp", "/add_xp <amount>", []),
        ]);
        Assert.Equal(["add_xp", "set_level", "item", "zzz_unknown"], entries.Select(e => e.Name));
    }

    [Fact]
    public void Search_matches_every_word_in_name_title_category_or_description()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("spawn_mob", "/spawn_mob <name>", ["monster"]));
        Assert.True(entry.Matches("spawn"));
        Assert.True(entry.Matches("/spawn_mob"));
        Assert.True(entry.Matches("monster friendly"));
        Assert.False(entry.Matches("monster gold"));
    }

    [Fact]
    public void Usage_text_helpers()
    {
        const string usage = "/goto <area id or name> [seed] (dev: change area as if through an area transition)";
        Assert.Equal("/goto <area id or name> [seed]", UsageText.ShortUsage(usage));
        Assert.Equal("Change area as if through an area transition.", UsageText.Explanation(usage));
        Assert.Equal("Add XP", UsageText.TitleFromName("add_xp"));
        Assert.Equal(["one two", "three..."], UsageText.Wrap("one two three four five", 9, 2));
    }

    /// <summary>Every hand-described name is a command the GM Commands mod really registers. Runs against a
    /// LocalExile-Mods checkout next to this repository (skipped when there is none).</summary>
    [Fact]
    public void Described_commands_exist_in_gm_commands_source()
    {
        string? root = FindUp("LocalExile-Mods");
        if (root is null) return;
        string server = Path.Combine(root, "mods", "gm-commands", "Server");
        if (!Directory.Exists(server)) return;

        var registered = Directory.EnumerateFiles(server, "*.cs")
            .SelectMany(f => AddRegex().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // The Atlas module's commands the window also offers are registered by the server core, not gm-commands, and
        // /voidstones by this mod itself.
        registered.UnionWith(AllTheCommandsProtocol.AtlasCommands);
        registered.Add(AllTheCommandsProtocol.VoidstonesCommand);
        registered.Add(AllTheCommandsProtocol.AtlasAllCommand);

        var missing = CommandCatalog.DescribedNames.Where(n => !registered.Contains(n)).ToList();
        Assert.True(missing.Count == 0, $"Not registered by gm-commands: {string.Join(", ", missing)}");
    }

    private static string? FindUp(string sibling)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, sibling);
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }

    [Fact]
    public void Previews_are_on_a_commands_sole_parameter_and_fit_the_server_limit()
    {
        foreach (string name in CommandCatalog.DescribedNames)
        {
            CommandEntry entry = CommandCatalog.Describe(new CommandInfo(name, "/" + name, []));
            int total = entry.Params.Sum(p => p.Kind == ParamKind.Choice ? 0 : p.MaxLength + 1);
            Assert.True(total <= AllTheCommandsProtocol.MaxArgumentsLength, $"/{name} can send {total} characters");
            if (!entry.Params.Any(p => p.Preview)) continue;
            Assert.Single(entry.Params);
            Assert.Null(entry.Warning);
            Assert.Null(entry.Params[0].LookupKind);
        }
    }

    [Fact]
    public void Give_crafted_item_takes_a_long_json_with_a_preview()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("item_give", "/item_give <json>", []));
        ParamSpec json = Assert.Single(entry.Params);
        Assert.True(json.Preview);
        Assert.Equal(CommandCatalog.ItemJsonMaxLength, json.MaxLength);
        Assert.True(json.MaxLength > ParamSpec.DefaultMaxLength);
    }

    [Fact]
    public void Preview_lines_hold_a_full_item_json()
    {
        int perLine = TextFit.Chars(CommandDetailView.PreviewLineWidth, TextFit.Small);
        Assert.True(perLine * CommandDetailView.PreviewLines >= CommandCatalog.ItemJsonMaxLength);
    }

    [GeneratedRegex("""\.Add\("([a-z_]+)",""")]
    private static partial Regex AddRegex();
}
