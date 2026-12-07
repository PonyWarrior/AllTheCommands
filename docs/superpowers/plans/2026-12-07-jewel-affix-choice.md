# Jewel Affix Choice Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** In the Jewels tab roll editor, a roll row whose affix can vary becomes a drop-down of its possible affixes, and the jewel is built with the chosen affixes and values.

**Architecture:** The server's rolls description gains per-row alternatives (from the unique's roll groups or the radius jewel's variants); the client shows them in a combo box per roll row and sends the chosen mod ids with the values; the server swaps the rolled mods for the chosen ones after validating them with a shared helper.

**Tech Stack:** C# / .NET 10, LECE client SDK (IComboBox), LocalExile Gateway (compiled by ModHost; checked by tools/EntryCheck), xunit.

**Spec:** `docs/superpowers/specs/2026-12-07-jewel-affix-choice-design.md`

## Global Constraints

- New protocol fields are optional (default null) so an old client or server still works.
- No changes to LocalExile, LECE or chat commands.
- A built jewel never has an affix outside its row's options nor the same affix twice.
- Build commands need `-p:LeceRoot=D:/LocalExile-ClientExtender`; EntryCheck also needs `-p:LocalExileGatewayBin=D:/LocalExile-src/src/GameServer.Gateway/bin/Debug/net10.0`.
- `TreatWarningsAsErrors` is on.

## Review Focus

- Watcher's Eye: three rows share one pool; picking the same affix in two rows must be refused (client message and server refusal) — tests in Task 1.
- A request whose `ModIds` count differs from the listed mods ("The modifiers changed; pick the unique again.") — test in Task 1.
- A `ModIds` entry that is null or equal to the rolled id means "keep" — test in Task 1.
- Switching the affix in a row must reset that row's value boxes to the new affix's ranges, never keep the old numbers — checked in the in-game step of Task 3.
- An option whose mod is missing from the client data/wording: the server words it via Mods; a mod it cannot find is left out of the options, never sent as an empty line — covered by Task 2 code (EntryCheck compile) and the in-game step.

---

### Task 1: Protocol fields and the shared choice rules

**Files:**
- Modify: `src/Shared/AllTheCommandsMessages.cs` (RollMod, RollsBuildRequest)
- Create: `src/Shared/RollChoices.cs`
- Test: `tests/Server.Tests/RollChoicesTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record RollChoice(string Id, IReadOnlyList<string> Lines, IReadOnlyList<RollValue> Values);`
  - `RollMod(string Id, string Section, IReadOnlyList<string> Lines, IReadOnlyList<RollValue> Values, IReadOnlyList<RollChoice>? Options = null)`
  - `RollsBuildRequest(int RequestId, string Unique, IReadOnlyList<IReadOnlyList<int>> Values, IReadOnlyList<string?>? ModIds = null)`
  - `public static class RollChoices` in namespace `DualMod.AllTheCommands.Shared`:
    - `static IReadOnlyList<string>? PoolOf(string modId, IEnumerable<IReadOnlyList<string>> pools)` — the first pool containing `modId` (ordinal), else null.
    - `static string? Validate(IReadOnlyList<string> rolled, IReadOnlyList<string?>? chosen, IReadOnlyList<IReadOnlyList<string>?> options)` — null when valid; error text otherwise.
    - `static IReadOnlyList<string> Effective(IReadOnlyList<string> rolled, IReadOnlyList<string?>? chosen)` — chosen id where non-null, else rolled.

- [ ] **Step 1: Write the failing tests** (`RollChoicesTests`)

```csharp
[Fact] public void PoolOf_finds_the_pool_holding_the_mod() =>
    Assert.Equal(["a", "b"], RollChoices.PoolOf("b", [["x"], ["a", "b"]]));
[Fact] public void PoolOf_is_null_for_a_fixed_mod() => Assert.Null(RollChoices.PoolOf("z", [["a"]]));
[Fact] public void Null_or_same_choice_keeps_the_rolled_mod() =>
    Assert.Null(RollChoices.Validate(["a", "fixed"], [null, "fixed"], [["a", "b"], null]));
[Fact] public void Choice_outside_its_rows_options_is_refused() =>
    Assert.NotNull(RollChoices.Validate(["a"], ["c"], [["a", "b"]]));
[Fact] public void Changing_a_fixed_row_is_refused() =>
    Assert.NotNull(RollChoices.Validate(["fixed"], ["other"], [null]));
[Fact] public void Same_affix_twice_is_refused() =>
    Assert.Contains("twice", RollChoices.Validate(["a", "b"], ["b", null], [["a", "b"], ["a", "b"]]));
[Fact] public void Count_mismatch_is_refused() =>
    Assert.NotNull(RollChoices.Validate(["a", "b"], ["a"], [["a", "b"], ["a", "b"]]));
[Fact] public void No_choices_is_valid() => Assert.Null(RollChoices.Validate(["a"], null, [["a", "b"]]));
[Fact] public void Effective_mixes_chosen_and_rolled() =>
    Assert.Equal(["b", "x"], RollChoices.Effective(["a", "x"], ["b", null]));
```

- [ ] **Step 2: Run** `dotnet test tests/Server.Tests -p:LeceRoot=D:/LocalExile-ClientExtender --filter RollChoicesTests` — Expected: build FAIL (RollChoices not defined).
- [ ] **Step 3: Implement** the records and `RollChoices` as in Interfaces. Duplicate error text: `"<id> is chosen twice."`; count mismatch: `"The modifiers changed; pick the unique again."`.
- [ ] **Step 4: Run** the same command — Expected: 9 passed. Then `dotnet test AllTheCommands.slnx -p:LeceRoot=D:/LocalExile-ClientExtender` — all pass.
- [ ] **Step 5: Commit** `git commit -m "Add affix options to the roll protocol and the shared choice rules"`

### Task 2: Server — list the options and build with the chosen affixes

**Files:**
- Modify: `src/Server/FoulbornGatewayHost.cs` (add a public wording helper on `FoulbornGameCatalog`)
- Modify: `src/Server/UniqueRollsGatewayHost.cs` (Describe, BuildAsync)

**Interfaces:**
- Consumes: Task 1 records and `RollChoices`.
- Produces: `public FbModInfo? Word(string modId, string source)` on `FoulbornGameCatalog` — the mod by id worded with `Info(mod, mod.RangeAt, source)`; null when `_items.Mods.ById` misses.

- [ ] **Step 1: Describe** — after building `mods`, find the definition (`Game.UniquesFor(player).Find(request.Unique)`) and the pools: each `definition.RollGroups` entry's options with weight > 0 (`Weights[i]`, missing = 1), plus, when `RadiusJewelCatalogue.Find(request.Unique)` has `Variants`, the variants' `ModId`s as one pool. For each explicit `RollMod` whose `Id` has `RollChoices.PoolOf(...)`, set `Options` = each pool id worded by `catalog.Word` (skip nulls) as `RollChoice(id, lines, values)`; a variant with a fixed `Value` gets that value as Min = Max = Value. Keep the rolled mod as one of the options.
- [ ] **Step 2: BuildAsync** — compute the same per-listed-mod option lists (null for implicits and fixed rows), call `RollChoices.Validate(listedIds, request.ModIds, options)` and `Fail` with its text. For a listed mod whose effective id differs, replace it with `new ItemMod(ModSection.Explicit, row.Hash, values)` where `row = items.Mods.ById(id)`, values from `request.Values[k]` clamped to `row.RangeAt(i)` (or the variant's fixed Value). Put the pool-building in one private static method used by both: `static List<IReadOnlyList<string>> Pools(UniqueCatalog.Definition definition, string unique)`.
- [ ] **Step 3: Verify** `dotnet build tools/EntryCheck/EntryCheck.csproj -p:LeceRoot=D:/LocalExile-ClientExtender -p:LocalExileGatewayBin=D:/LocalExile-src/src/GameServer.Gateway/bin/Debug/net10.0` — Expected: 0 errors.
- [ ] **Step 4: Commit** `git commit -m "Offer and build the chosen affix of a rolling unique jewel"`

### Task 3: Client — a drop-down per variable roll row

**Files:**
- Modify: `src/Client/GmCommands/CommandDetailView.cs`
- Modify: `src/Client/Net/CommandClient.cs` (`BuildRolls` gains `IReadOnlyList<string?>? modIds`)

**Interfaces:**
- Consumes: `RollMod.Options`, `RollsBuildRequest.ModIds`, `RollChoices.Validate`.

- [ ] **Step 1: Combo per row** — in the constructor create `context.Game.Ui.CreateComboBox(_rollRows[i].Row, $"roll_choice_{i}")` at the label's position, width `RollLabelWidth` (or `RollOneBoxLabelWidth` with one box; `RollFullWidth` with none), height 32; store it on `RollRow` (`Combo`) with `Chosen` (index into Options, -1 = none). Hide it in `ClearRolls`.
- [ ] **Step 2: Fill** — in `OnRollsReceived`, a mod with `Options` shows the combo instead of the label: items = each option's lines joined with " / ", fitted with `TextFit.Fit(..., width - 24f, TextFit.Small)`; select the option whose Id equals the mod's Id. Factor the box layout into `ShowValues(RollRow row, IReadOnlyList<RollValue> values)` so `SelectionChanged` re-lays that row's boxes from the chosen option's values (boxes reset to the option's start values).
- [ ] **Step 3: Send** — `ChosenRolls` reads values against the chosen option's ranges, and returns `ModIds` (chosen option id per mod, null for rows without options); before sending, `RollChoices.Validate` with the options' ids, showing its text as a warning. `RollTooltip` shows the chosen option's lines and ranges.
- [ ] **Step 4: Verify** `dotnet test AllTheCommands.slnx -p:LeceRoot=D:/LocalExile-ClientExtender` — all pass; EntryCheck build 0 errors.
- [ ] **Step 5: In game** (user): Sublime Vision lists 17 affixes, switching one changes the value box, the built jewel has it; The Light of Meaning offers Energy Shield/Mana etc.; Watcher's Eye refuses the same affix twice.
- [ ] **Step 6: Commit** `git commit -m "Choose a unique jewel's affix in the roll editor"`; bump the mod version in `mod.json` alongside the other 1.2.x bump if PR #8 is still open.
