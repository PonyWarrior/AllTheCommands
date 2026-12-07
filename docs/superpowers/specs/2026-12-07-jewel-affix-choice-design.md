# Choosing a unique jewel's affix in the roll editor

## Why
Some unique jewels roll which affix they have: Sublime Vision (1 of 17 aura mods), Watcher's Eye (2-3 from a big
pool), The Balance of Terror (2 curses), Bound By Destiny, and the variant jewels such as The Light of Meaning
(Life, Energy Shield, Mana, ...). The roll editor in the Jewels tab shows whatever the server's seeded roll gave,
so the player cannot get the affix they want. The Light of Meaning is always Life.

## Goal / non-goals
- Goal: on Unique Jewel and Radius Jewel, a roll row whose affix can vary is a drop-down of its possible affixes;
  picking one shows that affix's value boxes, and the jewel is built with the chosen affixes and values.
- Non-goal: new jewels, changes to LocalExile, changes to chat commands.
- Anti-goal: a jewel that could not drop (two copies of the same affix, an affix outside its pool).

## Approaches (picked: 3)
1. A second "Affix" lookup parameter scoped to the jewel. Reuses the search list; affixes sit apart from their rolls.
2. One list entry per affix ("Sublime Vision (Anger ...)"). Simplest; impossible for Watcher's Eye's combinations.
3. **Picked by the user:** a drop-down in each variable roll row. Most direct; needs a combo box per roll row.

## Design
- **Protocol (Shared):** `RollMod` gets `Options` (null = fixed): the alternatives for that row, each an id, its
  wording and its value ranges (`RollChoice(Id, Lines, Values)`). `RollsBuildRequest` gets `ModIds`: the chosen id
  per listed mod, in the same order as `Values`. Both new fields are optional, so an old peer still works.
- **Server (UniqueRollsGatewayHost.Describe):** a listed explicit mod gets options when
  - its id is in one of the definition's `RollGroups` -> that group's options with weight > 0, or
  - the jewel is in `RadiusJewelCatalogue` with `Variants` and the mod id is one of them -> those variants' mod ids
    (with the variant's fixed value when it has one).
  The current mod stays the default choice.
- **Server (BuildAsync):** for each listed mod, a chosen id different from the rolled one replaces it (a new mod of
  that id, values clamped to its own range). Refused: an id not in that row's options, or the same id twice.
- **Client (CommandDetailView):** each roll row gets a combo box (created in the row, like the parameter combos),
  shown instead of the label when the mod has options; items are the options' wording fitted to the width. Changing
  it rewrites that row's value boxes from the chosen option's ranges (empty = max as now). A tooltip on the row lists
  the chosen option's full text. Picking the same affix twice is refused before sending, with a message.

## Left to the builder
Exact combo width next to the value boxes, wording of messages, tests for the option matching and the duplicate
check (Shared/Client tests; the Gateway file is covered by the EntryCheck compile).
