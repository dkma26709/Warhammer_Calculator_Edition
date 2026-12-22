# Collections — Design & Plan

Status: steps 1 to 3 built (model and matcher, the `/collection` page, the Builder check). Login and storage beyond the browser wait on the deployment question (see Later).

## Goal

A player records the models they physically own, as a **collection**. Any army list can then be checked against a collection: can this list be put on the table with these models, and if not, what is short?

The collection is its own page and its own thing. It does not change how the Builder builds lists; the Builder only gains a check against a chosen collection.

## Concept

A collection entry is a unit set up exactly as the Builder sets up a unit — the same unit editor, the same option picks — plus two things the Builder has no use for:

- **Pins.** Which choices the owner has fixed. A Saurus Scar-Veteran entered *on a Cold One* with the mount pinned can only stand in for a mounted Scar-Veteran; a unit of State Troops with spears pinned can only be used with spears. A choice left unpinned means *any*: "20 State Troops, weapon not pinned" covers spears, halberds or hand weapons.
- **A note.** Free text per entry: "magnetised arms", "unpainted", "on loan from Anders".

Checking a list means sharing out the collection's models across the list's units. Each list unit needs a number of models in a particular setup; each collection entry supplies models to the units it is compatible with.

## Data model

### What is reused

`UnitConfiguration` is used unchanged for the entry's setup. Its army-list form already holds every physical choice:

| Physical choice | Where it lives on `UnitConfiguration` |
|---|---|
| Unit | `ResolvedUnit.Name` |
| Model count | `ModelCount` |
| Equipment, mount (e.g. the Scar-Veteran's Cold One / Horned One / Aggradon) | `SelectedUpgrades` (option index → choice index; absent = nothing taken) and `SelectedMultiUpgrades` |
| Champion, musician, standard | `HasChampion`, `HasMusician`, `HasStandardBearer` |
| Command models' own gear | `SelectedCommandUpgrades` |
| Battle Standard Bearer | `Loadout.IsBattleStandardBearer` (on a collection entry, read as *can be BSB*; see Decisions) |

`SelectedWeapon` is **not** a separate choice in army-list mode: `UnitOptionsEditor` derives it from the equipment picks (`Configuration.SelectedWeapon = Configuration.ListedWeapon`). Matching therefore compares the option picks and ignores `SelectedWeapon`.

Not physical, and ignored by the check: magic items, magic banner, wizard level, lore and spells, General, faction upgrades (Blessed Spawnings, runes), modifiers, Shadow Dances and Tree Aspects, custom name, frontage.

### What is new

The pins and note cannot go on `UnitConfiguration` without the Builder and engine carrying them, and the configuration cannot express "unpinned" on its own: absence in `SelectedUpgrades` already means "none taken", so "no spears" and "didn't say" look the same. So each entry wraps the configuration:

```
CollectionEntry
├── Id             Guid — stable, so a later database can key notes or history on it
├── Faction        FactionKey
├── Configuration  UnitConfiguration (unchanged)
├── Pins           which choices are fixed:
│                    - a set of option indices (equipment, mount, upgrade groups)
│                    - flags for champion / musician / standard
│                    - the command sub-option picks, as a group
├── CanBeBattleStandardBearer
│                  read from Configuration.Loadout.IsBattleStandardBearer, so the
│                  editor's own BSB toggle sets it and needs no extra control
└── Note           string, empty by default

Collection
├── Name           "Daniel's models"
├── System         the game system it was entered against
└── Entries        list of CollectionEntry, across any number of factions
```

One collection holds a player's whole shelf, every faction in it.

### Storage and file format

Same pattern as army lists:

- A `CollectionDto` with schema `wap-collection/v1`, system, name and entries. Each entry's setup is written as the existing `ArmyListUnitDto`, so the serializer's unit mapping is shared rather than copied; the entry adds `id`, `faction`, `pins` and `note` beside it. Entries are read one at a time, so a malformed one costs itself and not the file; a file with another kind of schema (an army list) is refused.
- A `CollectionSerializer` alongside `ArmyListSerializer`, reusing its unit-to-DTO and DTO-to-unit steps (extracted into a shared helper both call, not duplicated).
- Storage goes through `ICollectionStore`, so a store behind a login replaces one registration. Today's `LocalStorageCollectionStore` uses the key `warhammer.collection.{system}`, defined in `ArmyListStorage` with the others. Every write reports whether it landed.
- A **shelf** under `warhammer.collection.shelved.{system}` keeps up to five saved collections no edit may overwrite, newest first, each with why and when it was set aside (`CollectionShelf`). A collection goes on it when it would not open, when it opened with warnings (part of it would be lost in the next save), and before New, Import or opening a shelved copy replaces the collection on screen. A copy the shelf already holds is not added twice. Nothing is cleared or replaced until its copy is written; when storage is full the page says so and leaves things as they are. A sixth copy lets the oldest go, and the page says which. A shelved copy that opens with warnings stays on the shelf; one that opens cleanly leaves it once it is saved as the collection (`CollectionReplacer`). While the saved collection is not open, shelved copies cannot be opened either, since saving one would overwrite it.
- Army data that cannot be fetched is not the same as a file that cannot be read: the serializer raises `CollectionDataUnavailableException`, and the page leaves the saved collection alone. One entry that cannot be read is skipped with a warning; the rest still loads.
- JSON export and import, which is also how a second person's collection reaches your browser until there is a backend.

**Per system.** Option picks are stored as indices into the unit's options, so a collection is tied to the system it was entered in, exactly as a list is, and a file from another system is refused. In practice that system is WAR: it is the ruleset in use, and the WAP systems are no longer played.

**Options fingerprint.** Indices also move when a WAR data refresh adds, removes or reorders a unit's options, and picks and pins would then point at different choices without a word. Each saved entry carries `OptionFingerprint.Of` its unit's options (types, roles, upgrades and choice names in order, prices left out). A load that finds a different fingerprint keeps the entry and warns the player to check its choices and pins, which also shelves the collection as saved. Saved army lists carry the same index hazard and have no fingerprint yet.

## The check

### Compatibility

A collection entry can supply a list unit when:

1. Same faction and same unit name.
2. For every **pinned** choice on the entry, the list unit's pick is the same. Pinned "no mount" matches only a list unit on foot; pinned "Cold One" matches only a Cold One.
3. Unpinned choices are ignored.
4. A list unit that is the Battle Standard Bearer needs an entry marked *can be BSB*.

### Sharing out models

Entries can split: 20 State Troops with spears can supply two blocks of 10. Characters are always one model.

Command models are counted per entry: an entry with a standard pinned (or left unpinned and assumed present) can give its standard to **one** list unit, because it is one physical model. The same for the Leader (champion) and musician. Pinned command gear binds only those command models: the rank and file of an entry whose Leader carries a pistol still fill a block that takes no Leader.

The allocation is done per faction:

1. Order the list's units by how few compatible entries each has — the hardest to fill first.
2. For each unit, draw its command models and then its rank and file from its compatible entries, **most pinned first**, so the specific models go where only they fit and the "any" entries are kept for the gaps.
3. When nothing that fits is free, move a model already drawn for another unit to a different entry that fits it too, following the chain as far as it goes (augmenting paths, as in maximum bipartite matching).
4. Record what each unit received and what it is short.

Step 3 makes the answer exact: a list is called unbuildable only when no way of sharing the models would build it, whatever order the collection is in. The first version left it out, and a block without command could use up the only box with command models while a plain box stood idle. Three fixed drawing orders were tried instead, and each failed on another list: units with command first on ties, command models held back, and all command models drawn before any rank and file.

### Result

```
CollectionCheckResult
├── per list unit:  needed, supplied, which entries supplied it, shortfall reasons
│                   ("needs a standard bearer", "needs Shields, but 10 are pinned to pikes")
└── IsBuildable:    true when no unit is short
```

Lives in a new `CollectionMatcher` service under `Services/`, pure C# with no UI dependency, like `ArmyListValidator`, so the matching rules are tested directly.

## UI

### `/collection` page (new)

- Nav link beside Builder.
- Header: collection name, export / import, new.
- Left: faction picker and the existing add-unit list (as the Builder's Add units panel).
- Middle: the entries, grouped by faction, each showing unit name, model count, a one-line summary of its pinned choices, and the note. An entry opens in place to edit, with `UnitConfigurator` in army-list mode and:
  - a **pin toggle** beside each physical option group, and a row of command pins;
  - the note field;
  - the non-physical panels hidden (magic items, banner, lore, General, faction upgrades, modifiers) and the points total hidden. Option labels keep the points the book prints beside them.

The pin toggles need a hook in `UnitOptionsEditor`: a new optional parameter carrying the entry's pins and a callback for toggling one. When the parameter is not set the editor renders exactly as today, so the Builder is untouched. The hide-the-non-physical switch is a second optional parameter on `UnitConfigurator`, in the same way.

Autosave on every change, as the Builder does.

### Builder (changed)

- The validation band gets a **"Check against collection"** picker: none (default), my collection, or an imported one. Picking one shows what loading it skipped or warned about.
- With a collection picked, a covered unit row reads "covered 20 / 20", and a short one reads "not covered:" with its shortfall reasons. The count is left off a short row, because a unit with every model but no Leader would otherwise read "20 / 20" and short at once.
- The shortfalls also appear as validation lines in the band, as warnings — a list you can't build yet is not an invalid list.

The Roster page is not changed.

## Build order

Each step lands as its own PR with tests.

1. **Model and matcher.** `CollectionEntry`, `Collection`, pins, `CollectionDto`, `CollectionSerializer` (with the unit-mapping extraction from `ArmyListSerializer`), `CollectionMatcher`. xUnit tests on real data via `TestHelpers.CreateRepository`: Scar-Veteran mounted vs on foot, spears pinned vs unpinned, one unit split across two list blocks, a standard claimed by only one block, the specific-vs-any competition case.
2. **Collection page.** Route, nav, entry list, edit pane with pins and note, autosave, export / import. Checked in a real browser with the existing Playwright harness, cold-loading `/collection` in a fresh tab.
3. **Builder check.** The picker, owned / needed per row, warnings in the band.

## Later (not in this plan)

- **Login and shared storage.** Waiting on where Anders has deployed the app. If it runs the Docker image, a small ASP.NET backend with SQLite in the same container; if it is static hosting, a different route. The collection model above does not change either way — only the storage behind it.
- **Pooling.** Checking a list against two or more collections added together.
- **Campaign overview.** Everyone's collections side by side per faction.

## Decisions

Settled with DKM, 2026-12-16:

1. **One collection per system.** WAR is the ruleset in use, so there is no cross-system matching.
2. **An unpinned command flag counts as present.** Unpinned means any, for champion, musician and standard alike.
3. **The Battle Standard Bearer is a capability, not a pin.** An entry is marked *can be BSB*; only a marked entry can fill a list's BSB. A marked entry can still fill the same character without the standard. Unmarked means *cannot*, the one place where leaving something unset does not mean any.
