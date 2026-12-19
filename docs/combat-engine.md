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
- Wounds at the Strength of the model's body (`UnitConfiguration.BodyProfile`) + the body's Mighty Blow in round 1: the mount where the priced model rides one with T or W (cavalry, a character's monster, Esske, Ghurk, Settra's Chariot of the Gods), otherwise the priced model's — a chariot's or crewed monster's body, not its crew, and Ku'gath, whose Palanquin has neither T nor W. The body's own rules arm the hits (`UnitConfiguration.BodyRules`: Mighty Blow, Flaming and Magical Attacks, Impale, and Ogre Charge, which adds the unit's rank bonus to the hits' Strength, at most +2 as it charged): a ridden mount's are only those the book scopes to it, not its rider's, and a crew's scoped Mighty Blow is not added
- Saves: armour + ward/regen (no parry)

### Phase 2-3: Melee Attacks (strike order)

Four attack groups are built and sorted by priority:

| Priority | Condition |
|----------|-----------|
| 100 + I | Always Strikes First (cancelled if also ASL) |
| I | Normal initiative order |
| -100 + I | Always Strikes Last (cancelled if also ASF) |

**Groups:** Attacker rider, Attacker mount, Defender rider, Defender mount.

Each group calls `AttackResolver.ResolveAttacks()`.

### Phase 4: Stomps (Always Strikes Last)

- **Eligible stompers:** any model with the Stomp special rule. MONSTERS grant Stomp (D6) and MONSTROUS CREATURES Stomp (D3) (core-rules.json `troop-types`); any other type stomps only by its own rule
- **Eligible targets:** by Line of Sight, as WAR's STOMP rule has it: a unit whose `UnitConfiguration.LineOfSight` (its type's, or the ridden value when it has a fighting mount) is 1 or less, or 3 or less when the stomper is a Monster
- **Hits:** the rule's bracket, a fixed count or a roll
- Wounds at the Strength of the model's body (`UnitConfiguration.BodyProfile`, as for impact hits: a ridden monster's, not its rider's) + the body's Mighty Blow (round 1). The body's rules (`UnitConfiguration.BodyRules`) also decide Flaming and Magical Attacks: Azhag the Slaughterer's Mighty Blow (1) is his, not his Skullmuncha's

### Phase 5: Combat Resolution

Wounds are capped at the target unit's total wound pool (`ModelCount * W`) before CR calculation.

| Component | Source |
|-----------|--------|
| Wounds | Total unsaved wounds dealt |
| Rank Bonus | min(complete ranks - 1, 3), or at most 2 for a unit that charged this round; requires minimum frontage. An incomplete rear rank of at least the troop type's rank width counts as complete (`UnitConfiguration.CompleteRanks`) |
| Standard Bearer | +1 if present |
| Charge Bonus | +1 if charging this round |
| Fear Bonus | +1 if unit causes Fear/Terror and opponent doesn't; +2 if unit strength >= 2x opponent |

Winner = higher CR total. Ties are draws.

The loser takes a Break test (`BreakTestResolver`), Steadfast on its unmodified Leadership when its complete ranks after the first outnumber the winner's (`UnitConfiguration.SteadfastRanks`). In a turn it charges, a unit with Ogre Charge counts one more rank, whether it tests or won, and a unit in Lance Formation doubles its own ranks after the first when it tests.

---

## Attack Resolution Detail (`AttackResolver.ResolveAttacks`)

### 1. Attack Count

- **Rider:** `UnitConfiguration.TotalAttacks()` — base A + Frenzy (+1) + Devastating Charge (+1 on charge) + weapon extra attacks. Front rank at full attacks, supporting ranks capped by troop type. A unit in Lance Formation (`InLanceFormation`: the rule, at most three wide) gains Fight in Extra Ranks (1) and up to 2 supporting attacks per rider on the charge. A profile with "–" in WS and A makes no attacks; a "*" in A with a WS (a Giant's) makes one.
- **Who the rider is:** `UnitConfiguration.FighterProfile` and `FighterRules`. Where the entry names a crew, the second profile fights as it and the priced body's WS and A are "–" (`CrewFightsAsRider`: a Tiranoc Chariot, a Bolt Thrower, most crewed chariots, war machines and shrines), the crew fights in the body's place: its WS, S, I, A and Ld, the unit's weapon, the unit's rules and those the book scopes to the crew. The body keeps T, W, saves, impact hits and Stomp. A body with attacks of its own (Blood Throne, Stegadon) fights as the rider, with its crew as the second attack; a body with no crew named (Beer Cart, War Altar of Sigmar) makes none, and its beasts fight as the second attack.
- **Mount:** `UnitConfiguration.MountAttacks()` — only where the second profile fights (`UnitConfiguration.ResolveMountRole`): a mount, or a chariot's or crewed monster's crew, and none where that crew has already fought as the rider. A Monster's or Monstrous Creature's second profile fights when the entry names a `mount` or `crew`, or when either profile has neither T nor W, which makes the two one model (Ku'gath and his Palanquin, Syll riding Esske); otherwise it is a handler or an alternative profile. No supporting attacks: `MountSupportingAttacks` is 0 for every WAR type (core-rules.json `supporting-attacks.mount`), so only front-rank mounts attack.

### 2. Effective Strength

- Base from the fighter's profile or weapon (`"As user"`, `"+1"`, or fixed value)
- Mighty Blow (round 1 only): unit MB and weapon MB add together (cumulative); Thunderous Charge adds +2 and Tusker Charge +1 in turns the model charges
- Weapon MB can be conditional (spear and pike: only when charged to the front, and not against Infantry, Swarms or Shrines; lances: only when charging)

### 3. To-Hit Roll

- Lookup from 10x10 WS vs WS table
- Natural 1 always misses, natural 6 always hits
- **Re-rolls:**
  - Hatred: re-roll misses (first round only)
  - ASF: re-roll misses (if attacker I > defender I)
  - ASL penalty: re-roll hits (if attacker I < defender I)

### 4. To-Wound Roll

- Lookup from 10x10 S vs T table
- Poisoned Attacks: -1 to wound needed (min 2+)
- Flaming Attacks: re-roll failed wounds vs Flammable targets
- Natural 1 always fails, natural 6 always wounds

### 5. Killing Blow / Heroic Killing Blow

On natural 6 to wound:
- **KB eligible targets:** Infantry, Cavalry, War Beasts (WAR's KILLING BLOW; `AttackResolver.IsKBEligible`)
- **HKB eligible targets:** every troop type but Swarms
- KB kills one model outright (all remaining wounds on that model)
- Against non-eligible targets: 1 wound ignoring armour and regen instead
- Ward saves still apply to KB wounds (but not regen or parry)

### 6. Armour Saves

- Base from equipment armour + Natural Armour + troop type intrinsic save
- Modified by attacker's Strength and Armour Piercing
- Minimum useful save: 2+
- **Bypassed by:** Ignores Armour Saves, KB wounds
- **Lightning Attacks:** ignore all armour except Natural Armour

### 7. Ward Saves

Best of Ward Save / Regeneration / Parry applies (one roll):
- Flaming Attacks negate Regeneration
- KB wounds: only Ward Save applies (no regen, no parry)
- Parry doesn't work if attacker S >= defender S + 3
- Ethereal: 5+ ward vs magical attacks, 2+ vs mundane

### 8. Wound Allocation (model-by-model tracking)

Wounds are allocated sequentially to models in the defending unit:

- **KB/HKB:** Kills the current model outright (consumes remaining HP). Next wound starts on a fresh model.
- **Multiple Wounds:** Rolled per unsaved wound, capped at the current model's remaining HP. Excess is lost — does not carry over to the next model.
- **Normal wounds (1 each):** Allocated one at a time. When a model reaches 0 HP, the next model starts at full HP.
- **Total cap:** Cannot exceed `ModelCount * W` for the entire unit.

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
