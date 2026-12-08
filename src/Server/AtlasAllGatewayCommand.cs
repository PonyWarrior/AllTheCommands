#nullable enable
// /atlas_all: every source of Atlas Passive Skill Points at once. Compiled by LocalExile's ModHost against the live
// Gateway, like AllTheCommandsLocalExileEntry.cs.
//
// The Atlas module counts its points (AtlasModule.ExpectedAtlasPassivePoints) from the bonus-completed maps (normal,
// unique, Nightmare) and from league quest flags: one per consumed Atlas Book of Skill (QuestItems "skill_book" rows,
// their __col3; the six pinnacle bosses' give 1 point, the three memory bosses' 2) and one per completed Maven
// Invitation (MavenFights __col3). This sets those flags (Game.SetLeagueQuestFlags, saved for the league), then runs the
// Atlas module's own /atlas_complete all, which completes every map and recomputes, saves and sends the points.
// The books' Atlas respec points (+2 each, given only when a book is right-clicked) are not granted.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Modding;

public static class AtlasAllGatewayCommand
{
    public const string Usage = "/atlas_all (dev: every Atlas map, the Atlas Books of Skill and the Maven Invitations completed, with their Atlas passive points, saved)";

    private const string SkillBookPrefix = "Metadata/Items/QuestItems/SkillBooks/AtlasSkillBook";

    public static IDisposable Register(string owner) =>
        GameEvents.Command(owner, AllTheCommandsProtocol.AtlasAllCommand, Usage, (player, _) => RunAsync(player));

    private static async Task RunAsync(Player player)
    {
        List<int> books = SkillBookFlags(), maven = MavenInvitationFlags();
        var have = player.Character.LeagueQuestFlags;
        List<int> missing = [.. books.Concat(maven).Distinct().Where(f => !have.Contains(f))];
        if (missing.Count > 0)
            await Game.SetLeagueQuestFlags(player, missing);

        // The Atlas module's own command: every map completed, then the points recomputed from maps and flags and sent.
        bool handled = await Program.Commands(player).RunAsync("/atlas_complete all");

        string text = $"Atlas: {books.Count} Atlas Books of Skill and {maven.Count} Maven Invitations completed ({missing.Count} new)"
            + (handled ? ", every map completed." : "; /atlas_complete is not loaded, so the maps and points were not updated.");
        await player.Commands!.Reply(text);
    }

    private static List<int> SkillBookFlags()
    {
        var flags = new List<int>();
        if (!ClientTables.Has("QuestItems") || !ClientTables.Has("BaseItemTypes")) return flags;
        var baseItems = ClientTables.Table("BaseItemTypes");
        foreach (var row in ClientTables.Table("QuestItems"))
        {
            if (!string.Equals(row.TextOrNull("Script"), "skill_book", StringComparison.OrdinalIgnoreCase)) continue;
            if (row.IntOrNull("Item") is not int item || item < 0 || item >= baseItems.Count) continue;
            if (!(baseItems[item].Text("Id") ?? "").StartsWith(SkillBookPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (row.IntOrNull("__col3") is int flag and > 0 and < 0x777 && !flags.Contains(flag)) flags.Add(flag);
        }
        return flags;
    }

    private static List<int> MavenInvitationFlags()
    {
        var flags = new List<int>();
        if (!ClientTables.Has("MavenFights")) return flags;
        foreach (var row in ClientTables.Table("MavenFights"))
            if (row.IntOrNull("__col3") is int flag and > 0 and < 0x777 && !flags.Contains(flag)) flags.Add(flag);
        return flags;
    }
}
