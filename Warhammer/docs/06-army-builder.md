# Army Builder — Design & Roadmap

## Goal

A standalone army list manager for WAP. User picks a faction and points target, adds and configures units, and exports the finished list as JSON. Full WAP composition rules are validated.

## Scope — v1

**In scope:**
- Single-faction lists (no allies)
- Full WAP percentage composition rules (Lords, Heroes, Core, Special, Rare)
- Character loadouts: equipment, mount, wizard lore, magic items
- Magic banners on units with standard bearers
- JSON export / import + browser LocalStorage autosave (single active list)
- Default points targets (1000 / 1500 / 2000 / 2500 / 3000) plus custom integer

**Out of scope for v1:**
- Allies / multi-faction lists
- Integration with the matchup or gauntlet simulators (can come later)
- Character-to-unit attachment (characters are standalone list entries in v1)
- Faction-specific composition quirks (e.g. Dwarf Slayers-as-Core conditions, OnG "largest block" rule). Baseline percentages only; quirks surface as warnings, not errors.
- Multiple saved lists (only one active list at a time)

## Data Foundation (already in place)

| Data | Location | What we use |
|---|---|---|
| Unit category | `factions/{f}.json` → `units[].category` | Lords / Heroes / Core / Special / Rare / CharacterMounts |
| Points cost | `units[].profiles[].points` | Per-model cost |
| Equipment options | `units[].options[]` | Already parsed |
| Character mounts | `category: "CHARACTER MOUNTS"` entries | Merge into character config |
| Magic item budgets | `options[]` with `type: "magic_items"` and `pointsLimit` | Budget enforcement |
| Magic items | `factions/{f}-extras.json` + `common-magic-items.json` | Categories: magic_weapon, magic_armour, talisman, arcane_item, enchanted_item, magic_standard |
| Lores | `factions/{f}.json` lore entries | Wizard lore dropdown |

## Composition Rules (WAP — confirmed)

### Category percentages

| Slot | Limit |
|---|---|
| Lords | max 25% |
| Heroes | max 25% |
| **Lords + Heroes combined** | **max 35%** |
| Core | **min 25%** |
| Special | max 50% |
| Rare | max 25% |
| Any single character or unit | max 25% |

### General
- At least one character (Lord or Hero) required. Acts as General.

### Per-army unit limits (`0-X`)
Some units have hard caps — `0-1 per army`, `0-2 per army`, etc. Parsed from unit JSON `notes` field. Enforced as errors.

### Duplicate limits for Special and Rare
Duplicate = same base unit type, regardless of size or optional equipment.

| Points | Special duplicates | Rare duplicates |
|---|---|---|
| 0–999 | 1 | 1 |
| 1000–1999 | 2 | 1 |
| 2000–2999 | 3 | 1 |
| 3000–3999 | 4 | 2 |
| 4000–4999 | 5 | 3 |
| each +1000 | +1 | +1 |

**Character mount caveat**: if a character's mount is a Monstrous Creature, Monster, Chariot, Shrine or War Machine available as a Special or Rare choice, the mount counts toward the duplicate limit for its category. v1 may imperfectly detect this intersection — surface as warning when ambiguous, error when clear.

## Domain Model

```csharp
// New
public record ArmyList
{
    public FactionKey Faction { get; init; }
    public int PointsTarget { get; init; }
    public string Name { get; init; } = "Untitled List";
    public List<UnitConfiguration> Units { get; init; } = new();
}

public record ValidationIssue(
    ValidationSeverity Severity,  // Error | Warning
    string Code,                   // e.g. "CORE_BELOW_MIN"
    string Message,
    UnitConfiguration? RelatedUnit = null);

public static class ArmyCompositionRules
{
    public const double LordsMaxPercent = 0.25;
    public const double HeroesMaxPercent = 0.25;
    public const double CharactersCombinedMaxPercent = 0.35;
    public const double CoreMinPercent = 0.25;
    public const double SpecialMaxPercent = 0.50;
    public const double RareMaxPercent = 0.25;

    // Duplicates allowed per Special/Rare unit type, keyed by points bracket.
    // (pts, specialDupes, rareDupes): 0-999 → 1/1, 1000-1999 → 2/1, 2000-2999 → 3/1,
    // 3000-3999 → 4/2, 4000-4999 → 5/3, then +1 each per +1000.
    public static (int SpecialDupes, int RareDupes) DuplicateLimits(int pointsTarget);
}

public class ArmyListValidator
{
    public List<ValidationIssue> Validate(ArmyList list);
}
```

Characters track mount + lore + magic items through extensions to existing `UnitConfiguration` (or via a nested record — TBD in phase 3).

## UI Flow

1. **Builder page** (`/builder`)
2. Select faction + points target (presets or custom)
3. Unit browser on the left — grouped by category, click to add
4. Active list on the right — each entry opens the existing `UnitConfigurator` for editing
5. Bottom panel: points bar per category + validation messages (errors in red, warnings in amber — neither blocks export today; see Open Questions)
6. Header actions: new / export / import / autosave indicator

## Persistence

**Export format** (example):
```json
{
  "schema": "wap-army-list/v1",
  "faction": "dwarfs",
  "pointsTarget": 2000,
  "name": "Thorgrim's Host",
  "units": [
    { "unitKey": "Lord", "modelCount": 1, "frontage": 1, "equipment": [...], "magicItems": [...], "mount": "Shieldbearers", "lore": null },
    ...
  ]
}
```

Autosave: browser LocalStorage under key `warhammer.armylist.active`. Overwrites on every change. No history, no multi-slot.

Import: file upload → validate schema → replace active list.

## Phases

### Phase 1 — Foundation (no UI)
- `ArmyList`, `ValidationIssue`, `ArmyCompositionRules` types
- `ArmyListValidator` service covering all percentage rules + general requirement
- xUnit tests covering each rule in isolation and a "clean list" happy path

### Phase 2 — Builder UI skeleton
- `/builder` route + page
- Faction + points pickers
- Unit browser grouped by category
- Active list with add / edit / duplicate / remove, reusing `UnitConfigurator`
- Points summary per category (bars showing used vs cap)
- Validation panel

### Phase 3 — Character loadouts
- Mount dropdown on character configs (sourced from faction's CharacterMounts)
- Wizard lore dropdown
- **Spell selection at army-creation time** (picks individual spells from chosen lore, subject to wizard level — store on character, surface at simulation time)
- Magic item budget indicator + cap enforcement (data is already on characters) — **done**, see
  [Magic Items](#magic-items) below

### Phase 4 — Magic banners
- Banner slot on units with Standard Bearer
- Source from `magic_standard` items (common + faction)
- Per-banner point caps (WAP typically limits banner cost per unit)

### Phase 5 — Persistence
- JSON export / import
- LocalStorage autosave
- Import validation (schema version, faction match, unknown units → warnings)

## Magic Items

Allowances come from `options[]` entries of type `magic_items`, whose `pointsLimit` is the
budget. An army book prints one options block for a page of entries, so an entry carries its
neighbours' allowances as well as its own; `appliesTo` records the entry a line named, and
`Unit.ResolveMagicItemAllowance` picks the right one (own name → unnamed → smallest).
A line offering upgrades with the items ("Quirks of Character and/or Magic Items up to a total
of 100 points") is one shared budget: `UnitConfiguration.MagicItemAllowanceSpent` counts the
faction upgrades picked under it as well as the items, for both the picker and the validator.
A `faction_upgrade` option with its own `pointsLimit` ("May take engineering runes up to 50
points") caps the picks taken through it at that limit, in the picker and as
`FACTION_UPGRADES_OVER_LIMIT` in the validator.

The picker itself only shows when an allowance resolved, so a mis-parsed allowance line is
invisible in the UI rather than obviously broken — `MagicItemAllowanceTests` asserts against
the shipped data that every line reading like an allowance parses as one.

Item effects are **not** derived from the item's description text. Each selection carries a
`UnitModifier` the user fills in by hand, and those feed the combat maths through
`UnitConfiguration.AllModifiers`. Only the mundane gear an item stands for comes from its
description (`MagicItemGear`): what a magic weapon counts as, whether it is a missile weapon, and
whether a magic armour is a light, medium or heavy suit or a shield, whose save then counts by
itself. A bonus typed into such an item's effect to stand for that armour now counts twice
(`MAGIC_ARMOUR_SAVE_TWICE`).

The Armoury window lays a character's items out as six slots, one per printed category
(`Armoury` and `ArmourySlot` in `Models/Domain/Armoury.cs`). In the Builder it opens from the
Armoury button on the unit row, beside General, BSB and F/C, and the expanded editor shows the
magic weapon and armour in its Weapons and Armour sections and lists the other items carried; the
Matchup and Gauntlet configurators open it with their own
"Open armoury" button. Who gets the button is `Armoury.UsesWindow`. A slot holds one item: equipping
into a filled slot replaces everything it holds, whose points count as freed, so the window
cannot raise `MAGIC_ITEM_CATEGORY_REPEATED`. A list saved by the old pickers may hold more: a
second item of one category, or a magic standard bought as an item. `Armoury.Slot` reports the
first as `Item` and the rest as `Extras` (the banner slot counts those stray standards after
`SelectedBanner`); `Clear` and `Equip` remove them all and `Remove` takes off a single one.
Items are matched by name and price, since one name can sit in two lists at two prices
(Warriors of Chaos: Berserker Sword at 10 and 30). The arcane slot is locked unless
`CanCarryArcaneItems`: a `wizard_upgrade` option (wap-v3 "May take an additional Wizard Level"
on an Arch Mage), a `magic` line stating a fixed level for this model ("A Lord of Change is a
Level 2 Wizard", as innate wizards without an upgrade have), options whose lowest level offered
is 2 or more (wap-v3 "A Skink Priest may be upgraded to Level 2 Wizard": the Priest is already
Level 1), or a taken option that buys a level ("Level 1 Wizard +35 points"). A model whose
`magic` line reads "who is a Wizard" or "that is a Wizard" (Daemon Prince, von Carstein,
Shadowdancer) opens the slot only once a level is bought, even where its levels are
`wizard_upgrade` options (WAR). A fixed level opens only the model the sentence names: every
word of its subject must be in the unit's name, so wap-v3 and WAR's "A Warlock Master is a
Level 3 Wizard", printed on the Warlock Engineer too, opens the Master but not the Engineer.
The banner slot opens where the banner picker always did, a standard bearer taken with a banner
allowance. It also opens on a WAR Battle Standard Bearer that has the `battle_standard` option
and whose own note grants a magic standard (or "magic banner", as the Slann Mage-Priest's
reads) with no points limit in addition to any other magic items
(`Unit.BattleStandardMagicStandard`, read from the note by the repository;
`UnitConfiguration.BattleStandardBannerOpen`): any magic standard fits, and its points count
toward the entry's cost but not against the magic item allowance. Taking the BSB off the
character (`UnitConfiguration.SetBattleStandardBearer`) drops that standard, and duplicating the
entry does not copy it. Otherwise the slot is locked with the reason: take the Standard Bearer
(the allowance is there but the model is not), the builder can't give the Battle Standard
Bearer a magic standard yet, only the BSB may carry one, or the character can't carry one at
all. "Not yet" covers every wap-v2 and wap-v3 BSB, and the WAR Bloodmaster and Crypt Ghast,
whose note caps their other items at 25 points while they carry a standard. No shipped unit has both a magic item allowance and a banner
allowance, so `Armoury.Slots` shows the banner box only where it can open, on the Battle
Standard Bearer (open, or locked "not yet"), or while it holds a standard (`Armoury.IsShown`);
other characters get the five item boxes. A locked slot still shows an item
a loaded list carries, so it can be removed, and the validator flags it. The profile the window
shows (`Armoury.Profile`) adds the stat bonuses only of the items the slot rules allow: a second
item of a category, an item in a locked slot and anything in the banner slot count for nothing.
A list holding runes (Dwarfs) keeps the old dropdown picker, since runes combine on one model —
see Dwarf runes below.

The window also buys the character's own gear (`Wargear` in `Models/Domain/Wargear.cs`). The
Weapon box's list opens with the options the editor puts under Weapons, the Armour box's with
those under Armour, as chips above the magic items, and a steel bar under the card's feet holds
the Mount options; a steel tag on the Weapon and Armour boxes names what was bought. These write
the same `SelectedUpgrades` the expanded editor's dropdowns do, so a pick in either shows in the
other, and wargear is paid from unit points, never from the allowance. Magic gear replaces bought
gear (`MagicItemGear` reads what a magic item counts as from its description;
`UnitConfiguration.FightingWeapon` and `EffectiveArmour` apply it): a model with a magic weapon
fights with it, and a close combat weapon it also bought is carried but not used; a magic suit
replaces any other suit and gives its own save; a magic shield is the model's one shield; other
magic armour (helms, cloaks) adds to what it wears. The window, and in the Builder the Weapons
and Armour sections of the expanded editor, which now show the slot's magic item with an
Armoury button that opens the window at that slot, name each bought piece left unused
(`Wargear.Unused`) with a button to drop it.

Validated by `ArmyListValidator`:

| Code | Severity | Rule |
|---|---|---|
| `MAGIC_ITEMS_NOT_ALLOWED` | Error | Items on an entry with no allowance |
| `MAGIC_ITEMS_OVER_BUDGET` | Error | Spend above the entry's allowance |
| `FACTION_UPGRADES_OVER_LIMIT` | Error | Upgrades above an option's own points limit (engineering runes) |
| `MAGIC_ITEM_CATEGORY_REPEATED` | Error | Two items from one *printed* category on one model |
| `ARCANE_ITEM_NOT_ALLOWED` | Error | Arcane item on an entry that is not a Wizard (`CanCarryArcaneItems`) |
| `MAGIC_STANDARD_AS_ITEM` | Error | Magic standard among the magic items rather than in the banner slot |
| `BANNER_NOT_ALLOWED` | Error | Magic standard on an entry that can't carry one, or whose Standard Bearer is not taken; an eligible WAR Battle Standard Bearer whose note grants a standard with no points limit may carry one |
| `BANNER_OVER_BUDGET` | Error | Standard above the unit's banner allowance |
| `MASTER_RUNE_REPEATED` | Error | Same master rune twice in the army |
| `DUPLICATE_MAGIC_ITEM` | Warning | Any other item carried twice in the army |
| `MAGIC_ARMOUR_SAVE_TWICE` | Warning | A magic suit or shield whose configured effect adds an armour save bonus on top of the save its armour now gives by itself |

Duplicates are a warning rather than an error because the books exempt some items and the
extracted item lists carry no flag saying which. Master runes are the exception — the rune
rules state flatly that none may be used more than once per army, so those are an error.

### Dwarf runes

The item lists hold eleven categories, not six: `dwarfs-extras.json` adds `weapon_rune`,
`armour_rune`, `talismanic_rune`, `banner_rune` and `engineering_rune` (157 items across both
systems), and they reach the picker like any other item. Runes answer to their own rules,
quoted in the data itself — the RULES OF THE RUNES text sits in `Banner Of Lost Holds`'
description:

> 1) No single item can have more than three runes. … 4) No master rune may be used more than
> once per army, and no more than one master rune can be inscribed on an item. 5) Apart from
> the master runes other runes can be combined as you wish.

(That is the wap-v2 numbering; wap-v3 drops the weapon-runes-on-hand-weapons clause and
renumbers, so its master rune rule is 3.)

So the one-per-model limit applies only to the six printed categories — see
`MagicItemCategories.HasOnePerModelLimit`. Applying it to runes raised a false error against a
legal Dwarf loadout in every faction list that carries runes.

**Not enforced**: rules 1 and 3, and the per-item half of rule 4, all count runes *per item*.
A selection is a flat list with no notion of which weapon or armour a rune is inscribed on, so
none of the three is checkable without modelling that. Dwarf loadouts therefore get less
validation than other factions': the army-wide master rune check is the only rune rule enforced.

## Open Questions / Risks

- **WAP percentages** documented above need user verification against the WAP rulebook PDF.
- **"Errors block export" (Phase 2, above) is not implemented.** `Builder.ExportList` serialises
  and downloads unconditionally; no code path anywhere consults issue severity before exporting.
  Validation is advisory — errors only colour a line red in the panel. Either wire the gate up or
  strike the claim.
- ~~**One item per category** is enforced as an error on the strength of the 8th-edition
  wording WAP inherits; worth confirming against the WAP magic items chapter.~~ **Corroborated**
  — the rune rules shipped in `dwarfs-extras.json` say "a runic item is no different from a
  magic item, and all the usual rules for magic items still apply", which only reads as a
  carve-out if the usual rules carry a per-category limit. Scoped to the six printed
  categories; see [Dwarf runes](#dwarf-runes).
- **The RULES OF THE RUNES chapter is mis-extracted** into `Banner Of Lost Holds`' description
  in both systems — the banner's own rule is the first three lines, the rest is the chapter.
  Same class as the trailing-page-banner artefact in the special rule parser. Needs an
  extractor fix, not a hand-edit.
- ~~**Composition-rules-in-code vs JSON**: starting in code for speed. If rules move or become faction-specific, promote to `wwwroot/data/composition-rules.json`.~~ **Done** — wap-v3 differs from wap-v2 (merged `Characters` section, no Lords/Heroes sub-caps), so the percentages now live in `wwwroot/data/{system}/composition.json` and a list may override each limit with either a percentage or a flat points figure.
- **0-1 per army detection**: requires scanning unit `notes` text for phrases like "0-1 per army". May need a structured field added during re-extraction.
- **Character mount points**: mount entries have their own profiles; need to ensure character total points correctly include mount cost.
