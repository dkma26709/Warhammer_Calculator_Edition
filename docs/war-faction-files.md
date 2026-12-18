# The WAR data files

Moved from Anders1222/warhammer-armies-revamped `docs/faction-files.md` at
09007a6, with the converter it describes; this copy is the one kept current.

The army builder (this app) reads a game system as a folder of JSON files.
For WAR that folder is `Warhammer/wwwroot/data/war/`, and
`python tools/war-data/fetch.py` writes it from warhammer-armies-revamped's
army books, its hand-edited `src/<slug>.json` (its `docs/faction-source.md`
sets out the format): the converter in `tools/war-data/war_layout/` reads
them (`source.py`, Reading the books, below) and maps them onto the army
files (`builder.py`); nothing edits them by hand.
The system files are `manifest.json`, which the converter writes, and
`core-rules.json`, which fetch.py copies verbatim from upstream's
`src/core-rules.json` (below).
`war_layout/checks.py` holds the files to the books as read (The gate,
below), and `war_layout/builder.schema.json` is the JSON Schema it validates
each file against. fetch.py runs the converter and its checks on every
conversion, and a failed check aborts the fetch.

The mapping takes the builder's types as they are: a profile's `points` is a
number or `null`, a magic item's or upgrade's `points` a string, a spell's
`level` and `castValue` integers, a choice's `perModel` never `null`. The
builder reads with System.Text.Json, which throws on a string where it wants
a number and on `null` where it wants a bool, so a wrong type is not a
display fault but a faction that does not load.

## Reading the books

`war_layout/source.py` reads each army book into the record the mapping
takes: per army its `id` and `name` (the book's `meta` slug and army), its
`rules`, `items`, `upgrades`, `lores` and `units`. Each value is what the
book prints, by upstream's `src/template.typ`, in page order:

- `rules`: the rules of the `special-rules` chapter titled ARMY SPECIAL
  RULES, which every book has once, `{name, text}`, with `tables`, each
  table's rows, where the text holds one. Another `special-rules` chapter is
  prose, and not read, when its title is one the reader knows as prose (the
  Empire's THE CULT OF ULRIC); any other title fails the fetch.
- `items`: the items of every `magic-items` chapter, `{category, name, cost,
  type, only, bound, oneUse, common, chapter, text}`, `category` its
  section's, `type` its types joined with " and " (a weapon naming none is a
  "Hand weapon").
- `upgrades`: the upgrades of every `upgrades` chapter, `{chapter, group,
  name, cost, only, bound, oneUse, text}`, `chapter` the chapter's title,
  `group` its group's name or `null`, a price list's cost `[who, price]`
  pairs.
- `lores`: each `lore` chapter, `{name, spells}`, a spell `{name, level,
  cast, text}`. A special character's own spell is a spell of a lore named
  for the units chapter it is in.
- `units`: every unit of the `units` chapters (CREDITS are not units):
  `name`, `chapter`, `category` (the chapter's: Characters, Lords, Heroes,
  Special Characters, Mounts, Core, Special, Rare), `subtitle`, `solo`,
  `compact`, `profiles` (`{name, M, WS, BS, S, T, W, I, A, Ld, points, id}`,
  a row's empty value `null`), each field under its key in camelCase in the
  order the page sets them, then `section` (`characters`, `mounts`, `core`,
  `special` or `rare`), `tier` (`lord`, `hero` or `null`), `named` and
  `optionGroups`.

A field is the line the page prints: `unitSize` "10-30", "10+" or "1";
`troopType` the type with its keywords in brackets; `equipment` and
`specialRules` the names joined with ", ", or, with no names, the block under
the label; any other line as written. A block - `magicItems`, `upgrades`,
`notes` and a field's `*Body` - is `{name, text}` per rule when it is named
rules alone, a list of strings when it is one flat list, and text otherwise.
`options` is the printed lines, `{raw, text, cost, perModel, limit, sub}`,
the price read back off each: the mapping does not read them, but the name
search under Units counts their words.

A body is text as a description holds it: a paragraph a line, a list item a
"• " line and a nested one "  - ", a named rule "Name: text", a table a row a
line with its cells divided by " | ", a run-in head its name, a chart's
caption in capitals. A diagram has no words, and a special character's own
spell is its lore's, not the field's.

`optionGroups` are the option lines' kinds and typed keys (faction-source.md,
Options), camelCased, each default applied: a menu selects `one` unless it
says `any`, with `min` 0 and `max` 1 (all its choices for `any`) unless it
says otherwise; a line on its own is `any` with `max` 1, or `count` when it
says how many; a command line applies to the unit's first profile unless its
`applies-to` names another or is `null`, for none; a mount choice is the
book's unit of its name, case aside, unless its `unit` names another or is
`null`, for none; a choice is named by its `name`, else its `rule`, else
"Battle Standard", "Magic Standard", "Magic Items" or its role's word, else
its text less the bracket its condition or profile came from. `raw` is the
printed line, its price in the one wording the page prints. The ids are
minted from the names as upstream mints them (`war_layout/ids.py`).

A book holding a chapter kind, unit field, block or option kind the reader
does not know fails the fetch, the data folder unchanged, and so does a
`special-rules` chapter it knows neither as ARMY SPECIAL RULES nor as prose, a
book without exactly one ARMY SPECIAL RULES chapter, a spell block outside a
unit's field, which no lore would take, and a key upstream's template did not
allow at the pin. The reader keeps the template's key lists for every object
it reads: the book, its `meta`, a chapter by its kind, an army rule, an
upgrades group, a magic-items section, an item, an upgrade and its price
list's entries, a spell, a unit's fields, a profile row, a unit size, a troop
type, a body's blocks by kind, a weapon's or armour's profile, a list item, a
run, and an option line by its place (a menu's head, a line with no choices, a
menu's choice) and its kind (a choice taking its menu's), a line holding
`choices` or `options` but not both and a menu's choice no `choices` of its
own. So a new key in any of them cannot be dropped unread. Keys the template
allows that the mapping does not read are allowed and left unread: layout (a
list's `tight`, a diagram's `fraction` and `span`), the intros and prose of
the chapters other than ARMY SPECIAL RULES and of upgrades groups and
magic-items sections, an upgrades group's `note`, `credits`, the `meta`
`cover` and `based-on`, a unit's `limits` and `labels`; a prose chapter is
not read at all.

## Layout

```
manifest.json
core-rules.json
factions/
  beastmen.json
  beastmen-extras.json
  ...
  wood-elves.json
  wood-elves-extras.json
```

Every converted file is UTF-8 with LF line endings, `indent=1`, non-ASCII
kept. fetch.py replaces every file in the folder with them and
`core-rules.json`.

| file | shape |
|---|---|
| `manifest.json` | `{"system": "war", "factions": [<key>, ..]}`, the keys sorted |
| `core-rules.json` | upstream's `src/core-rules.json`, byte for byte |
| `factions/{key}.json` | `{factionName, units}` |
| `factions/{key}-extras.json` | `{factionName, armySpecialRules, magicItems, loresOfMagic, factionUpgrades}` |

`factionName` in both faction files is the faction's `name`.

`core-rules.json` is the rulebook's own data, in upstream's format: its seven
sections are `special-rules`, `magic-items`, `spells`, `troop-types`,
`weapons`, `rolls` and `composition`, and upstream's `src/template.typ`
defines every field. fetch.py checks only that it holds exactly those seven,
so a new upstream section fails the fetch until fetch.py knows it. The app
reads five: the charts (`rolls`, as formulas it computes), the weapons and
armour, the troop types, the composition limits and the Duplicate Choices
chart, and the common magic items, which it shapes as a faction's are (the
name in capitals by the rule below, the cost as text). The converter writes
no `composition.json` or `common-magic-items.json`: the app reads both from
`core-rules.json`.

## Faction keys

An army's key is its slug, the name of its `src/<slug>.json`, except two,
which take the key the builder already has for them:

| slug | key |
|---|---|
| `empire` | `the-empire` |
| `orcs-goblins` | `orcs-and-goblins` |

## Units

Each unit becomes one builder unit, keeping its `name` (in
normal case, below) and all its profiles, with one exception: a **generic character
entry is split**. A unit whose `section` is `characters`, that is not
`named`, that does not have the Mixed Unit special rule, and that has two or
more profiles with numeric `points` becomes one builder unit per priced
profile, in profile order. (A Mixed Unit's priced profiles are models of one
unit, not alternatives.) Each takes that profile's printed name; its
`profiles` are that profile, then every profile whose points are not numeric
(a mount, a crew) in source order; and its options
are only the groups, at every depth, whose `appliesTo` is `null` or that
profile, and within them only the choices whose own `appliesTo` is `null` or
that profile. A group left with no choices is dropped. Every other field is
copied to each. The Empire's COMMANDERS is the builder's General (with the
Griffons, which are General only) and Captain (with the Battle Standard,
which a Captain carries).

The source writes an entry's heading in capitals, and the reader keeps it so;
the builder lists it in normal case, as it lists a split entry's profile
names. A `name` with no lower-case letter is spelt, in this order of
preference:

1. as one of the entry's own profiles spells it, if one has the same name
   ignoring case and is not itself in capitals (MASTER ENGINEER is "Master
   Engineer");
2. as the army's book spells the whole name elsewhere, within one of its
   strings (rules, notes, option lines, items), opening on a capital and with
   no word of two letters or more in capitals bar a Roman numeral; the
   commonest such spelling if there are several, the first met of those
   equally common (SISTERS OF SIGMAR is "Sisters of Sigmar");
3. by rule: each word capitalised, as is the letter after a hyphen and after
   an apostrophe that opens a word; of, the, and, on, in, to, with, from, by,
   over, a, an, von, van, da and de in lower case unless first, whatever
   punctuation is round them bar an apostrophe, which is the word's own ("OF,"
   is "of,", but "IN'" is "In'"); a Roman numeral left in capitals (BIG 'UNS is
   "Big 'Uns", BE'LAKOR "Be'lakor").

Army rules, items and upgrades in the extras are spelt the same way, by
steps 2 and 3 (see Extras); the app spells a common item's name in capitals
by step 3 alone when it reads core-rules.json; lore and spell names are
copied as printed. Only the case changes, the printed name's spacing kept,
so a name lower-cases to the same slug it did and no id moves; the gate
fails a name that changes more.

The builder reads a saved list's units by name ignoring case, so lists saved
under the old capitals still find them.

A unit has every key, `null` when the entry has none, in this order:
`name`, `category`, `profiles`, `troopType`, `baseSize`, `equipment`,
`magic`, `options`, `specialRules`, `upgrades`, `notes`, `unitSize`, `crew`,
`mount`, `drawnBy`, `pointsCost`.

| category | builder category |
|---|---|
| Characters, Lords, Heroes | unchanged |
| Special Characters | Named Characters |
| Mounts | Character Mounts |
| Core, Special, Rare | unchanged |

A category outside the table fails the gate.

- `profiles`: `{name, M, WS, BS, S, T, W, I, A, Ld, points}`, stats as the
  book has them (an integer or a string such as "D6"). `points` is the
  number, or `null` for anything else ("-", none). No `id`.
- `pointsCost`: the first numeric `points` among the unit's profiles, else
  `null`.
- The text fields - `troopType`, `baseSize`, `equipment`, `magic`,
  `specialRules`, `upgrades`, `notes`, `unitSize`, `crew`, `mount`, `drawnBy`
  - are strings. A string stays as it is, except that `specialRules` drops
  a trailing comma the book prints (the builder reads one as a list cut
  short); a list of strings is joined one a line; a list of named rules is
  the names joined with ", " for `specialRules`, and `name: text` one a line
  for the others.
- Nothing else is written: not the `*Body` companions, not `chapter`,
  `subtitle`, `solo`, `compact`, `id`, `section`, `tier`, `named`, the
  printed `options` lines, the handlers, `magicItems` or the gift lists.

## Options

`options` maps `optionGroups`, and is `null` when that yields nothing. A
choice is `{name, points, perModel}`, with `replaces` when the choice has
one; `points` is a number or `null`, and `perModel` is always a bool (a price
per Crew or per Gnoblar counts as `false`). A choice's nested groups map, the
same way, into the option's `subOptions`; for equipment and mounts the
nested groups of all the choices are joined. `subOptions` is `null` when
empty, never `[]`, which the builder would render as nothing.

| kind | builder option |
|---|---|
| `equipment` | `{type: "equipment", action, replaces?, choices, raw, subOptions}`. `action` is `replace` if any choice replaces something, else `choose` for several choices, else `add`. `replaces` is set when every choice replaces the same thing |
| `mount` | `{type: "mount", action: "choose", choices, raw, subOptions}` |
| `command` | one per choice: `{type: "command", role, points, raw, subOptions}`. `role` is `Leader`, `Musician` or `Standard Bearer`; `raw` is the group's line for one choice, else the choice's; `subOptions` are the choice's nested groups |
| `magicStandard` | `{type: "magic_standard", pointsLimit, raw}` |
| `magicItems` | `{type: "magic_items", pointsLimit, appliesTo, raw}`, `appliesTo` the printed name of the profile the line names, else `null`; then for each family in `families`, `{type: "faction_upgrade", factionUpgrade, raw}` |
| `battleStandard` | `{type: "battle_standard", points, raw}`, the group's points or else its first choice's |
| `wizardLevel` | one per choice: `{type: "wizard_upgrade", upgrade, points, perModel, raw}`, `raw` as for `command` |
| `factionUpgrade` | `{type: "faction_upgrade", factionUpgrade, pointsLimit, points, perModel, raw}`. `points` and `perModel` only when the group is one priced choice; otherwise `null`, and the builder sums the entries picked |
| `specialRule`, `upgrade`, any other | one choice: `{type: "upgrade", upgrade, points, perModel, raw, subOptions}`. Several with `select: "one"`: `{type: "upgrade", upgrade, raw, subOptions}`, labelled with the menu line's first line without its colon, a sub-option `{type: "upgrade", upgrade, choices: [choice], raw}` per choice. Several with `any` or `count`: one flat upgrade per choice, `raw` the choice's |

`factionUpgrade` is the family id with "-" read as "_": `blessed-spawnings`
is `blessed_spawnings`, the key of the family in the extras. A unit carries
at most one option per family, at any depth, the first met: the builder
charges each option naming a family, so a second would charge twice.

The builder compares a `magic_items` option's `appliesTo` to the unit's
name, then falls back to the option with no `appliesTo`, then to the
smallest `pointsLimit`. A split unit's allowance therefore names it; an
unsplit unit whose line names a profile ("A Champion may take ...") gets
one of the fallbacks.

## Extras

An army rule's, item's and upgrade's `name` is in normal case: with no
lower-case letter it is spelt as its army book spells it elsewhere, else by
rule, as a unit's is (steps 2 and 3 under Units). A lore's and a spell's name
are copied as printed.

A saved list's faction upgrade, magic item and banner picks take the data's
spelling on load, so a list saved under the old capitals shows them as taken;
a name the data does not hold is kept as saved.

- `armySpecialRules`: the faction's `rules`, `{name, description}`.
- `magicItems`: the faction's `items`, `{name, points, category,
  description, restriction}`, `restriction` the item's `only` or `null`.
- `loresOfMagic`: `{name, attribute, spells}`. The spell whose level is "Lore
  Attribute" is not a spell: its text is the lore's `attribute`, `null` when
  the lore has none. A spell is `{name, level, castValue, description, type:
  null}`; `level` is 0 for the "Signature Spell" and the number otherwise,
  any other level failing the gate; `castValue` is the leading integer of
  the casting value ("7+" is 7), else 0. `spells` is always a list.
- `factionUpgrades`: `{family: [{name, points, description}]}`, the family
  the id of the upgrade's chapter as `factionUpgrade` writes it, `{}` when the
  faction has none. The Dwarfs' runes are one family, `runic_items`, here;
  filing them under the builder's rune item categories is still to do.

| item category | builder category |
|---|---|
| `weapon` | `magic_weapon` |
| `armour` | `magic_armour` |
| `talisman` | `talisman` |
| `arcane` | `arcane_item` |
| `enchanted` | `enchanted_item` |
| `standard` | `magic_standard` |

A category outside the table fails the gate.

A cost is written as a string: a number as itself (`45` is "45"), no cost as
"0", a tiered cost joined with "/" ("25/50/100"), and a per-model price list
one `who price` pair a line ("Characters free", "Cavalry/Infantry 1 point
per model"). The builder parses the string as a number and counts anything
else as 0.

## What is not written

`core-rules.json` is not the converter's: fetch.py copies it as upstream has
it, and nothing here maps or checks its contents beyond holding exactly its
seven sections.

## The gate

`check_layout` in `tools/war-data/war_layout/checks.py` holds the builder's
files to the books they were mapped from, as `source.py` reads them. fetch.py
runs it on every conversion; a failure is printed and aborts the fetch,
leaving the data folder unchanged and writing no stamp. It fails when:

1. a file does not conform to its entry in `war_layout/builder.schema.json`
   (`manifest`, `faction`, `extras`): an
   unknown option type or unit category, a unit with no profiles, a string
   where the builder wants a number or the reverse, a `null` `perModel`;
2. a record is missing or misnamed: a unit that does not yield its builder
   units, in order (one, or one per priced profile), or an unsplit one whose
   name is more than its printed name in another case; an item, army rule,
   upgrade or spell that is not in the extras by name, or is there more times
   than the faction has it; an item, army rule or upgrade whose name is more
   than its printed name in another case; a manifest key with no files, or
   files with no key, or a `system` other than "war";
3. a printed option line does not reach the builder: for every group, its
   line or every one of its choices' lines is the `raw` of some option, at
   any depth, in the units its entry yields;
4. a `faction_upgrade` names a family the extras do not define, or a unit
   names one family twice;
5. the builder's own data tests would fail: a line pricing "Magic Items ...
   N points" on an option that is not `magic_items` or `faction_upgrade`, or a
   unit with a `magic_items` option that resolves to no allowance;
6. a split gives two units of a faction one name, which the builder keys
   saved lists by.

`fetch.py --report` then prints, per army, the builder units, the entries split
and the options by type; the names the source itself repeats within an army;
the unit names in capitals that fell to the rule, the book having no spelling
of them, and how many army rule, item and upgrade names did; and any name in
capitals that did not come out in normal case;
and the units with no `pointsCost` and no `unitSize` that are not Character
Mounts, which the builder files as Character Mounts whatever their category.
