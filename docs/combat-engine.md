# Combat Engine

## Architecture

```
CombatEngine.Simulate()          # Runs 10,000 iterations
  └── CombatResolver.ResolveRound()   # Single round, 5 phases
        ├── AttackResolver.ResolveImpactHits()   # Phase 1
        ├── AttackResolver.ResolveAttacks()      # Phases 2-3 (per attack group)
        ├── CombatResolver.ResolveStomp()        # Phase 4
        └── CombatResolver.ComputeCombatRes()    # Phase 5
```

## Combat Phases

### Phase 1: Impact Hits (charge only)

Triggered when `ChargeState` is `AttackerCharged` or `DefenderCharged`.

- **Troop type:** a Chariot's Impact Hits (D6), granted by `CHARIOTS` in core-rules.json's `troop-types` and merged into `UnitConfiguration.UnitRules`
- **Special rules:** `ImpactHits(N)` per front-rank model, or `ImpactHitsRoll` (`[N]D<sides>[+|-M]`, read by `DiceExpression`) rolled separately for each front-rank model and summed, as WAR's IMPACT HITS rule requires (`ImpactHitFormula`)
- An entry's own Impact Hits replace its troop type's (a Rhinox Chariot rolls D3, not the Chariot's D6); a fixed count wins over a roll
- Where the unit's rules state none, the Impact Hits the book scopes to its mount: Lord Mazdamundi's "Impact Hits (D6+1) (Zlaaq only)", Ghark Ironskin's D3 (Iron Rhinox only)
- Wounds at the Strength of the model's body (`UnitConfiguration.BodyStrength`: `BodyProfile`'s S with its Strength bonus, a magic weapon's never counted) + the body's Mighty Blow in round 1: the mount where the priced model rides one with T or W (cavalry, a character's monster, Esske, Ghurk, Settra's Chariot of the Gods), otherwise the priced model's — a chariot's or crewed monster's body, not its crew, and Ku'gath, whose Palanquin has neither T nor W. The body's own rules arm the hits (`UnitConfiguration.BodyRules`: Mighty Blow, Flaming Attacks, Impale, and Ogre Charge, which adds the unit's rank bonus to the hits' Strength, at most +2 as it charged): a ridden mount's are only those the book scopes to it, not its rider's, and a crew's scoped Mighty Blow is not added
- Saves: armour, then the Magical Ward, Dodge and Regeneration combined in one roll (`AttackResolver.SpecialAttackSave`, see 7. Invulnerable Saves). Flaming and Magical Attacks leave special attacks unaffected, and IMPACT HITS take none of the model's attack rules, so Regeneration applies and the ward is not lowered; Dodge applies unless the target is subject to Always Strikes Last; no Parry, as the hits are automatic
- To-hit and to-wound modifiers and re-rolls do not apply, here or to Stomps: "any special rules or bonuses that apply to the model's normal attacks do not apply"

### Phase 2-3: Melee Attacks (strike order)

Four attack groups are built and sorted by priority:

| Priority | Condition |
|----------|-----------|
| 100 + I | Always Strikes First (cancelled if also ASL) |
| I | Normal initiative order |
| -100 + I | Always Strikes Last (cancelled if also ASF) |

**Groups:** Attacker rider, Attacker mount, Defender rider, Defender mount.

A mount group has Always Strikes First only where the book scopes it to the mount, and Always Strikes Last when the rider or the mount has it: WAR's Cavalry notes make the unit's rules the rider's, save a whole-model list that includes Always Strikes Last and Ethereal.

Each group calls `AttackResolver.ResolveAttacks()`, passing its own Initiative and the Initiative the opposing rider strikes at (`CombatResolver.RiderInitiative`) for the re-roll checks. A rider strikes at its fighter's Initiative plus the modifiers' Initiative bonus (`AggregateModifier.InitiativeBonus`, an item's or a spell's) and +1 in the turn it charges (STRIKING ORDER), then its weapon's modifiers, which a Swordmaster ignores; a mount group strikes at its own (`CombatResolver.MountInitiative`), with the charge's +1 and the whole model's bonus (see Modifiers). The weapon takes no model below 1; one a modifier took to 0 stays there. Groups at the same priority strike together: their wounds are caused in turn on one cursor per target unit, the wounds it has left (see Wound Allocation), and casualties are removed at the end of the step.

### Phase 3.5: Deathblow

Each model with Deathblow slain in melee makes "a single Attack back" (`CombatResolver.ResolveDeathblows`): an ordinary close combat attack, struck through `AttackResolver.ResolveAttacks` as its unit's riders strike, with the weapon's Strength, Armour Piercing, Killing Blow, Multiple Wounds and other rules, the same re-rolls, and the target's saves as in melee. It is one attack whatever the model's A: no Frenzy, extra or Random Attacks, no Primal Fury test, no Tree Whack, and none of the additional attacks of Predatory Fighter or a Daemon of Slaanesh. Elven Grace's Dodge (6+) applies, as a Deathblow never strikes before the target, and a model slain by a Deathblow makes none in answer.

### Phase 4: Stomps (Always Strikes Last)

- **Eligible stompers:** any model with the Stomp special rule. MONSTERS grant Stomp (D6) and MONSTROUS CREATURES Stomp (D3) (core-rules.json `troop-types`); any other type stomps only by its own rule
- **Eligible targets:** by Line of Sight, as WAR's STOMP rule has it: a unit whose `UnitConfiguration.LineOfSight` (its type's, or the ridden value when it has a fighting mount) is 1 or less, or 3 or less when the stomper is a Monster
- **Hits:** each model in the fighting rank (`ModelsInFrontRank`) makes its own Stomp, as WAR's STOMP gives it to "a model with this special rule": the rule's bracket, a fixed count or a roll made for each model. A unit with no models left makes none
- Wounds at the Strength of the model's body (`UnitConfiguration.BodyStrength`, as for impact hits: a ridden monster's, not its rider's) + the body's Mighty Blow (round 1). The body's rules (`UnitConfiguration.BodyRules`) also decide Flaming Attacks: Azhag the Slaughterer's Mighty Blow (1) is his, not his Skullmuncha's
- **Saves:** as for impact hits: armour, then the Magical Ward, Dodge and Regeneration combined, which Flaming and Magical Attacks leave unaffected; no Parry. Elven Grace's Dodge (6+) counts here too, as the Stomp strikes after the target; it does not count against Impact Hits, which land before any blow

### Phase 4.5: Curse of the Necropolis

Every model with the rule lost in the round, however it was slain, causes its hits on the enemy unit (`CombatResolver.ResolveCurses`): D6 at Strength 5 for a Tomb King, D6 at Strength 4 for a Tomb Prince, D3 at Strength 3 for a Mummy (`UnitConfiguration.NecropolisCurse`, by the entry's name or troop type). The wounds ignore armour saves; the Magical Ward, not lowered, and Regeneration combined save them, Parry and Dodge do not, as no one strikes. They count for combat resolution. Both sides' curses land together, and one that slays a cursed enemy sets off that one's. Models lost to Unstable or Daemonic Instability wounds after the combat resolution curse too (`CombatEngine.SimulateMultiRound`), too late to count for it.

### Phase 5: Combat Resolution

Wounds are capped at the target unit's total wound pool (`ModelCount` × `UnitConfiguration.BestW`, the higher Wounds of rider and mount, each with its Wounds bonus) before CR calculation. Unit Strength per Wound (`UnitStrengthPerModel`, for the Fear bonus and outnumbering) follows the same Wounds. A unit with no models left scores only its wounds: no rank, standard, charge, fear or outnumber bonus and no musician tiebreak.

| Component | Source |
|-----------|--------|
| Wounds | Total unsaved wounds dealt |
| Rank Bonus | min(complete ranks - 1, 3), or at most 2 for a unit that charged this round; requires minimum frontage. An incomplete rear rank of at least the troop type's rank width counts as complete (`UnitConfiguration.CompleteRanks`) |
| Standard Bearer | +1 if present |
| Charge Bonus | +1 if charging this round |
| Fear Bonus | +1 if unit causes Fear/Terror and the opponent is not immune to Fear; +2 if unit strength >= 2x opponent |
| Outnumber | +1 for more Unit Strength than the opponent, counted after the round's casualties; never against the Virtue of Discipline (Duke Alberic) |

Immunity to Fear (`ParsedSpecialRules.HasFearImmunity`): the rule itself, causing Fear or Terror, or the Immunity (Psychology) that Frenzy and Unbreakable give, Unstable units being Unbreakable. A unit whose fighting models have Flaming Attacks causes Fear in War Beasts, Cavalry, Chariots and Flammable units without Immunity (Flaming Attacks).

Winner (`RoundResult.Winner`): WIPEOUT first, so a side wiped out loses whatever it scored and both wiped out is a draw; otherwise the higher CR total, a tie broken by a musician on one side only. `CombatEngine` counts wins and draws by it; the CR-difference distribution stays the raw difference.

The loser takes a Break test (`BreakTestResolver`), Steadfast on its unmodified Leadership when its complete ranks after the first outnumber the winner's (`UnitConfiguration.SteadfastRanks`). In a turn it charges, a unit with Ogre Charge counts one more rank, whether it tests or won, and a unit in Lance Formation doubles its own ranks after the first when it tests. An Unstable unit (Ethereal ones included, `ParsedSpecialRules.IsUnstable`) takes wounds instead. A unit with Daemonic Instability takes the test, Cold-blooded, Stubborn and Steadfast as normal, and one failed by n costs it n wounds with no saves, never flight; it replaces Unstable. The Leadership tested on never goes below 0; it is the fighter's own (`UnitConfiguration.Leadership`), or for a Mixed Unit the highest of the entry's profiles: a Hellcannon tests on its handlers' 9. An Animated Construct is Unbreakable, and Undead, which adds Fear and Unstable, crumbles. A broken unit flees 2D6 and the winner pursues 2D6, catching it on an equal or higher roll; a unit with Swiftstride re-rolls each 1, and a pursuer with the Mark of Slaanesh its lowest die when that shows 3 or less and Swiftstride has not re-rolled it (`FleeAndPursueResolver`).

`CombatEngine.SimulateMultiRound` stops an iteration after the round that decides its outcome (a side wiped out, by Unstable wounds too, or broken), that round's stats and Break test still counting. Each `RoundSummary` averages over the iterations that fought the round (`IterationsReached`; `PctStillFighting` is their share of all iterations), and a round none reached reports zeros.

The Red Thirst: at the end of a round both units fight on from, a Vampire whose own blows, not its mount's, slew a model in it recovers one lost Wound on a D6 of 5+, up to the rider's starting Wounds (`UnitConfiguration.RiderWounds`) and never bringing a model back. Animated Constructs (Undead among them), Daemons, Forest Spirits and Vampires give none (`UnitConfiguration.IsBloodless`).

A unit beaten in a round (the lower combat result) has no Frenzy in the rounds it fights on, second source, Fear immunity and a mount's own Frenzy included (`UnitConfiguration.FrenzyLost`, reset for each iteration like `ModelCount`). Skarbrand, Durthu Oakheart and the bearers of three items, who "can never lose" theirs, keep it (`NeverLosesFrenzy`), and Primal Fury's temporary Frenzy comes anew each round.

---

## Modifiers

A `UnitModifier` comes from a magic item, a faction ability or the user (`ModifierEditor`), and does what WAR's rules say:

- **Whose it is.** WAR's Cavalry notes: magic items "only apply to the rider", while any other effect on characteristics or dice rolls affects "both the rider and mount". The rider fights with `UnitConfiguration.AggregateModifier`, the mount with `WholeModelModifier`, which leaves the magic items out; the rules a modifier grants are the rider's alone. In defence `BestWS`, `BestT` and `BestW` take the higher of rider and mount, each with its own bonuses.
- **0 to 10.** `UnitModifier.Modified` keeps a modified characteristic in MODEL PROFILES' range; what a weapon, Mighty Blow or an extra hand weapon adds goes on top.
- **Sign.** `ToHitModifier` and `ToWoundModifier` are added to the score needed, so -1 is easier, and saved lists keep that; the UI shows and takes WAR's sign (`ToHitBonus`, `ToWoundBonus`), where +1 turns a 4+ into a 3+.
- **A second source.** `ParsedSpecialRules.Merge` joins two sources of rules, and a rule both have counts as "from two or more different sources", be they a unit's rules and an item's or two differently named rules in one list (Hatred and Ancestral Grudge, Frenzy and the Mark of Khorne, Poisoned Attacks and Daemon of Nurgle; `ParsedSpecialRules.GivenBy`): Frenzy gains one more Attack however many, Hatred re-rolls in every round (each source keeping its own target, `FactionRaces.HatredSources`), Poisoned Attacks re-rolls failures to wound, and Killing Blow or Heroic Killing Blow takes effect on a 5+. A rule listed twice in one list is one source, a repeated Hatred against every foe it names.
- **Whom a Hatred names.** `FactionRaces.HatredApplies` compares each target with the opposing army and, where it is a kind of unit, with the opposing unit itself: "Daemons of Khorne" and the other three with its alignment, a troop type with its base type, "Wizards" with an entry that is one (`UnitConfiguration.IsWizard`).
- **Clashes.** Of two Multiple Wounds the one with the highest maximum is used, a fixed value on a tie; Ignores Armour Saves beats Lightning Attacks' exception for Natural Armour.

Ensorcelled Weapons give the riders' attacks Armour Piercing (1) and Magical Attacks while they fight with one or two hand weapons (`UnitConfiguration.FighterRules`).

The rolls needed and their re-rolls come from shared helpers in `AttackResolver` (`ToHitNeeded`, `ToWoundNeeded`, `ToHitReroll`, `ToWoundReroll`, `ArmourSaveNeeded`), used by the rider's and the mount's attacks, the Deathblow and `EffectiveStatsCalculator`, so the Matchup page states what the engine rolls.

---

## Daemons

`ParsedSpecialRules` reads what Daemonic gives in every army, Magical Attacks and a Magical Ward (5+), and `UnitConfiguration.ScopeRules` adds the army's part:

| Army | Beside Magical Attacks and Magical Ward (5+) |
|------|------|
| Daemons of Chaos | Fear, Unbreakable, Daemonic Instability; "including mounts" |
| Chaos Dwarfs, Skaven | Unbreakable, Daemonic Instability |
| Warriors of Chaos | Fear; Daemonic Instability only by a model's own rule (Gelgus Pust, and the Daemon Prince, named in the code as the data drops his) |

An alignment implies Daemonic, which counts once however it is stated ("Daemonic, Daemon of Tzeentch" is a 5+ and a 6+, a 4+), and its values add to the entry's others:

| Alignment | Hatred of the Daemons of | Beside it |
|------|------|------|
| Khorne | Slaanesh | Mighty Blow (1) |
| Nurgle | Tzeentch | Poisoned Attacks; the enemy's WS is 1 lower, never below 0, striking and struck |
| Slaanesh | Khorne | Armour Piercing (1); one additional attack for each unsaved wound, before Multiple Wounds, which makes no further ones |
| Tzeentch | Nurgle | Magical Ward (6+) |

A unit-wide alignment arms the second profile's attacks as well, mount or crew, unless that crew fights as the rider and has the unit's rules already. An alignment scoped to the mount arms the mount's attacks alone; its Fear and Nurgle's Weapon Skill penalty hold for the whole model. Its ward combines with an invulnerable save of the rider's own, whether from its rules, an item or a modifier (Cavalry: "If the rider and the mount both have armour saves or invulnerable saves these may be combined as normal"; `ParsedSpecialRules.WithMountsWard`): the Fatemasters' Mark of Tzeentch and Disc make a 4+. A mount's ward alone saves nobody, and one the two share by a rule of the whole unit counts once. "Daemonic (Daemonic Steed)" is the Varanguard's mount's: a bracket that is one of the entry's profile names scopes a rule as "only" does.

---

## Attack Resolution Detail (`AttackResolver.ResolveAttacks`)

### 1. Attack Count

- **Rider:** `UnitConfiguration.TotalAttacks()` — base A + the Attacks bonus + Frenzy (+1, +2 from two or more sources) + Devastating Charge (+1 on charge), kept within 0 to 10, + weapon extra attacks. Front rank at full attacks; the models behind it support (`UnitConfiguration.SupportingModels`), up to one rank of the frontage plus one per Fight in Extra Ranks, an incomplete rear rank's models included, each at most the troop type's supporting attacks. A unit in Lance Formation (`InLanceFormation`: the rule, at most three wide) gains Fight in Extra Ranks (1) and up to 2 supporting attacks per rider on the charge. A profile with "–" in WS and A makes no attacks; a "*" in A with a WS (a Giant's) makes one.
- **Random Attacks:** rolled "separately for each model", fighting and supporting, in place of its A: each roll takes the bonuses above, the 0 to 10 and, behind the fighting rank, the cap on supporting attacks for itself.
- **Who the rider is:** `UnitConfiguration.FighterProfile` and `FighterRules`. Where the entry names a crew, the second profile fights as it and the priced body's WS and A are "–" (`CrewFightsAsRider`: a Tiranoc Chariot, a Bolt Thrower, most crewed chariots, war machines and shrines), the crew fights in the body's place: its WS, S, I, A and Ld, the unit's weapon, the unit's rules and those the book scopes to the crew. The body keeps T, W, saves, impact hits and Stomp. A body with attacks of its own (Blood Throne, Stegadon) fights as the rider, with its crew as the second attack; a body with no crew named (Beer Cart, War Altar of Sigmar) makes none, and its beasts fight as the second attack.
- **Mount:** `UnitConfiguration.MountAttacks()`, its A with the whole model's Attacks bonus and a Frenzy scoped to it, "Frenzy (Ripperdactyl only)" (none where its A is "–") — only where the second profile fights (`UnitConfiguration.ResolveMountRole`): a mount, or a chariot's or crewed monster's crew, and none where that crew has already fought as the rider. A Monster's or Monstrous Creature's second profile fights when the entry names a `mount` or `crew`, or when either profile has neither T nor W, which makes the two one model (Ku'gath and his Palanquin, Syll riding Esske); otherwise it is a handler or an alternative profile. No supporting attacks: `MountSupportingAttacks` is 0 for every WAR type (core-rules.json `supporting-attacks.mount`), so only front-rank mounts attack.

### 2. Effective Strength

- Base from the fighter's profile with its Strength bonus, or weapon (`"As user"`, `"+1"`, or fixed value)
- Mighty Blow (round 1 only): unit MB and weapon MB add together (cumulative); Thunderous Charge adds +2 and Tusker Charge +1 in turns the model charges
- Weapon MB can be conditional (spear and pike: only when charged to the front, and not against Infantry, Swarms or Shrines; lances: only when charging)

### 3. To-Hit Roll

- Lookup from 10x10 WS vs WS table, the attacker's WS with its bonus; a Daemon of Nurgle takes 1 off the other side's WS, whichever of the two strikes
- Every modifier (the target's "-1 To Hit", the attacker's `ToHitModifier`) is netted, then the score is clamped to 2-6 once; a `FixedToHit` stands instead
- Natural 1 always misses, natural 6 always hits
- **Re-rolls:** one kind for the roll (`RerollKind`), no die twice. A granted re-roll and a forced one of successes "cancel each other out and no re-rolls are made" (RE-ROLL), to wound as well
  - Hatred: re-roll misses (first round only; every round from two sources against that foe)
  - A modifier's re-roll of misses
  - Primal Fury: a Leadership test at the start of every round, 2D6 against the fighter's Leadership (`UnitConfiguration.Leadership`'s source), never the mount's (SPLIT PROFILE); a "-" always fails. Passed, the unit re-rolls misses that round, as HATRED gained after the first round counts that round as the first; on a double it gains Frenzy too, +1 Attack (another on a Frenzied model, never a third) counted through `TotalAttacks`, so supporting models get it only up to their type's cap. Each attack group with the rule rolls its own test
  - ASF: re-roll misses (if attacker I > defender I)
  - ASL penalty: re-roll hits (if attacker I < defender I)
  - A mount re-rolls only with the Hatred and Always Strikes First the book scopes to it, and with a whole-model modifier's re-rolls; Always Strikes Last is the whole model's. The attacker's Initiative is its attack group's: the rider's with its Initiative bonus, weapon-modified, a Swordmaster's its profile's with the bonus, a mount's its own, each with the charge's +1. The opposing side's is always the Initiative its rider strikes at (`CombatResolver.RiderInitiative`), never an opposing mount's

### 4. To-Wound Roll

- Lookup from 10x10 S vs T table
- Poisoned Attacks (-1 to the roll needed), a Vampiric target (+1) and the attacker's `ToWoundModifier` are netted into one step along the ladder (min 2+); a `FixedToWound` stands instead
- Re-roll failed wounds: Flaming Attacks vs Flammable targets, Poisoned Attacks from two sources, or a modifier; a target that forces successes to be re-rolled cancels it
- Natural 1 always fails, natural 6 always wounds

### 5. Killing Blow / Heroic Killing Blow

On natural 6 to wound, or a 5 that wounds when the rule comes from two or more sources (the two rules counted apart):
- **KB eligible targets:** Infantry, Cavalry, War Beasts (WAR's KILLING BLOW; `AttackResolver.IsKBEligible`)
- **HKB eligible targets:** every troop type but Swarms
- KB kills one model outright (all remaining wounds on that model)
- Against non-eligible targets: 1 wound ignoring armour and regen instead
- KB wounds take no armour or Regeneration save, but the Magical Ward, Parry and Dodge combined, as WAR's KILLING BLOW allows "other invulnerable saves"

### 6. Armour Saves

- Base from equipment armour + Natural Armour + troop type intrinsic save
- Modified by attacker's Strength and Armour Piercing
- Minimum useful save: 2+
- **Bypassed by:** Ignores Armour Saves, KB wounds
- **Lightning Attacks:** ignore all armour except Natural Armour, which Strength and Armour Piercing still worsen and Ignores Armour Saves removes

### 7. Invulnerable Saves

Magical Ward, Regeneration, Parry and Dodge are all invulnerable saves in WAR, and the usable ones combine in one roll (`InvulnerableSave.Combine`, INVULNERABLE SAVES): each adds 7 minus its value, as armour does, combining never beats 4+, and a single better save stands (a 3+ ward and a 5+ Parry stay 3+; a 6+ Parry and a 6+ Dodge make 5+). Each save's own limits decide whether it is usable against the attack, before combining:
- Every ward save is a Magical Ward in WAR (`ParsedSpecialRules.MagicalWard`), and a model's wards combine (capped at 4+), as INVULNERABLE SAVES has them (`CombineSaves`: each adds 7 minus its value, combining never beats 4+, a single listed ward keeps its value): its stated wards, Daemonic's 5+, Hellbound's 6+ and the 6+ of Tzeentch's Daemons and Mark among them, Ethereal's 3+, Forest Spirit's 5+ and the Blessing of the Lady's 6+, which The Grail Vow raises to 5+ rather than adding a second ward. Magical Attacks (`HasMagicalAttacks`: Ethereal's, Daemonic's and Hellbound's included; a mount's attacks when its rider is Ethereal; a character's own attacks when it carries a selected magic weapon, `UnitConfiguration.MagicWeaponMakesAttacksMagical`, never its mount's) make the combined ward one worse, a 6+ none at all, in close combat and on Deathblows, before it combines with the other saves
- Flaming Attacks negate Regeneration, but not against Impact Hits or Stomps, nor on a target with Immunity (Flaming Attacks)
- KB wounds: no Regeneration
- Parry doesn't work if attacker S >= defender S + 3 (`UnitConfiguration.OwnStrength`: with its Strength bonus, a magic weapon's excepted), nor for a mounted defender, nor against automatic hits. The engine also gives none against a mount's attacks (`AddMountGroup`), which PARRY's text does not state: a known gap
- Dodge: not against an attack with Always Strikes First, nor for a model subject to Always Strikes Last; Elven Grace gives Dodge (6+) unless the attacker strikes before the model, by strike priority (`CombatResolver.StrikePriority`), so it applies to blows struck together; it stacks with the model's own Dodge (`AttackResolver.DodgeAgainst`: Elven Grace and Dodge (6+) make 5+). Dodge covers Impact Hits, Stomps, Tree Whack and Deathblows too
- Sources of one kind stack too, as PARRY, DODGE and REGENERATION each say: "This is cumulative with other sources of …". Two Regeneration, Parry or Dodge values in one rule list or from two rule sets (`ParsedSpecialRules.Parse` and `Merge`), and a model's own Parry with its weapon's and its shield's (`UnitConfiguration.BaseParry`), combine as wards do, capped at 4+ by combining, a single better save standing: Parry (6+) and Parry (6+) make 5+, a 3+ and a 6+ stay 3+
- Ethereal: Magical Ward (3+), Magical Attacks and Unstable

### 8. Wound Allocation

WAR's MULTI-WOUND MODELS AND MULTI-WOUND WEAPONS: the wounds a hit causes are worked out on one model, "always assumed to have hit a rank and file model with their starting number of Wounds" (`BestW`), and the unit keeps its spare wounds. The unit's casualties (`CombatUnitState`) are carried from attack to attack, so within one initiative step a later group causes no more wounds than an earlier one left the unit:

- **KB/HKB:** Slays a model, scoring its Wounds, or what the unit has left if less (a lone character's remaining wounds). A non-eligible Killing Blow causes 1 wound.
- **Multiple Wounds:** Rolled per unsaved wound, each causing at most a model's Wounds and what the unit has left. Excess is lost — does not carry over to the next model.
- **Normal wounds (1 each):** one each.
- **Tree Whack:** each whack nominates one model, which takes an Initiative test against the higher of its rider's and mount's Initiative (`UnitConfiguration.InitiativeForTests`: each with its Initiative bonus, a magic weapon's left out, as a weapon's characteristic bonuses "cannot be used for characteristic tests"; `CharacteristicTest`: a natural 6 fails, a natural 1 passes, 0 or "-" always fails). Failing it, the model suffers D6 wounds, saved by its Magical Ward (not lowered), Regeneration and Dodge combined (no Parry, as it rolls no hit; Dodge barred by the whacker's Always Strikes First, Elven Grace's 6+ by strike order as in melee), at most its Wounds and what the unit has left.
- **Total cap:** Cannot exceed `ModelCount` × `BestW` for the entire unit.

---

## Monte Carlo Output

`CombatSimulationResult` contains:

| Field | Description |
|-------|-------------|
| `AttackerWinPct` / `DefenderWinPct` / `DrawPct` | Win/loss/draw percentages |
| `AvgAttackerWounds` / `AvgDefenderWounds` | Average wounds dealt per round |
| `AvgAttackerCombatRes` / `AvgDefenderCombatRes` | Average total CR |
| `AvgAttackerBreakdown` / `AvgDefenderBreakdown` | Average CR by component |
| `Distribution` | CR difference histogram |
| `AttackerWoundDistribution` / `DefenderWoundDistribution` | Wound count histograms |
