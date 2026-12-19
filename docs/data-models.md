# Data Models

## JSON Data Files

### core-rules.json

WAP 9th Edition core combat rules. Loaded by `CoreRulesService`.

```
closeCombatToHit.table    — 10x10 int[][] (WS 1-10 vs WS 1-10)
toWound.table             — 10x10 int[][] (S 1-10 vs T 1-10)
armourSaves.strengthModifiers — {"S3": 0, "S4": -1, "S5": -2, ...}
weapons.closeCombat       — {key: WeaponEntry} (handWeapon, spear, greatWeapon, etc.)
weapons.missile           — {key: WeaponEntry} (bow, crossbow, etc.)
armour                    — {key: ArmourEntry} (lightArmour, heavyArmour, shield, etc.)
commonSpecialRules        — {key: SpecialRuleEntry} (killing-blow, hatred, etc.)
troopTypes                — {key: TroopTypeEntry}
```

### {faction}.json

Unit roster per army. Loaded by `FactionDataService`.

```json
{
  "factionName": "Lizardmen",
  "units": [{
    "name": "Saurus Warriors",
    "category": "Core",
    "profiles": [
      {"name": "Saurus Warrior", "M": 4, "WS": 3, "BS": 0, "S": 4, "T": 4, "W": 1, "I": 1, "A": 2, "Ld": 8, "points": 13}
    ],
    "troopType": "Infantry (Lizardman, Saurus)",
    "baseSize": "25x25 or 30x30",
    "equipment": "Hand weapon, shield",
    "options": [
      {"type": "equipment", "action": "add", "choices": [{"name": "spear", "points": 1, "perModel": true}], "raw": "May take spears +1 point/model"},
      {"type": "command", "role": "Leader", "points": 5, "raw": "May upgrade one Saurus Warrior to a Leader +5 points"},
      {"type": "command", "role": "Musician", "points": 5, "raw": "May upgrade one Saurus Warrior to a Musician +5 points"},
      {"type": "command", "role": "Standard Bearer", "points": 10, "raw": "May upgrade one Saurus Warrior to a Standard Bearer +10 points"}
    ],
    "specialRules": "Cold-blooded, Predatory Fighter, Natural Armour (5+)",
    "unitSize": "10+",
    "pointsCost": 13
  }]
}
```

**Multi-profile units** (e.g. cavalry, characters on mounts) have multiple entries in `profiles`. The primary profile has `points`; the mount profile does not.

**Options** can be either simple strings or structured objects with `type`, `raw`, `choices` fields. The `OptionsListConverter` normalises both to `List<string>`.

### {faction}-extras.json

Army rules, magic items, lores. Currently loaded but not used in combat simulation.

---

## C# Model Mapping

### JSON -> C# (Models/Json/)

| JSON File | C# Record | Key Fields |
|-----------|-----------|------------|
| core-rules.json | `CoreRulesData` | `CloseCombatToHit`, `ToWound`, `ArmourSaves`, `Weapons`, `Armour` |
| {faction}.json | `FactionData` | `FactionName`, `Units: List<UnitEntry>` |
| — | `UnitEntry` | `Name`, `Category`, `Profiles`, `TroopType`, `Equipment`, `Options`, `SpecialRules` |
| — | `ProfileEntry` | `Name`, `M/WS/BS/S/T/W/I/A/Ld` (nullable int), `Points` |
| {faction}-extras.json | `FactionExtrasData` | `ArmySpecialRules`, `MagicItems`, `LoresOfMagic`, `FactionUpgrades` |

### Custom JSON Converters

| Converter | Purpose |
|-----------|---------|
| `NullableIntConverter` | Parses stat values: numbers, `"*"`, `"-"`, whitespace -> `int?` |
| `OptionsListConverter` | Normalises `string[]` or `object[]` options to `List<string>` |

### Domain Models (Models/Domain/)

| Model | Built From | Purpose |
|-------|-----------|---------|
| `UnitConfiguration` | `UnitEntry` | User config + computed combat stats (attacks, strength, armour save, ranks, points) |
| `ParsedSpecialRules` | `UnitEntry.SpecialRules` string | 32 typed properties for combat rules |
| `ParsedWeaponRules` | `special-rules` + `marks` + `notes` of core-rules.json weapons | Weapon modifiers (initiative, extra attacks, MB, FiER, parry) |
| `TroopTypeInfo` | `UnitEntry.TroopType` string | Base type enum + combat properties (rank width, support attacks, unit strength) |

### ParsedSpecialRules — All 32 Properties

**Offensive:** KillingBlow, HeroicKillingBlow, PoisonedAttacks, FlamingAttacks, IceAttacks, LightningAttacks, MagicalAttacks, IgnoresArmourSaves, ArmourPiercing(int), Hatred, Frenzy, DevastatingCharge, MightyBlow(int), AlwaysStrikesFirst, AlwaysStrikesLast, MultipleWounds(int), MultipleWoundsRoll(string), FightInExtraRanks(int)

**Defensive:** NaturalArmour(int), WardSave(int), Regeneration(int), Parry(int), Ethereal, Flammable

**Impact/Stomp:** ImpactHits(int), ImpactHitsRoll(string), Stomp(int), StompRoll(string), RandomAttacks(int), RandomAttacksRoll(string)

**Morale:** Fear, Terror, Stubborn, Unbreakable, Unstable, ColdBlooded

### TroopTypeInfo — Key Properties by Type

WAR's figures, from core-rules.json's `troop-types` as `GameDataRepository` reads them into
`TroopTypeRules` and `TroopTypeInfo`. Each `BaseTroopType` maps to one type by name; any other
name in an entry's `troopType`, Large Infantry among them, parses as Infantry.

| Base Type | `ranks` (Min Rank Width) | Supporting attacks: rider / mount / no split | Unit Strength | Split Profile | Line of Sight | Granted rules |
|-----------|-----|-----|-----|-----|-----|-----|
| Infantry | 5 | 1 / 0 / 1 | 1 | No | 1 | — |
| Monstrous Infantry | 3 | 3 / 0 / 3 | 2 | No | 2 | Fear |
| Cavalry | 5 | 1 / 0 / 1 | 2 | Yes | 2 | — |
| Monstrous Cavalry | 3 | 1 / 0 / 3 | 3 | Yes | 3 | Fear |
| Swarms | 3 | 5 / 0 / 5 | 3 | No | 0 | Expendable, Independent, Unstable, Vanguard |
| War Beasts | 5 | 1 / 0 / 1 | 1 | No | 1 | Expendable, Independent, Vanguard |
| Monstrous Beasts | 3 | 3 / 0 / 3 | 2 | No | 2 | Fear, Independent |
| Monstrous Creature | none (1) | 0 / 0 / 0 | 4, plus riders | Ridden | 3, ridden 4 | Independent, Stomp (D3), Terror |
| Monster | none (1) | 0 / 0 / 0 | 2 per Wound, plus riders | Ridden | 5 | Independent, Stomp (D6), Terror |
| Chariot | 3 | 0 / 0 / 0 | 1 per Wound, plus crew | Yes | 2 | Impact Hits (D6) |
| Shrine | none (1) | 0 / 0 / 0 | 1 per Wound | Yes | 1 | — |
| War Machine | none (1) | 0 / 0 / 0 | 1 per crew | Yes | 1 | Cumbersome, Move or Fire |

- `ranks`: models wide for a complete rank (`MinRankWidth`, the default frontage), and the
  models an incomplete rear rank needs to count as complete: 27 Infantry seven wide form four
  ranks (`UnitConfiguration.CompleteRanks`, which the rank bonus and Steadfast count). A unit
  narrower than that, a lone character at frontage 1 among them, has no rank bonus and no ranks
  for Steadfast. Null ("none") means the type forms no ranks (`FormsRanks` false): no rank bonus,
  no ranks for Steadfast, and a frontage of 1. A unit in Lance Formation counts its ranks with
  Monstrous Cavalry's width instead (`TroopTypeInfo.LanceFormationRankWidth`).
- Supporting attacks: a bare number in the file is the rider's and the no-split figure alike; an
  object gives `rider`, `mount` and `without-split-profile`; null (no section) is 0 throughout.
  `MaxSupportingAttacks` is the rider's, `MountSupportingAttacks` the mount's (0 in every WAR type),
  `NonSplitSupportingAttacks` a model's of the type without a split profile.
- Unit Strength (`UnitStrengthPerModel`): a value, or a factor per starting Wound (the larger of
  rider and fighting mount) or per crew (one crew counted); plus riders adds 1 when the second
  profile fights. Plus crew, purchased crew and mounts, is not modelled.
- Line of Sight: the ridden value applies when the second profile fights; it decides what a Stomp reaches.
- Granted rules: merged into `UnitConfiguration.UnitRules`; an entry's own rule of the same name replaces its type's.

Ridden: only when the entry names a `mount` or `crew`, or when either profile has neither T nor W (one
model in two profiles, Ku'gath and his Palanquin). Whether a unit's second profile fights, and as
its mount or its crew, is `UnitConfiguration.ResolveMountRole`; `Unit.Mount` is set exactly when it does.
An entry that names `drawnBy` but no crew rides a second profile with T or W as its mount (Settra's
Chariot of the Gods); one without either is the beasts that draw the priced body, its crew (a Beer
Cart's Draft Pony). Where the entry names a crew and the priced body's WS and A are "–", the crew fights in
the body's place (`UnitConfiguration.CrewFightsAsRider`, `FighterProfile`, `FighterRules`).
`UnitConfiguration.ScopeRules` gives each of the two profiles the rules the book scopes to it by name.
`Unit.SecondProfile` (and `UnitConfiguration.SecondProfile`) keeps the second profile either way, for
display. `UnitConfiguration.ResolveProfiles` picks it: the first profile other than the priced one, or,
where the priced one has neither T nor W, the first other profile that has either (The Glottkin's Ghurk, Glutos
Orscollion's Palanquin).
