# WAP Combat Rules Specification

## Rules Source Constraint

**All rules in this document come EXCLUSIVELY from:**
1. `core-rules-new.json` — extracted from "Warhammer: The Game of Fantasy Battles - 9th Edition v2.32" PDF
2. `wap-rules.md` — user-verified rule interpretations

**No rules from LLM knowledge, web searches, or non-WAP sources.** If a rule is ambiguous, it is flagged with `[VERIFY]` for user review.

## Close Combat Sequence (Iteration 1 Scope)

A single round of close combat between two units proceeds as follows:

### 1. Determine Who Strikes First
- By default, models strike in Initiative order (highest first)
- **Always Strikes First**: Strikes before all others regardless of Initiative. If opponent also has ASF, compare Initiative normally. If model's Initiative > opponent's, re-roll failed To Hit.
- **Always Strikes Last**: Strikes after all others regardless of Initiative. If opponent also has ASL, compare Initiative normally. If model's Initiative < opponent's, re-roll successful To Hit.
- If ASF and ASL apply to the same model, both cancel out — use normal Initiative.
- **Impact Hits**: Resolved at the very beginning, before any other attacks (charge turn only).
- **Stomp**: Resolved at the end (has Always Strikes Last).

### 2. Determine Number of Attacks
- Front rank models: full Attacks characteristic
- Supporting ranks: limited attacks per troop type (see Troop Type Rules below)
- **Frenzy**: +1 Attack (from `core-rules-new.json` and `wap-rules.md`)
- **Devastating Charge**: +1 Attack on charge turn
- **Random Attacks**: Roll indicated dice to determine attacks
- **Fight in Extra Ranks (X)**: Supporting attacks from X additional ranks beyond normal

### 3. Determine Who Can Fight (Base Contact)
- Only models in base contact with the enemy can attack
- Corner-to-corner counts as base contact
- Frontage formula: `min(attackerFiles, ceil(defenderWidthMm / attackerBaseWidthMm) + 2)`
- Supporting ranks limited to the same fighting frontage

### 4. Roll To Hit
- Look up score needed: `closeCombatToHit.table[attackerWS - 1][defenderWS - 1]`
- Natural 1 always misses, natural 6 always hits
- **Hatred**: Re-roll all failed To Hit rolls in first round of combat. Dual-source: re-roll every round.
- **Always Strikes First** (if model I > opponent I): re-roll failed To Hit
- **Always Strikes Last** (if model I < opponent I): re-roll successful To Hit

### 5. Roll To Wound
- Look up score needed: `toWound.table[strength - 1][toughness - 1]`
- **Poisoned Attacks**: +1 modifier to To Wound roll. Dual-source: also auto-wounds on To Hit roll of 6.
- **Mighty Blow (X)**: +X Strength in first round of combat
- **Flammable**: If attacked with Flaming Attacks, attacker re-rolls failed To Wound
- **Killing Blow**: On natural 6 to wound, model is slain outright (see Killing Blow section below)

### 6. Armour Saves
- Base armour from equipment (light +1, medium +2, heavy +3, shield +1, barding +1)
- **Natural Armour (X+)**: Adds armour save value. Stacks with equipment.
- Strength modifier: `armourSaves.strengthModifiers["S{strength}"]` (negative values = worse save)
- **Armour Piercing (X)**: Additional negative save modifier of -X. Cumulative with other AP.
- **Killing Blow wounds**: No armour save allowed
- **Ignores Armour Saves**: No armour save allowed
- **Lightning Attacks**: Ignores armour saves except Natural Armour
- **Parry (X+)**: Invulnerable save in close combat (front arc only, not if attacker S is +3 over model S, nor for a mounted model), Deathblows included. Cumulative with other sources of Parry (the model's own, its weapon's, a shield's): they stack, never better than 4+ by combining

### 7. Ward Saves / Regeneration
- **Ward Save (X+)**: After armour save fails, roll ward save. NOT negated by Flaming or KB. A model's ward saves combine, never better than 4+ by combining (WAR's INVULNERABLE SAVES), and so do the usable invulnerable saves of different kinds (Ward, Regeneration, Parry, Dodge), a single better save standing.
- **Regeneration (X+)**: Grants a Ward Save. **Negated by** Flaming Attacks (not on Impact Hits or Stomps, which Flaming Attacks leave unaffected, nor on a model with Immunity (Flaming Attacks)), Killing Blow (including Heroic KB), and Unstable wounds. If model has both Ward Save and Regeneration, they combine, never better than 4+ by combining (WAR's INVULNERABLE SAVES).
- **Dodge (X+)**: Ward save against attacks to front arc, Impact Hits, Stomps, Tree Whack and Deathblows included. Cumulative with other Dodge, Elven Grace's 6+ included: they stack, never better than 4+ by combining. Cannot be used vs Magical Attacks that hit automatically, attacks with ASF, or if model has ASL.

### 8. Apply Wounds
- Each failed save = 1 wound (unless Multiple Wounds applies)
- **Multiple Wounds (X)**: Each unsaved wound becomes X wounds. Roll separately for dice-based values (e.g., D3).
- Remove casualties from rear of unit

### 9. Combat Resolution
- **Wounds caused** by each side
- **Rank bonus**: +1 per complete rank behind the first (max +3; max +2 for a unit that charged this turn). An incomplete rear rank counts as complete when it holds at least the troop type's minimum rank width. See Troop Type Rules for minimum rank width.
- **Standard bearer**: +1 if unit has a standard bearer
- **Charge bonus**: +1 if the unit charged this turn
- **Fear**: +1 combat resolution if unit contains Fear-causing models. +2 if Fear-causing models' Unit Strength is double or more the total Unit Strength of all enemy in base contact. (From `core-rules-new.json` fear rule.)

### 10. Determine Winner
- Side with higher combat resolution wins
- Equal = draw
- Loser must take a Break test (Iteration 3 scope — for now, just report the difference)

## Special Rules — Combat Affecting (Detailed)

All descriptions sourced from `core-rules-new.json commonSpecialRules` unless noted.

### Killing Blow
- Natural 6 To Wound = model slain outright (remaining wounds removed)
- **Ignores**: Armour saves AND Regeneration
- **Allows**: Ward saves (taken as normal)
- **Eligible targets**: Infantry, Cavalry, War Beasts only
- **Non-eligible targets**: Inflicts 1 Wound ignoring armour saves and Regeneration
- Does NOT trigger if attack wounds automatically
- **Dual-source**: Triggers on 5+ instead of 6
- **Combat resolution**: KB scores wounds equal to slain model's remaining wounds

### Heroic Killing Blow
- Same as Killing Blow but works against all troop types except Swarms
- Models with Immunity (Killing Blow) treat Heroic KB as normal Killing Blow

### Poisoned Attacks
- +1 modifier to To Wound rolls
- Armour saves modified by Strength as normal
- **Dual-source**: Also auto-wounds on To Hit roll of 6

### Regeneration (X+)
- Grants a Ward Save of the indicated value
- **IS a Ward Save** — WAR: combines with a Ward Save and the other invulnerable saves, never better than 4+ by combining (INVULNERABLE SAVES); `wap-rules.md` took the best, without stacking
- Cumulative with other Regeneration sources: they stack, never better than 4+ by combining
- **Negated by**: Flaming Attacks (not on Impact Hits or Stomps, special attacks they leave unaffected, nor on a model with Immunity (Flaming Attacks)), Killing Blow (including Heroic KB), Unstable wounds

### Ward Save (X+)
- After-armour save
- **NOT negated** by Flaming Attacks or Killing Blow (per `wap-rules.md`)
- Combines with the model's other ward saves (Magical Wards in WAR), each adding 7 minus its value; combining never gives better than 4+, and a single listed ward keeps its value (WAR's INVULNERABLE SAVES)

### Hatred
- Re-roll all failed To Hit in first round of close combat
- Gained in a later round (Beastmen's Primal Fury), that round counts as the first (WAR's HATRED)
- **Dual-source**: Re-roll every round, must always pursue
- Must re-roll successful restraint from pursuit vs hated enemy

### Frenzy
- +1 Attack
- Immunity (Psychology)
- Must pursue and overrun, cannot flee as charge reaction
- **Loses Frenzy if beaten in combat**
- **Dual-source**: +1 Attack (cumulative), must always pursue

### Flaming Attacks
- Wounds count as Flaming
- **Negates Regeneration** saves
- **Does NOT negate** Ward Saves (per `wap-rules.md`)
- Special attacks (Impact Hits, Stomps) are unaffected: Regeneration saves them as normal (WAR's FLAMING ATTACKS)
- Causes Fear in War Beasts, Cavalry, Chariots, Flammable creatures

### Armour Piercing (X)
- Additional -X armour save modifier beyond Strength penalties
- Cumulative with other AP sources
- Only close combat attacks unless specified

### Always Strikes First
- Strike first regardless of Initiative
- If opponent also has ASF: compare Initiative normally
- If model's Initiative > opponent's: re-roll failed To Hit
- If model has both ASF and ASL: both cancel out

### Always Strikes Last
- Strike last regardless of Initiative
- If opponent also has ASL: compare Initiative normally
- If model's Initiative < opponent's: re-roll successful To Hit (penalty)
- If model has both ASF and ASL: both cancel out

### Mighty Blow (X)
- +X Strength to all close combat attacks (including Impact Hits, Stomps) in **first round**
- Cumulative with other Mighty Blow sources

### Impact Hits (X)
- Charge turn only, resolved before all other attacks
- Hit automatically (randomised if in contact with multiple units)
- Resolved at model's Strength
- Parry saves cannot be taken
- Special rules from model's normal attacks do NOT apply to Impact Hits (unless specified)

### Stomp (X)
- Additional X automatic hits for each model with the rule in the fighting rank, resolved at model's Strength
- Always Strikes Last
- Only against models with Line of Sight ≤ 1 (≤ 3 if stomper is a Monster)
- Special rules from model's normal attacks do NOT apply to Stomps (unless specified)

### Multiple Wounds (X)
- Each unsaved wound becomes X wounds
- A model cannot suffer more wounds than it has on its profile: each unsaved wound is worked out on a model at its starting Wounds, at most what the unit has left (MULTI-WOUND MODELS)
- Roll separately for each unsaved wound if X is a dice value

### Fight in Extra Ranks (X)
- Supporting attacks from X additional ranks beyond normal
- Cumulative with other sources

### Natural Armour (X+)
- Armour save equal to X+. Stacks with equipment armour.
- Stacks with other Natural Armour sources (per `core-rules-new.json`)
- Implementation: value contributes to total armour bonus like equipment

### Devastating Charge
- +1 Attack on charge turn

### Ignores Armour Saves
- All armour saves ignored. Close combat only unless specified.

### Lightning Attacks
- Ignores Armour Saves except Natural Armour
- Both shooting and close combat unless specified

### Magical Attacks
- All attacks from spells and magic items are magical
- Inflict a -1 penalty to Magical Wards in close combat; special attacks (Impact Hits, Stomps) are unaffected

### Ethereal
- Has Magical Attacks, Magical Ward (3+) and Unstable (WAR's ETHEREAL); a magical attack saves on 4+

### Fear
- +1 to Combat Resolution if unit contains Fear-causing models
- +2 if Fear-causing Unit Strength ≥ 2× enemy Unit Strength in base contact
- If majority of models in a unit cause Fear → Immunity (Fear), ignoring enemy Fear combat res bonus

### Immunity (X)
- Ignores the effects of the named rule
- Immunity (Psychology) = Immune to Panic, Fear, Terror; auto-pass Psychology tests

### Steadfast
- A defeated unit with more complete ranks after the first than every enemy unit in base contact tests on its unmodified Leadership
- Ogre Charge: one more rank in a turn the unit charges, both when it tests and as the figure a defeated enemy must beat
- Lance Formation: in a turn it charges, a unit in formation counts its own ranks after the first double when it tests

### Stubborn
- Always Steadfast (regardless of ranks or disruption)
- Relevant for Break tests (Iteration 3)

### Unbreakable
- Immunity (Psychology), auto-pass Break tests
- Cannot flee as charge reaction

### Unstable
- Unbreakable, but suffers 1 extra wound per point lost in combat (no saves)
- If would be Steadfast: suffers 1 fewer wound
- Relevant for undead/daemon units

## Troop Type Rules (Combat-Relevant)

**These figures are data, and they differ per system.** They live in the `troop-types` section
of the system's `core-rules.json` (WAR's is upstream's `src/core-rules.json`, copied verbatim),
which `GameDataRepository` maps by name to `BaseTroopType` and resolves into `TroopTypeRules`
and thence `TroopTypeInfo`. A type with no member, or a member with no type, throws on load,
naming core-rules.json, rather than falling back to another type's figures.

The tables below record the wap-v2 and wap-v3 books' Troop Types chapters (p71–76), which those
systems kept in their own `troop-types.json`, unread since they were switched off; for WAR,
core-rules.json is the source of truth, not this document (`docs/data-models.md` tabulates it).

### Rank width, Unit Strength and supporting attacks

`rider` is the figure for a split-profile model's rider, `mount` for its mount, and `no split`
for a model of that type with no separate mount line — the books state that separately rather
than as rider plus mount.

| Troop Type | Min width | US | rider | mount | no split |
|------------|----------:|---:|------:|------:|---------:|
| Infantry | 5 | 1 | 1 | – | 1 |
| Large Infantry † | 4 | 1 | 2 | – | 2 |
| Monstrous Infantry | 3 | 2 | **v2 2 / v3 3** | – | **v2 2 / v3 3** |
| Cavalry | 5 | 2 | 1 | **v2 1 / v3 0** | **v2 2 / v3 1** |
| Monstrous Cavalry | 3 | 3 | 1 | **v2 2 / v3 0** | 3 |
| Swarms | 3 | 3 | 5 | – | 5 |
| War Beasts | 5 | 1 | 1 | – | 1 |
| Monstrous Beasts | 3 | 2 | **v2 2 / v3 3** | – | **v2 2 / v3 3** |
| Chariots, Monsters, Shrines, War Machines | 1 (no rank bonus) | 3 | 0 | – | 0 |

† wap-v2's figures. wap-v3 drops Large Infantry as a troop type, though one v3 entry still names
it (Zoggrok Anvilsmasha), and WAR has none: `BaseTroopType` has no member for it, so the name
parses as Infantry.

wap-v3 bars mounts from supporting attacks outright: *"Mounts are not allowed to make
supporting attacks."*

### Inherent rules by troop type

WAR's `troop-types` lists the special rules each type grants every model — CHARIOTS Impact Hits
(D6), MONSTERS Independent, Stomp (D6) and Terror, MONSTROUS CREATURES Independent, Stomp (D3)
and Terror, and so on. `UnitConfiguration.UnitRules` merges them into the unit's own rules (and
the roster prints that list); a rule the entry states with its own value replaces its type's, so
a Rhinox Chariot rolls its Impact Hits (D3), not the Chariot's D6. A random amount of Impact
Hits is rolled separately for each front-rank model and summed (`ImpactHitFormula`), as WAR's
IMPACT HITS rule requires. The table records the wap-v2 and wap-v3 books, for reference.

| Troop Type | wap-v2 | wap-v3 |
|------------|--------|--------|
| Cavalry | **Impact Hits (1)**, **Swiftstride** | — |
| Monstrous Cavalry | Fear, **Impact Hits (1)**, **Swiftstride** | Fear |
| Monstrous Infantry | Fear, **Swiftstride** | Fear |
| Monstrous Beasts | Fear, **Swiftstride** | Fear, Independent |
| Monsters / Monstrous Creatures | Stomp, Terror, **Swiftstride** | Stomp, Terror, Independent |
| Chariots | Impact Hits (D6), **Swiftstride** | Impact Hits (D6) |
| Swarms | Expendable, Unstable, Skirmishers | Expendable, Unstable, Independent, Vanguard |
| War Beasts | Expendable, Vanguard, **Swiftstride** | Expendable, Vanguard, Independent |

wap-v3 removed inherent Swiftstride from every troop type and put Independent in its place,
which is a unit-joining rule with no combat effect here. Chariots keep their Impact Hits in
both editions, carried on the unit entry rather than the troop type.

### Split Profile
- Which types split is core-rules.json's `split-profile`: Cavalry, Monstrous Cavalry, Chariots, Shrines and
  War Machines always; Monsters and Monstrous Creatures only when ridden, i.e. the entry names a `mount` or
  `crew`, or one of the two profiles has neither T nor W, so both are one model (Ku'gath and his Palanquin,
  Syll riding Esske) (`UnitConfiguration.ResolveMountRole`). A chariot's or crewed monster's crew fights as the second model
- Rider and mount attack independently (own WS, S, I, A)
- When attacked: use highest WS, T, W from rider or mount
- Equipment/magic items apply to rider only (unless specified)

## Combat Table Reference

### To-Hit (WS vs WS)
10×10 matrix in `closeCombatToHit.table`. Row = attacker WS (1-10), Column = defender WS (1-10). Value = D6 score needed.

### To-Wound (S vs T)
10×10 matrix in `toWound.table`. Row = attacker Strength (1-10), Column = target Toughness (1-10). Value = D6 score needed.

### Armour Save Modifiers
| Strength | Modifier |
|----------|----------|
| 1-3 | 0 (no penalty) |
| 4 | -1 |
| 5 | -2 |
| 6 | -3 |
| 7 | -4 |
| 8 | -5 |
| 9 | -6 |
| 10 | -7 |

## Weapon Profiles (Close Combat)

WAR's profiles, which the app reads, from `core-rules.json` `weapons.close-combat` at `tools/war-data/pin`. Asterisks are the rule's `marks`: each ties it to the footnote with as many asterisks.

| Weapon | Strength | Special Rules |
|--------|----------|---------------|
| Hand Weapon | As user | — (used only when the model has no other close combat weapon) |
| Two/Additional Hand Weapons | As user | Attacks (+1), Parry (6+), Requires Two Hands |
| Polearm | As user +1 | Initiative (+1)*, Requires Two Hands |
| Great Weapon | As user +1 | Initiative (-2), Mighty Blow (1), Requires Two Hands |
| Flail | As user | Mighty Blow (2), Requires Two Hands |
| Spear | As user | Fight in Extra Ranks (1), Initiative (+1)**, Mighty Blow (1)*, Requires Two Hands* |
| Pike | As user | Fight in Extra Ranks (3), Initiative (+2)**, Mighty Blow (1)*, Requires Two Hands |
| Light Lance | As user | Initiative (+1)*, Mighty Blow (1)* |
| Heavy Lance | As user | Initiative (+2)*, Mighty Blow (2)* |

*Footnotes:*
- Polearm: \*only in the first round of close combat.
- Spear/Pike: model on foot only. \*Only in turns the model is charged to its front and chose Hold or Stand & Shoot as its charge reaction (the spear also only when it chooses to use Requires Two Hands); Mighty Blow does not apply towards Infantry, Swarms and Shrines. \*\*Only in the first round of close combat.
- Light/Heavy Lance: mounted model only. \*Only in turns the model charges, and only against the unit it charged.

## Armour Profiles

From `core-rules-new.json armour`:

| Armour | Save Bonus | Special Rules |
|--------|------------|---------------|
| Light Armour | +1 (6+) | — |
| Medium Armour | +2 (5+) | — |
| Heavy Armour | +3 (4+) | — |
| Shields | +1 (6+) | Parry (6+). +1 vs missiles to front (foot only). |
| Buckler | +1 (6+) | Parry (6+). +1 vs missiles to front (foot only). |
| Barding | +1 (6+) | -1 Movement (mount) |

## Edge Cases & Interactions

These are derived from the rule descriptions above:

1. **Flaming + Regeneration**: Flaming Attacks negate Regeneration saves, except against Impact Hits and Stomps. Ward Saves still apply.
2. **Killing Blow + Ward Save**: KB ignores armour and Regeneration. Ward Save taken as normal.
3. **Killing Blow + non-eligible target**: Inflicts 1 wound ignoring armour and Regen (not instakill).
4. **ASF vs ASF**: Compare Initiative normally.
5. **ASF + ASL on same model**: Both cancel, use normal Initiative.
6. **Poison + Poison (dual source)**: +1 to wound AND auto-wound on To Hit roll of 6.
7. **Hatred + Hatred (dual source)**: Re-roll every round, must always pursue.
8. **Frenzy + Frenzy (dual source)**: +1 Attack (additional), must always pursue.
9. **KB + KB (dual source)**: Triggers on 5+ instead of 6.
10. **Mighty Blow + Mighty Blow**: Cumulative (add both values).
11. **Multiple sources of Impact Hits**: Never added. A fixed count is used over a roll; of two fixed counts, the higher; of two rolls, the unit's (its own, else its troop type's) over a modifier's (`ParsedSpecialRules.WithGranted`, `Merge`, `ImpactHitFormula`).
12. **Natural 1 always misses To Hit, natural 6 always hits** (regardless of modifiers).
13. **Impact Hits/Stomps**: Model's special rules do NOT apply to these unless specified.
14. **Ethereal vs mundane**: Ward Save 2+. Ethereal vs magical: Ward Save 5+.
15. **Lightning Attacks**: Ignore armour EXCEPT Natural Armour.

## Flagged for Verification

- `[VERIFY]` **Chaos Armour**: Per `wap-rules.md`, +1 to armour save when wearing light/medium/heavy armour. Not found as a common special rule in `core-rules-new.json` — may be faction-specific (Warriors of Chaos). Confirm this is implemented as a special rule modifier, not an equipment piece.
- `[VERIFY]` **Champion in WAP**: Per `wap-rules.md`, no extra attacks. Confirm champions provide no combat stat changes (only tactical bonuses like re-rolls).

---

# Pass 2 — Implementation Detail

## Algorithm: `CombatResolver.ResolveRound()`

```pseudo
function ResolveRound(attacker, defender, context, rng):
    attackerWounds = 0
    defenderWounds = 0

    // --- Phase 1: Impact Hits (charge turn only) ---
    if context.charge == AttackerCharged:
        attackerWounds += ResolveImpactHits(attacker, defender, rng)
    elif context.charge == DefenderCharged:
        defenderWounds += ResolveImpactHits(defender, attacker, rng)

    // --- Phase 2: Determine strike order ---
    // Build list of attack groups with their initiative values
    groups = BuildAttackGroups(attacker, defender, context)
    // Sort: ASF first, then by Initiative desc, ASL last
    // Within same priority: simultaneous (both resolve before removing casualties)
    sortedGroups = SortByStrikeOrder(groups)

    // --- Phase 3: Resolve attacks in order ---
    for each group in sortedGroups:
        wounds = ResolveAttackGroup(group, rng)
        if group.side == Attacker:
            defenderWounds += wounds
        else:
            attackerWounds += wounds

    // --- Phase 4: Stomps ---
    if attacker has Stomp and defender eligible (LoS check):
        defenderWounds += ResolveStomp(attacker, defender, rng)
    if defender has Stomp and attacker eligible:
        attackerWounds += ResolveStomp(defender, attacker, rng)

    // --- Phase 5: Combat Resolution ---
    attackerCR = ComputeCombatRes(attacker, defenderWounds, context, isAttacker=true)
    defenderCR = ComputeCombatRes(defender, attackerWounds, context, isAttacker=false)

    return RoundResult(attackerWounds, defenderWounds, attackerCR, defenderCR, ...)
```

## Algorithm: `ResolveAttackGroup()` (one unit's attacks)

```pseudo
function ResolveAttackGroup(group, rng):
    unit = group.unit
    opponent = group.opponent
    rules = unit.SpecialRules
    weapon = unit.SelectedWeapon
    context = group.context

    isCharging = (context.charge matches this unit)
    isFirstRound = (context.combatRound == 1)

    // --- Count attacks ---
    frontRankModels = unit.ModelsInBaseContact(opponent)
    supportingRanks = unit.SupportingRankCount()
    supportingAttacksPerModel = unit.TroopType.MaxSupportingAttacks
    if rules.FightInExtraRanks != null:
        supportingRanks = min(supportingRanks, normalSupportRanks + rules.FightInExtraRanks)

    attacksPerFrontModel = unit.PrimaryProfile.A ?? 1
    if rules.Frenzy: attacksPerFrontModel += 1
    if rules.DevastatingCharge and isCharging: attacksPerFrontModel += 1

    totalAttacks = frontRankModels * attacksPerFrontModel
                 + supportingRanks * frontRankModels * supportingAttacksPerModel

    // --- Determine effective Strength ---
    baseStrength = unit.PrimaryProfile.S
    weaponStrengthMod = ParseWeaponStrength(weapon)  // "+1" -> 1, "As user" -> 0
    mightyBlow = 0
    if isFirstRound:
        mightyBlow += rules.MightyBlow ?? 0
        mightyBlow += ParseWeaponMightyBlow(weapon, context)  // weapon conditional MB
    effectiveStrength = baseStrength + weaponStrengthMod + mightyBlow

    // --- Roll To Hit ---
    toHitNeeded = CoreRules.GetToHitScore(unit.WS, opponent.WS)
    hasHatredReroll = rules.Hatred and (isFirstRound or rules.HatredDualSource)
    hasASFReroll = rules.ASF and unit.I > opponent.I
    hasASLPenalty = rules.ASL and unit.I < opponent.I

    hits = 0
    poisonAutoWounds = 0
    for i in 1..totalAttacks:
        roll = rng.D6()
        hit = (roll >= toHitNeeded) or (roll == 6)
        miss = (roll == 1) or (not hit)

        if miss and (hasHatredReroll or hasASFReroll):
            roll = rng.D6()
            hit = (roll >= toHitNeeded) or (roll == 6)
        elif hit and hasASLPenalty:
            roll = rng.D6()
            hit = (roll >= toHitNeeded) or (roll == 6)

        if hit:
            hits += 1
            if rules.PoisonedAttacksDualSource and roll == 6:
                poisonAutoWounds += 1  // auto-wound, skip to-wound

    // --- Roll To Wound ---
    toWoundNeeded = CoreRules.GetToWoundScore(effectiveStrength, opponent.T)
    poisonMod = rules.PoisonedAttacks ? -1 : 0  // -1 to needed = +1 modifier

    wounds = poisonAutoWounds
    killingBlows = 0
    normalWounds = 0
    for i in 1..(hits - poisonAutoWounds):
        roll = rng.D6()
        needed = max(2, toWoundNeeded + poisonMod)  // 2+ minimum (nat 1 always fails)

        if opponent.SpecialRules.Flammable and rules.FlamingAttacks:
            if roll < needed:
                roll = rng.D6()  // re-roll failed wounds vs Flammable

        wounded = (roll >= needed)

        if wounded:
            kbThreshold = rules.KillingBlowDualSource ? 5 : 6
            isKB = rules.KillingBlow and (roll >= kbThreshold)
            isHKB = rules.HeroicKillingBlow and (roll >= kbThreshold)

            if (isKB or isHKB) and not autoWound:
                eligible = IsKBEligible(opponent.TroopType, isHKB)
                if eligible:
                    killingBlows += 1
                else:
                    // Non-eligible: 1 wound ignoring armour+regen
                    normalWounds += 1  // flagged as ignoresArmour+Regen
            else:
                normalWounds += 1

    // --- Armour Saves ---
    armourSave = opponent.EffectiveArmourSave(effectiveStrength, rules.ArmourPiercing ?? 0)
    unsavedNormal = 0
    for i in 1..normalWounds:
        if rules.IgnoresArmourSaves or rules.LightningAttacks:
            // Lightning: still saved by Natural Armour
            if rules.LightningAttacks:
                natArmourSave = opponent.NaturalArmourOnly(effectiveStrength)
                if natArmourSave != null and rng.D6() >= natArmourSave: continue
            unsavedNormal += 1
        elif armourSave != null and armourSave <= 6:
            if rng.D6() >= armourSave:
                continue  // saved
            unsavedNormal += 1
        else:
            unsavedNormal += 1

    // --- Ward Saves / Regeneration ---
    // The invulnerable saves usable against the attack, combined below
    wardValue = opponent.SpecialRules.WardSave
    regenValue = opponent.SpecialRules.Regeneration
    parryValue = opponent.SpecialRules.Parry  // front arc only
    dodgeValue = opponent.SpecialRules.Dodge  // none against Always Strikes First; Elven Grace's 6+ by strike order

    // Parry restrictions
    if parryValue != null:
        if effectiveStrength >= opponent.S + 3: parryValue = null  // too strong
        // mounted models can't parry (unless specified)

    // INVULNERABLE SAVES: the usable saves combine, never better than 4+ by combining (InvulnerableSave.Combine)
    totalWardSave = Combine(wardValue, regenValue, parryValue, dodgeValue)

    // Killing Blow wounds: no Regeneration, but the Ward, Parry and Dodge combined
    kbSave = Combine(wardValue, parryValue, dodgeValue)
    kbWardedOff = 0
    for i in 1..killingBlows:
        if kbSave <= 6 and rng.D6() >= kbSave:
            kbWardedOff += 1

    // Normal wounds: full ward/regen/parry
    // But: if Flaming, regen is negated
    effectiveWard = totalWardSave
    if rules.FlamingAttacks and regenValue != null:
        effectiveWard = kbSave  // regen excluded, unless the target has Immunity (Flaming Attacks)

    normalWardedOff = 0
    for i in 1..unsavedNormal:
        if effectiveWard != null and rng.D6() >= effectiveWard:
            normalWardedOff += 1

    // Ethereal: special ward saves
    if opponent.SpecialRules.Ethereal:
        etherealWard = rules.MagicalAttacks ? 5 : 2  // 5+ vs magic, 2+ vs mundane
        // Apply ethereal ward instead of normal ward (take best)
        // ... (handled in ward calculation above via ParsedSpecialRules)

    // --- Multiple Wounds ---
    finalWounds = (killingBlows - kbWardedOff)  // KB wounds = model's remaining W
    unsavedAfterWard = unsavedNormal - normalWardedOff
    if rules.MultipleWounds != null:
        for i in 1..unsavedAfterWard:
            mw = RollMultipleWounds(rules, rng)
            finalWounds += min(mw, opponent.PrimaryProfile.W)  // can't exceed model's wounds
    else:
        finalWounds += unsavedAfterWard

    return AttackResult(hits, wounds, killingBlows, kbWardedOff + normalWardedOff, finalWounds)
```

## Algorithm: `ComputeCombatRes()`

```pseudo
function ComputeCombatRes(unit, woundsDealt, context, isAttacker):
    cr = woundsDealt
    isCharging = (isAttacker and context.charge == AttackerCharged)
                 or (not isAttacker and context.charge == DefenderCharged)

    // Rank bonus
    cr += unit.RankBonusFor(isCharging)  // 0-3 (0-2 when charging), complete ranks behind first

    // Standard bearer
    if unit.HasStandardBearer: cr += 1

    // Charge bonus
    if isCharging: cr += 1

    // Fear bonus (from core-rules-new.json Fear description)
    if unit.HasFearCausingModels:
        fearUS = unit.FearCausingUnitStrength()
        enemyUS = opponent.TotalUnitStrength()
        if fearUS >= 2 * enemyUS:
            cr += 2
        else:
            cr += 1
        // But: if opponent majority causes Fear, they ignore this bonus

    return CombatResBreakdown(wounds=woundsDealt, rank=rankBonus, standard=..., charge=..., fear=...)
```

## Algorithm: `ResolveImpactHits()`

```pseudo
function ResolveImpactHits(charger, target, rng):
    // ImpactHitFormula: a fixed count × the front rank, or the roll made separately for each
    // front-rank model and summed; the entry's own Impact Hits replace its troop type's
    impactHits = ImpactHitFormula.For(charger).Roll(rng)
    if impactHits == 0: return 0

    // Impact Hits, like a Stomp, use the body's S: the mount where the priced model rides one with
    // T or W (cavalry, a character's monster, Esske, Ghurk), else the priced model's own: a
    // chariot's or crewed monster's body, not its crew, and Ku'gath, whose Palanquin has neither
    strength = charger.BodyProfile.S ?? charger.PrimaryProfile.S ?? 3

    // Roll to wound, armour saves, ward saves (no Parry)
    // Model's special rules do NOT apply (no Poison, KB, etc.)
    wounds = 0
    for i in 1..impactHits:
        toWoundNeeded = CoreRules.GetToWoundScore(strength, target.T)
        if rng.D6() >= toWoundNeeded:
            armourSave = target.EffectiveArmourSave(strength, 0)  // no AP
            if armourSave == null or rng.D6() < armourSave:
                // Ward save (no parry on impact hits)
                ward = target.BestWardSave(excludeParry=true)
                if ward == null or rng.D6() < ward:
                    wounds += 1
    return wounds
```

## Algorithm: Strike Order

```pseudo
function SortByStrikeOrder(attackGroups):
    // Each group has: unit, isASF, isASL, initiative
    // Priority: Impact Hits (already handled) > ASF > Initiative > ASL > Stomp (already handled)

    for each group:
        if group.hasASF and group.hasASL:
            // Cancel out, use normal initiative
            group.priority = group.initiative
        elif group.hasASF:
            group.priority = 100 + group.initiative  // strikes first tier
        elif group.hasASL:
            group.priority = -100 + group.initiative  // strikes last tier
        else:
            group.priority = group.initiative

    sort groups by priority descending
    // Groups with same priority strike simultaneously
```

## Test Cases

### Table Lookup Tests
- `GetToHitScore(3, 3)` → 4 (WS3 vs WS3)
- `GetToHitScore(1, 10)` → 6 (WS1 vs WS10)
- `GetToHitScore(10, 1)` → 2 (WS10 vs WS1)
- `GetToWoundScore(4, 4)` → 4 (S4 vs T4)
- `GetToWoundScore(3, 7)` → 6 (S3 vs T7)
- `GetArmourSaveModifier(3)` → 0
- `GetArmourSaveModifier(5)` → -2

### Armour Save Tests
- Heavy armour (3+) + shield (+1) vs S3 (no mod) → 2+ save
- Heavy armour (3+) vs S5 (-2) → 5+ save
- Heavy armour (3+) + Natural Armour (5+) [+2] vs S4 (-1) → 3+ base, -1 = 4+ save? [VERIFY calc]
- No armour vs S3 → no save

### Special Rule Tests (deterministic with seeded RNG)
- **Poisoned Attacks**: 10 wounds at S3 vs T4 (need 5+). With poison (+1 modifier) → need 4+. Verify ~50% wound rate over large sample.
- **Killing Blow**: 100 wounds rolled, verify ~16.7% trigger rate. Against Infantry: model slain. Against Monster: 1 wound ignoring armour+regen.
- **Regeneration (4+)**: 100 unsaved wounds, verify ~50% saved. With Flaming Attacks: 0% saved from regen (ward still applies).
- **Hatred**: First round: all misses re-rolled. Second round: no re-rolls (unless dual-source).
- **Frenzy**: Verify +1 Attack applied. After losing combat: Frenzy lost (Iteration 3).
- **ASF vs ASF**: Both units have ASF, Initiative 5 vs 3. Higher I strikes first, gets re-roll. Lower I strikes second, no re-roll.
- **ASF + ASL**: Model has both. Verify both cancel, normal Initiative order, no re-rolls.
- **Impact Hits**: Cavalry charges (Impact Hits 1 per model), verify hits resolved at mount's Strength, no Parry allowed.

### Combat Resolution Tests
- 5 wounds + rank bonus 3 + standard 1 = 9 CR
- Unit with Fear (+1 CR) vs unit without → +1
- Charging unit → +1 CR

### Integration Tests
- **Saurus Warriors (20, 5-wide) vs Empire Swordsmen (20, 5-wide)**: Known stat lines, verify plausible win/loss percentages.
- **Ethereal unit vs mundane unit**: Attacker should almost never wound (2+ ward). Vs magical attacks: 5+ ward.
- **KB unit vs multi-wound model**: Verify KB triggers score remaining wounds for CR.
