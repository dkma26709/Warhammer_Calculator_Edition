# Known Limitations

> Verified against the source on 2026-08-11. Every "not implemented" entry below was checked by
> grepping for its mechanism, not inherited from the previous revision — the file had drifted badly
> enough to list five shipped features as missing, so please re-check rather than re-copy.

## Currently Implemented

### Combat Mechanics
- Monte Carlo resolution (default 10k iterations), single round and **multi-round**
  (`CombatEngine.SimulateMultiRound`, `MultiRoundResult`); a multi-round fight stops once its
  outcome is decided, and each round's figures average over the fights still going
- Full to-hit / to-wound / armour save / ward save pipeline
- **86 typed special-rule properties** on `ParsedSpecialRules`, with defined interactions
- **Break tests, Steadfast, Stubborn, Unbreakable, Unstable and Daemonic Instability** (`BreakTestResolver`); Steadfast
  compares complete ranks after the first, with Ogre Charge's and Lance Formation's charge bonuses;
  a Mixed Unit tests on the highest Leadership of its profiles
- **Fleeing and pursuit**, 2D6 each, Swiftstride re-rolling 1s and the Mark of Slaanesh a pursuer's
  lowest die (`FleeAndPursueResolver`)
- Killing Blow and Heroic Killing Blow with eligibility checks; saved by Magical Ward, Parry and
  Dodge combined, never armour or Regeneration
- Multiple Wounds (fixed and dice-based), each wound worked out on a model at its starting Wounds, the
  unit keeping its spare wounds across the attacks of one initiative step
- Impact Hits (the unit's own, its troop type's such as a Chariot's D6, or those the book scopes to
  its mount, rolled for each front-rank model) and Stomps (one for each fighting-rank model) vs
  eligible targets
- **Random Attacks are rolled** for each model, fighting and supporting (`UnitConfiguration.TotalAttacks`)
- **Deathblow** as one ordinary close combat attack with the model's weapon and rules
- **Daemonic and its four alignments**, by army; the Curse of the Necropolis, the Red Thirst and the
  Virtue of Discipline
- Strike order: ASF / ASL / Initiative priority, with +1 Initiative for a unit in the turn it charges
- Re-rolls: Hatred (round 1, against the army or kind of unit it names), ASF (if I > opponent), Flaming vs Flammable; a mount's only by the rules
  scoped to it and by modifiers that are not magic items, Always Strikes Last being the whole model's.
  No die is re-rolled twice, and a granted re-roll cancels against a forced one of successes
- **A rule from a second source** (`ParsedSpecialRules.Merge`), two differently named rules of one unit
  included: Frenzy's further Attack, Hatred's
  re-rolls in every round, Poisoned Attacks' re-roll of failures to wound, Killing Blow on a 5+
- **Modifiers as WAR has them**: magic items on the rider alone, other modifiers on rider and mount;
  characteristics kept within 0 to 10; roll modifiers netted before the roll is clamped
- **Losing Frenzy**: a unit beaten in a round has none in later rounds, its mount's own included, but for Skarbrand, Durthu
  Oakheart and the bearers of Basha's Bloodaxe, the Faithless Charm and the common Berserker Sword,
  which "can never lose" it: no parsed rule or modifier says so, so the engine names them
- Primal Fury: a Leadership test every round on the fighter's Leadership, never the mount's (SPLIT
  PROFILE), a "-" always failing; passed, Hatred's re-rolls that round, and on a double Frenzy's +1
  Attack (supporting models only to their type's cap). Each attack
  group with the rule tests on its own; no WAR unit has two
- Supporting attacks from the models behind the fighting rank, an incomplete rear rank's included
- Split profiles and mount attacks — a cavalry model's or ridden monster's mount, a chariot's or crewed
  monster's crew (`MountRole`), which fights in place of a body with no attacks; rules the book
  scopes to one model go to that model
- Weapon modifiers: Initiative, extra attacks, Mighty Blow, Fight in Extra Ranks, Parry
- Mighty Blow and Armour Piercing are cumulative across sources, per both rulebooks
- Ward saves combine (capped at 4+), the ones rules grant included: Daemonic's 5+, Hellbound's 6+,
  Ethereal's 3+, Forest Spirit's 5+ and the Blessing of the Lady's 6+ (5+ with the Grail Vow).
  Invulnerable saves of different kinds combine too (`InvulnerableSave`, capped at 4+ by combining, a
  single better save standing): the Magical Ward, Regeneration, Parry and Dodge that are usable against
  the attack, in melee, against Impact Hits, Stomps, Tree Whack and Deathblows. Sources of one kind stack
  as well, capped at 4+ by combining: two Regeneration, Parry or Dodge values, a model's own Parry with
  its weapon's and its shield's, and Elven Grace's Dodge (6+) with the model's own Dodge. Dodge is barred
  against Always Strikes First attacks and
  for a model subject to Always Strikes Last, and applies to Impact Hits, Stomps, Tree Whack and
  Deathblows. Elven Grace's Dodge (6+) is barred against an attacker that strikes before the model.
  Parry applies to Deathblows, not at the target's Strength +3 nor for a mounted target
- Effective armour save: equipment + Natural Armour + intrinsic troop type save
- Ethereal (Magical Ward (3+), Magical Attacks and Unstable); Daemonic and Hellbound give Magical
  Attacks too, and so does a character's selected magic weapon, to its own attacks, not its mount's.
  Magical Attacks make the Magical Ward one worse in close combat and on Deathblows, not against Impact
  Hits, Stomps or Tree Whack, and Flaming Attacks do not stop Regeneration against Impact Hits or Stomps,
  nor on a target with Immunity (Flaming Attacks)
- Initiative and Wounds bonuses from items and modifiers: the Initiative bonus raises the
  striking Initiative (strike order, the Always Strikes First / Last re-rolls, Elven Grace) and the
  Initiative tests, a magic weapon's excepted from tests; the Wounds bonus raises the model's Wounds,
  so the wound pool and Unit Strength per Wound follow. An item's are the rider's alone
- Strength bonuses also raise the Strength of impact hits and Stomps and the one Parry compares with, a
  magic weapon's excepted
- Combat Resolution: wounds + rank bonus + standard + charge + fear + outnumber + musician; a side wiped
  out scores only its wounds and loses the round (WIPEOUT)
- Fear: caused by the rule, by Terror, and by Flaming Attacks in War Beasts, Cavalry, Chariots and
  Flammable units; ignored by units immune to it, Frenzied, Unbreakable and Unstable ones among them
- Wound pool capping: can't deal more wounds than models × W, the higher of rider's and mount's, each
  with its Wounds bonus
- Some faction rules are parsed into effects (e.g. Predatory Fighter)

### UI
- Four pages: `/matchup` (two units), `/gauntlet` (one unit vs many — the comparison mode),
  `/builder` (army lists), `/roster` (printable battle sheet)
- **Army list builder** with WAP composition validation, magic items, banners and wizard lores
- **Printable roster** — profiles, saves, equipment, items, rules and points, browser Save-as-PDF
- **JSON export / import and LocalStorage autosave** (`ArmyListSerializer`, `ArmyListStorage`)
- Weapon selection from equipment + options; command group checkboxes from unit data
- Points cost tracking with per-model and flat upgrades
- Effective stats comparison panel; win/loss/draw distributions; points efficiency analysis

### Data
- **Two game systems** — wap-v2 and wap-v3, 15 faction rosters each
- Core rules tables, weapons, armour, troop types, common special rules
- Magic items and banners are **selectable and affect combat** through `UnitModifier`

## Not Yet Implemented

### Combat Mechanics
- **Flank and rear charges** — attacks always assumed front-to-front
- **Characters joining units** — no character allocation, "Look Out, Sir!", or challenges
- **Magic phase** — no spellcasting, bound spells or dispelling. Lore and spells are selectable in
  the builder and recorded on the list, but nothing casts them
- **Shooting phase** — close combat only. Missile weapons are parsed and printed on the roster
  sheet but resolve to nothing in the engine
- **Fear / Terror psychology tests** — the Fear combat-resolution bonus is modelled; the Leadership
  tests to charge or to hold are not
- **Frenzy restraint** — Frenzy gives +1A but post-combat restraint tests are not modelled
- **Characteristics reduced to 0** — a penalty can take one to 0, but not what the rulebook adds: a
  model at S, T or W 0 is not slain (W stays at least 1), and one at WS 0 rolls on the chart
- **Frenzy a banner or an upgrade keeps** — the Banner of Rage, Witchbrew and Blood Fever also say a unit
  "can never lose" it, but banners and faction upgrades are builder state, which the engine does not read
- **Exceptions to outnumbering** — the Eagle Banner, the Knights of the Black Bear and the Neckwringer
  deny the enemy its bonus, and the Banner of the Swarm makes it +2
- **A Daemon of Nurgle's -1 Weapon Skill** — the rule's is for enemy models in base contact; the engine takes
  it off the supporting ones too
- **A Wizard level bought as an option** — a Hatred of Wizards sees only a unit that is a Wizard by its entry
- **The Red Thirst of several Vampires** — a unit of them (Vargheists) rolls one die a phase, as the engine
  does not know which of its models slew
- **Ensorcelled Weapons bought as an option** (Chosen, Knights, Skullreapers, Skullcrushers, Rot Knights) have no
  effect; only the Varanguard's, listed among their rules, do
- **Charging a War Machine** — the charger keeps its charge bonuses, which the rulebook takes away
- **Magic Resistance** — named by 39 wap-v2 and 88 wap-v3 units, no typed property, no effect
- **~25 further named rules have no typed property**, so they reach the badges and the roster sheet
  but the engine cannot act on them. The ones the data names most often: Strider (68/74 units),
  Loner (40/9), Aquatic (20/21), Stupidity (14/14), Expendable (11/10), Inspiring Presence (2/10),
  plus Hidden, Sniper and Weapon Team. Most are movement, shooting
  or deployment rules with no close-combat effect, which is why they were never prioritised —
  Stupidity, Inspiring Presence and Loner are the ones that touch Leadership and could matter now
  that break tests exist. The abandoned `seperate_weapons` branch enumerates all of them.
- **Third and fourth profiles are never fielded**, so a chariot fights with its crew's attacks, as
  one model whatever the crew count, and not its beasts'. Nor is an unridden monster's second
  profile, such as a War Hydra's or Hellcannon's handler
- **Champion-only rules go nowhere** — the engine fields one profile for the rank and file
- **A unit's magic weapon does not make its attacks Magical** — in a rank-and-file unit it is its
  champion's, and with no attack group of the champion's own, making the whole unit's attacks magical
  would overstate it; only a character's magic weapon does (`MagicWeaponMakesAttacksMagical`)
- **Fanatics' and Mangler Squigs' random hits are not modelled** — with "*" in A and "–" in WS
  they make no ordinary attacks either

### Data / Extraction
- **Faction-specific weapons** — the weapon dropdown matches the core rules registry only;
  army-unique weapons aren't resolved to a profile
- **Magic item effects are not derived from their description text** — each selection carries a
  `UnitModifier` the user fills in by hand
- **Named characters are not split into Lords and Heroes** — the books draw that line only in
  their tables of contents
- `mount`, `crew` and `drawnBy` are read only for whether they are set, which decides what the second
  profile is (`UnitConfiguration.ResolveMountRole`); their model counts, as prose, are not read.
  `magic` (wap-v3 wizard levels and lore lists) is read by nothing

### UI
- No mobile-optimised layout
- Validation is advisory — no code path gates export on issue severity
