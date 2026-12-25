# AGENTS.md — Warhammer Calculator Edition

Reference for AI agents (and humans) working in this repo. Verified against the source on 2026-07-21.

## What This Is

A **Blazor WebAssembly (.NET 10)** app that simulates **Warhammer Armies Revamped (WAR)** tabletop combat using Monte Carlo dice simulation (default 10,000 iterations), plus a full army list builder. All game data lives in static JSON files under `wwwroot/data/`; there is no backend server. The older Warhammer Armies Project 9th Edition systems, wap-v2 and wap-v3, are still in `GameSystems.All` but switched off.

Five pages:

| Route | File | Purpose |
|---|---|---|
| `/` and `/matchup` | `Warhammer/Pages/Matchup.razor` | Two units head-to-head: win %, wounds, combat-resolution breakdown, distributions |
| `/gauntlet` | `Warhammer/Pages/Gauntlet.razor` | One "subject" unit profiled against a list of opponent matchups |
| `/builder` | `Warhammer/Pages/Builder.razor` | Army list builder with composition validation, magic items, banners, wizard lores, JSON export/import, LocalStorage autosave, and a check of the list against a model collection (yours or an imported one) |
| `/collection` | `Warhammer/Pages/CollectionPage.razor` | The models one player owns, entered with the Builder's own unit editor plus pins (a pinned choice must match; unpinned counts as any) and a note per entry. LocalStorage autosave per system, JSON export/import. Design: `Warhammer/docs/08-collections.md` |
| `/roster` | `Warhammer/Pages/Roster.razor` | Printable battle roster for the current list — stats, saves, equipment, rules and points under Characters/Core/Special/Rare headings. Prints via the browser's own Save-as-PDF |

## Build / Run / Test

```bash
# Fetch the WAR army data first (from repo root)
python tools/war-data/fetch.py

# Run the app (from repo root)
cd Warhammer && dotnet run          # then open https://localhost:{port}/

# Run tests (1333 [Fact]/[Theory] methods over 81 files; 2265 cases once theories expand)
cd Warhammer.Tests && dotnet test

# Build everything
dotnet build Warhammer/Warhammer.sln
```

- **The WAR data is not committed.** `tools/war-data/fetch.py` (Python 3.10+, standard library only) downloads warhammer-armies-revamped at the commit in `tools/war-data/pin` and takes its army books, the hand-edited `src/<slug>.json` (upstream's `docs/faction-source.md` sets out the format); the converter in `tools/war-data/war_layout/` reads them (`source.py`), turns them into this app's army files (`builder.py`) and checks them (`checks.py`), and fetch.py writes them into `Warhammer/wwwroot/data/war/` beside `core-rules.json`, which it copies byte for byte from upstream's hand-edited `src/core-rules.json` (sections `special-rules`, `magic-items`, `spells`, `troop-types`, `weapons`, `rolls`, `composition`; upstream's `src/template.typ` defines every field). A failed check aborts the fetch with the data folder unchanged. It records the commit and a fingerprint of the converter and `fetch.py` in `tools/war-data/.exported`, and keeps that commit's `src/*.json` in `tools/war-data/.cache/source/<commit>/`, so a re-convert (say, after a converter change) downloads nothing; `--force` re-converts from that cache too, so delete `tools/war-data/.cache/` to download afresh. It is a fast no-op when the data is already at the pin and converted by the current converter. `--ref <branch|tag|sha>` converts other upstream data instead; `--report` prints what the app gets of each army after a conversion. The build fails with a message telling you to rerun it when the data (`manifest.json` or `core-rules.json`) is missing, the pin has moved or a file in `war_layout/` or `fetch.py` changed since the conversion (and warns while the data comes from a `--ref`). `docs/war-faction-files.md` describes the mapping and the checks.
- Tests are **xUnit** (`[Fact]`/`[Theory]`). (An older doc says MSTest — that is wrong.)
- Test project: `Warhammer.Tests/`, references the main project directly. `TestHelpers.cs` has shared builders.
- CI: `.github/workflows/test.yml` builds and tests on pushes to `main` and PRs.
- `CombatEngine.Simulate`/`SimulateMultiRound` accept an optional `seed` parameter for reproducible runs.

### Docker

```bash
docker compose up --build           # build locally (docker-compose.override.yml), then open http://localhost:8080/
```

- `Dockerfile` has three stages:
  - **war-data** runs `python tools/war-data/fetch.py` in `python:3.13-slim`, converting the WAR army files at `tools/war-data/pin`; the script downloads the upstream tarball itself. BuildKit reruns the layer only when `tools/war-data/` (the pin, the script or the converter) changes; the conversion takes seconds.
  - **build** copies that conversion, the whole of `data/war/` with `core-rules.json`, plus the pin and the stamp the build's data guard checks, runs the **whole test suite** against it, then publishes `Warhammer/` with the .NET 10 SDK. The `RUN_TESTS=false` build arg skips the suite; pull-request builds pass it, since `test.yml` already tests the same data.
  - **runtime** is `nginx:stable-alpine`. `docker/nginx.conf` sends extension-less paths (client-side routes) to `index.html`, returns 404 for missing files, serves the precompressed `.gz` assets (the unused `.br` files are dropped) and marks every response `no-cache`, so a new deploy is picked up at once.
- **Refreshing the WAR data:** put the new warhammer-armies-revamped commit in `tools/war-data/pin`, run `python tools/war-data/fetch.py`, run the tests, and commit the pin. The image, CI and every local build then convert at the new pin. A change to upstream's army book format (`docs/faction-source.md`) needs `war_layout/source.py` to follow it: the fetch fails on a chapter kind, unit field, block, option kind or `special-rules` chapter title it does not know, on a book without exactly one ARMY SPECIAL RULES chapter, on a spell outside a unit's field, and on a key the template did not allow at the pin in any object the reader reads (each option line by its place and kind too), so none is dropped unread; `docs/war-faction-files.md` lists the objects, and the keys allowed but not read.
- `.dockerignore` lets only `Warhammer/`, `Warhammer.Tests/`, `docker/` and `tools/war-data/` into the build context, without `data/war/`, the stamp or the source cache, so a local conversion never enters an image.
- `.github/workflows/docker.yml` builds the image (linux/amd64 + arm64) on every PR without pushing or testing it.
  - On `main` it pushes `ghcr.io/<owner>/<repo>:latest` plus `:sha-<short>`.
  - `v*` tags push `:<version>` and `:<major>.<minor>`, but never `:latest`.
  - Every image holds the data at the pin of the commit it was built from, which its `org.opencontainers.image.revision` label names.
- Compose: `docker-compose.yml` runs the published GHCR image; `docker-compose.override.yml`, which compose merges in automatically next to it, builds from the source and tags the result `warhammer_calculator_edition:local`, so a local build never overwrites the pulled `:latest`. On a server only `docker-compose.yml` is needed: `docker compose pull && docker compose up -d` (in a checkout, add `-f docker-compose.yml` to skip the override). A private GHCR package needs `docker login ghcr.io` with a token that has `read:packages` first. `WARHAMMER_PORT` overrides the host port (default 8080).

## Repo Layout

```
Warhammer/                  # Main Blazor WASM project (also contains Warhammer.sln)
├── Program.cs              # Entry point + DI registration
├── Pages/                  # Matchup, Gauntlet, Builder, Roster, CollectionPage
├── Components/             # Reusable Razor components. UnitConfigurator is a thin shell
│                           #   composing UnitOptionsEditor, WizardConfigPanel,
│                           #   MagicBannerSelector, CommandGroupPanel, FactionAbilityPanel,
│                           #   CustomModifierList, MagicItemSelector, ModifierEditor —
│                           #   all sharing the Configuration/ConfigurationChanged pattern
├── Layout/MainLayout.razor
├── Calculator/             # Combat simulation engine (pure C#, no UI deps)
│   ├── CombatEngine.cs         # Monte Carlo orchestrator; entry point Simulate(...)
│   ├── CombatResolver.cs       # Single-round resolution; PrepareAttackGroups + ResolveRound
│   ├── AttackResolver.cs       # To-hit → to-wound → saves; special rule handling (biggest file)
│   ├── BreakTestResolver.cs    # Break tests (Ld, Steadfast on ranks after the first, Stubborn, ...)
│   ├── FleeAndPursueResolver.cs
│   ├── BaseContactCalculator.cs # Geometric models-in-contact math
│   ├── DiceRoller.cs
│   └── Models/             # CombatContext, CombatResults, CombatUnitState,
│                           #   MultiRoundResult, GauntletMatchup, FactionRaces
├── Models/
│   ├── Json/               # DTOs mirroring JSON exactly (records; no logic)
│   ├── Domain/             # Business models: Unit, UnitConfiguration (+ ArmyLoadout for
│   │                       #   builder-only state), ParsedSpecialRules, ParsedWeaponRules,
│   │                       #   TroopTypeInfo, ArmyList, UnitModifier, ...
│   └── Enums/              # Strongly-typed keys: FactionKey, CloseCombatWeaponKey,
│                           #   ArmourKey, UnitCategory, ... each with *Extensions mappers
├── Services/               # Data loading + army builder services (see below)
├── docs/                   # DESIGN/SPEC docs (00-roadmap ... 08-collections)
└── wwwroot/
    ├── data/{system}/                  # One folder per game system: war (enabled); wap-v2, wap-v3 (off)
    │   ├── manifest.json               # Lists the factions available in that system
    │   ├── core-rules.json             # Upstream's format: charts as formulas, weapons, armour,
    │   │                               #   troop types, composition, common magic items, rules
    │   ├── factions/{faction}.json          # Unit rosters (15 factions in wap-v2, 18 in war)
    │   └── factions/{faction}-extras.json   # Army rules, magic items, lores, upgrades
    ├── data/war/                       # Warhammer Armies Revamped: manifest.json, core-rules.json and
    │                                   #   factions/, none of it in git. tools/war-data/fetch.py converts the
    │                                   #   army files from warhammer-armies-revamped's army books,
    │                                   #   its src/<slug>.json at tools/war-data/pin, and copies its
    │                                   #   src/core-rules.json verbatim (see Build / Run / Test).
    │                                   #   WarDataTests guards the folder.
    ├── data/wap-v2/, data/wap-v3/      # Old format (core-rules.json, troop-types.json, composition.json,
    │                                   #   common-magic-items.json): unread while those systems are off
    ├── data/portrait-manifest.json     # Generated by tools/PortraitFetcher (shared across systems)
    ├── images/units/{faction}/{slug}.webp    # Unit portraits/cards, WebP (wiki-fetched or hand-made, shared)
    └── js/army-builder.js              # JS interop: file download + localStorage

Warhammer.Tests/            # xUnit tests (flat folder, one class per subject)
docs/                       # DESCRIPTIVE docs of the implementation (overview, structure,
                            #   combat-engine, data-models, components, limitations,
                            #   war-faction-files: the WAR data files and their checks)
tools/PortraitFetcher/      # Console app: fetches unit portraits from the Total War
                            #   Warhammer fandom wiki API, writes images + manifest
tools/war-data/             # pin (the warhammer-armies-revamped commit the WAR data is
                            #   converted at) and fetch.py, which takes that commit's
                            #   src/*.json (cached in .cache/source/<commit>/) and
                            #   writes data/war/ from them
    └── war_layout/         # The converter: src/<slug>.json read (source.py) -> data/war/
                            #   files (builder.py), and the checks every conversion must
                            #   pass (checks.py)
```

## Architecture

Data flows **upward**: JSON → Services (load/cache) → Domain models → Calculator (simulate) → Components → Pages. User input flows back down as `UnitConfiguration` / `ArmyList` objects.

### DI registration (`Warhammer/Program.cs`)

| Service | Lifetime | Role |
|---|---|---|
| `GameSystemService` | Scoped | Holds the active game system key (from localStorage at startup); all data URLs go through its `DataPath()`. Switching systems persists the key and forces a full page reload — no cache invalidation anywhere |
| `CoreRulesService` | Scoped | Loads/caches `core-rules.json` and computes its charts from their formulas at load (to-hit, to-wound, save modifier, save); also flattens its text blocks and spells item names and costs as the converter does |
| `FactionDataService` | Scoped | Loads/caches the system manifest + faction/extras JSON on demand |
| `IGameDataRepository` → `GameDataRepository` | Scoped | **Preferred facade** — composes the two services above, resolves raw JSON into domain `Weapon`/`Armour`/`Unit` objects (weapons and armour by name), and reads troop types, composition and the common magic items from `core-rules.json`; caches per faction. Pages inject this, not the lower services |
| `CombatEngine` | Transient | Monte Carlo simulation |
| `ArmyListValidator` | Singleton | Composition rules (percent caps, 0-X per army, duplicates, General/BSB) |
| `ArmyListSerializer` | Scoped | ArmyList ↔ JSON DTO (export/import/autosave) |
| `CollectionSerializer` | Scoped | Collection ↔ JSON DTO; reuses `ArmyListSerializer`'s unit mapping, so a unit reads back the same from either file |
| `ICollectionStore` → `LocalStorageCollectionStore` | Scoped | Where the player's collection and its shelf of set-aside copies are kept, as JSON. The pages go only through this, so a store behind a login replaces one registration. Every write reports whether it landed |
| `FactionPicker` | Transient | Loads the faction chosen in one picker; only the latest pick counts, and a failed or timed-out download comes back as a reason to show. Inject one per picker |
| `CollectionLoader` | Scoped | Opens the saved collection for `/collection`, shelving first whatever a later save could lose, and says whether the page may edit |
| `CollectionReplacer` | Scoped | Swaps the saved collection for another (New, Import, opening a set-aside copy) shelving the current one first and taking an opened copy off the shelf only once it is saved |
| `CollectionMatcher` | Singleton | Shares a collection's models out over an army list and says, per unit, what it is short |
| `ArmyRosterBuilder` | Scoped | ArmyList → `RosterDocument`, the flattened battle sheet the `/roster` print view renders |
| `PortraitService` | Scoped | Resolves portrait URLs against `portrait-manifest.json`; graceful fallback if missing |
| `EffectiveStatsCalculator` | Scoped | Per-unit effective stats for a matchup (attacks, to-hit, to-wound, re-rolls, saves, strike priority; the rolls by `AttackResolver`'s own helpers) for the Matchup hero band, which also phrases its "This fight" line (`EffectiveStats.FightSummary`) |

Pages call `Repo.EnsureLoadedAsync()` (and `Portraits.EnsureLoadedAsync()`) before use; all loads are idempotent and cached.

### Combat simulation flow

1. `CombatEngine.Simulate(attacker, defender, context, iterations)` — builds attack groups **once** via `CombatResolver.PrepareAttackGroups` (weapon parsing, parry, sort by Initiative), then loops `ResolveRound` N times aggregating wins/wounds/CR breakdowns/distributions.
2. `CombatResolver.ResolveRound` — one full combat round: impact hits, attacks in initiative order, combat resolution (wounds + rank bonus + standard + charge + fear + outnumber + musician).
3. `AttackResolver` — one side's attacks: to-hit (WS table, rerolls from Hatred etc.), to-wound, armour/ward/regeneration saves, Killing Blow, Poisoned, Multiple Wounds, etc. Tier-3 roll modifiers from `UnitModifier` are wired in here, in the helpers that state what a roll needs and how it is re-rolled; the Deathblow and `EffectiveStatsCalculator` use the same ones.
4. Multi-round: `MultiRoundResult` + `BreakTestResolver` + `FleeAndPursueResolver` handle break tests and flee/pursue between rounds.

The Calculator layer is **stateless and UI-free** — it takes configured units and a `Random`, returns records. Keep it that way; this is what makes it testable.

## Conventions & Gotchas

- **Json vs Domain model split is strict.** `Models/Json/` records mirror JSON exactly and contain no logic. `Models/Domain/` wraps them with parsing/computed properties. Don't add `[JsonPropertyName]` business logic hybrids.
- **String keys → enums at the boundary.** JSON uses kebab-case string keys (`"orcs-and-goblins"`, `"handWeapon"`). Convert via the `*Extensions` classes (`FactionKeyExtensions.ToJsonKey()` / `TryFromJsonKey()`, same pattern for weapons/armour). New factions/weapons need both the enum member and the mapping entry.
- **Dirty data is expected.** Stat profiles contain `"*"`, `"-"`, and string numbers — handled by `NullableIntConverter`. Unit `options` can be `string[]` or `object[]` — handled by `OptionsListConverter`. Special rules and equipment are free text parsed by regex (`ParsedSpecialRules.Parse`, `EquipmentParser`). When parsing fails, prefer "unparsed but displayed" over throwing. `ParsedWeaponRules.Parse` is the exception: it reads WAR's structured weapon rules and fails the load on a marked rule it cannot condition. Which section and label a unit option gets in the editor (weapons, armour, equipment, mount, upgrades) is decided by `OptionLayout`, never in Razor, so the Builder and the calculator sort gear the same way.
- **Adding a game system** is a data exercise: create `wwwroot/data/{key}/` (manifest.json + a `core-rules.json` in upstream's format, as WAR's + factions/), then flip that system's `Enabled` flag in `GameSystems.All` (`Models/Domain/GameSystem.cs`). wap-v2 and wap-v3 are off until their data adopts that format; their old-format files are not read. All systems share the nine-stat M/WS/BS/S/T/W/I/A/Ld profile; a system's manifest may list any subset of `FactionKey` values. Saved army lists carry a `system` field (missing = wap-v2) and Builder autosaves are namespaced per system.
- **Character categories.** WAR's army files put characters under `Characters` and `Named Characters` (Skaven's under `Lords`), and all of them count toward the one Characters cap in `composition` (35%); WAR sets no Lords or Heroes cap of its own (see Composition limits below). `UnitCategoryExtensions.CharacterCategories` lists every category that holds characters, and `UnitCategoryExtensions.IsCharacterCategory()` is the check to use for "is this a character unit".
- **Troop type figures are per-system data**, in `core-rules.json`'s `troop-types`: ranks (null where the type forms no ranks, so no rank bonus), supporting attacks (rider, mount and no-split-profile), split profile, the special rules the type grants every model, Unit Strength (a value, or per Wound or per crew) and Line of Sight (with its ridden value), which decides what a Stomp reaches. A model stomps only by its Stomp rule. `GameDataRepository` maps each type by name to `BaseTroopType` and throws, naming core-rules.json, on a type with no member or a member with no type. The granted rules — a Chariot's Impact Hits (D6), a Monster's Terror and Stomp — are merged into `UnitConfiguration.EffectiveSpecialRules`; `UnitStrengthPerModel` works out a model's Unit Strength from its Wounds.
- **Composition limits are per-system data**, in `core-rules.json`'s `composition`: whole percentages (Characters, Core, Special, Rare, the single-unit cost limit) and the Duplicate Choices chart as formulas on the points bands, which `CompositionRules.DuplicateLimits` computes. WAR has no Lords/Heroes caps. A list may carry its own `CompositionOverrides` (a percentage or a flat points figure per limit); `CompositionRules.Resolve` is the one place that decides precedence, and both the validator and the builder's progress bars go through it.
- **Faction JSON is generated, not hand-written.** For `war`, the source of truth is the warhammer-armies-revamped repo: fix it there, then move the pin, never here. For wap-v2 and wap-v3, it is the WAP army book PDFs run through the Python extractors in `tools/extractors/` (the PDFs themselves live outside the repo). Fix systematic data issues in the extractors if possible; hand-edits to the JSON can be overwritten by a re-extract. Every option keeps its army book line in `raw`, so a parser fix can be replayed over already-extracted data without the PDFs: `python tools/extractors/reclassify_options.py Warhammer/wwwroot/data` (use `--dry-run` first). The script skips `war`, whose files are exported, not extracted.
- **Portraits**: run `tools/PortraitFetcher` (console app; supports per-faction and `--dry-run` args) to fetch WebP images from the Total War fandom wiki and regenerate `portrait-manifest.json`. It takes unit names from every system's `wwwroot/data/{system}/factions/{faction}.json`, one per slug, and leaves out character mounts unless the same unit is also listed in another category. `--dry-run` downloads nothing and leaves the manifest alone. It skips files that already exist and rebuilds the manifest by listing the folders, so hand-made unit cards survive a re-run; a new hand-made card goes in as `{slug}.webp` (320×480 WebP) plus its slug in the manifest. `PortraitService.Slugify` must stay in sync with the fetcher's filename slugging. Manual name mismatches go in `tools/PortraitFetcher/portrait-overrides.json`. `PortraitAssetTests` checks that every file is WebP and that the manifest matches the folders. The magic item spots the Armoury window circles on a card live in `wwwroot/data/item-pins.json`, keyed faction → portrait slug → item category, in pixels of the 320×480 card; the PortraitFetcher never touches it, and `ItemPinTests` checks that every entry names a real 2:3 card and stays on it, that byte-identical cards filed under several names carry the same spots, and that in the window's layout every circle stays clear of the boxes, the other items' leader lines and the other circles. The window shows a portrait only when it is card-shaped (2:3, read in the browser when it opens); the smaller wiki portraits (60×130, 120×260) get the drawn placeholder figure instead.
- **Builder state vs simulation state.** `UnitConfiguration.Loadout` (an `ArmyLoadout`) holds army-builder-only state: custom name, wizard level/lore/spells, magic banner, General/BSB flags, faction upgrade picks. The combat engine never reads `Loadout`. Simulation-relevant choices (model count, weapon, command group, modifiers) live directly on `UnitConfiguration`. The Builder renders `UnitConfigurator` with `ForArmyList`, which leaves out the calculator-only controls (frontage, "Fight with", faction abilities, custom modifiers) and sets `SelectedWeapon` from `ListedWeapon`, the weapon the entry bought.
- **Whose modifier.** `UnitConfiguration.AggregateModifier` (magic items included) is the rider's, `WholeModelModifier` (faction abilities and custom modifiers) the mount's: WAR's items apply to the rider only. Add a bonus to a characteristic through `UnitModifier.Modified`, which keeps it within 0-10. `ToHitModifier`/`ToWoundModifier` are stored with negative as easier; show `ToHitBonus`/`ToWoundBonus`, WAR's sign.
- **Two sources of one rule** are counted in `ParsedSpecialRules.Merge` only: a unit's rules and an item's, or a differently named rule in the unit's own list (Ancestral Grudge, an alignment, a Mark), which the parser merges in from `GivenBy`. The same rule twice in one list is one source. What a second source adds is `[JsonIgnore]`, so saved lists do not carry it.
- **What a rule gives by army** (Daemonic) is added in `UnitConfiguration.ScopeRules`, which knows the faction; the parser reads only what every army's version gives.
- **Faction abilities are modifiers.** Shadow Dances and Tree Aspects (Wood Elves) compile to `UnitModifier` instances via `UnitConfiguration.FactionAbilityModifiers`, flowing through `EffectiveSpecialRules`/`AggregateModifier` like magic items. The Calculator has no faction-specific enums — add new faction abilities the same way, not as engine special cases. (Tree Whack remains a rule-flag-gated attack mode in `AttackResolver`.)
- **A page's unhandled error stays on that page.** `MainLayout` wraps `@Body` in an `ErrorBoundary` keyed by path, so the navigation keeps working and a page already left cannot put its late error over the next one. Still catch what can be expected to fail where it happens, and say so on the page: the boundary replaces the whole page and whatever was built on it. Pages load a picked faction through `FactionPicker` for that reason. Load a saved list's faction before reading the list (`ArmyListSerializer.TryReadFaction`): read without the extras file, it loses its faction upgrades.
- **JS interop is minimal**: only `wwwroot/js/army-builder.js` (`window.armyBuilder`) for JSON file download, localStorage and `window.print()`. Builder autosaves the single active list to localStorage, and `/collection` autosaves the player's collection. The keys for lists and collections are defined in one place, `ArmyListStorage`, and namespaced per game system, all but the legacy list autosave (the active system's own key is in `GameSystemService`); a saved list that will not open is moved to its shelved key there rather than overwritten, and the collection page keeps a shelf of up to five set-aside collections (one that would not open or opened with warnings, and whatever New, Import or Open replaced), clearing or replacing nothing until the copy is written; a sixth copy lets the oldest go, and the page says so. The Builder writes the print key on the way to `/roster` rather than letting that page read the autosave, which is fire-and-forget and which a rename never triggers.
- **Styling**: the War Room theme (`Warhammer/docs/07-war-room-redesign.md`). Bootstrap 5.3 via CDN in `index.html`, re-pointed at `--wr-*` colour tokens at the top of `wwwroot/css/app.css`; fonts (Cinzel headings, Alegreya Sans body) self-hosted in `wwwroot/fonts` (OFL, Latin subsets), never from a font CDN, which would send every visitor's IP address to it without consent (GDPR). Markup names a role, never a hex value. **Sides are not statuses**: attacker/defender (Gauntlet: subject/opponent) use `text-attacker`, `bg-defender` etc.; `success`/`danger` mean OK/error only. Colour never carries meaning alone (WCAG 1.4.1): defender fills are hatched, and errors or failed limits get a `StatusIcon` plus text. No CSS framework tooling.
- **Printing is a print stylesheet, not a PDF library.** There is no backend to render PDFs and no JS dependency for it either: `/roster` is a light-on-white page and `app.css` carries an `@media print` block plus an `@page` A4 rule, so the browser's "Save as PDF" destination produces the file. Anything screen-only — the nav bar, the page's own buttons — carries `no-print`. Keep roster logic in `ArmyRosterBuilder` (tested) rather than in the Razor page (not tested).
- **Testing style**: deterministic tests use fixed-seed `Random` or direct resolver calls; probabilistic tests assert Monte Carlo results within tolerance bands. Follow existing patterns in `TestHelpers.cs`.

## Docs Map (two folders, different purposes)

- `Warhammer/docs/00-*.md … 08-*.md` — **design/spec** documents written before implementation (roadmap, architecture, data format, combat rules, combat audit, army builder plan, War Room redesign, collections). Good for intent and WAP rules details; code has since evolved past some specifics.
- `docs/*.md` (repo root) — **descriptive** docs of the implementation (overview, structure, combat-engine, data-models, components, limitations). Partially stale: written when only the Matchup page existed; says MSTest (actually xUnit) and old service lifetimes. Trust the code over these.
- `docs/limitations.md` — list of not-yet-implemented mechanics; check it before assuming a rule is simulated.

## Known Blind Spots

- No UI/component tests — only the C# layer is tested.
- Army builder v1 scope: single faction, no allies, characters are standalone entries (no unit attachment), baseline composition percentages only (faction quirks surface as warnings).
- Simulation covers close combat; shooting/magic phases are not simulated (magic items/spells matter only via stat/rule modifiers).
