# Moved from Anders1222/warhammer-armies-revamped export.py (the gate on the builder's files) at 09007a6; this copy is the one the app runs.
from __future__ import annotations

import re
from collections import Counter, defaultdict
from pathlib import Path

from . import builder
from . import schema as war_schema

BUILDER_SCHEMA = Path(__file__).parent / "builder.schema.json"


# --- the gate: the builder's files ----------------------------------------------

# The builder's test: a line that prices magic items must be read as an allowance.
MAGIC_ITEMS_LINE = re.compile(r"Magic Items.*?\d+\s*points", re.I)

LAYOUT_KINDS = {"manifest.json": "manifest", "composition.json": "composition",
                "common-magic-items.json": "commonMagicItems"}


def layout_kind(rel: str) -> str:
    """The schema entry a file of the layout answers to."""
    return LAYOUT_KINDS.get(rel) or ("extras" if rel.endswith("-extras.json") else "faction")


def all_options(opts) -> list[dict]:
    """Every option of a list, sub-options included, in order."""
    return [x for o in opts or [] for x in [o] + all_options(o.get("subOptions"))]


def all_groups(groups: list[dict]) -> list[dict]:
    """Every formatVersion 2 group of a unit, nested ones included."""
    return [x for g in groups
            for x in [g] + [n for c in g["choices"] for n in all_groups(c.get("options", []))]]


def allowance(unit: dict) -> int | None:
    """A unit's magic-item budget as the builder resolves it, or None if it has none."""
    mi = [o for o in unit["options"] or [] if o["type"] == "magic_items"]
    if not mi:
        return None
    name = unit["name"].strip().casefold()
    hit = (next((o for o in mi if (o["appliesTo"] or "").strip().casefold() == name), None)
           or next((o for o in mi if o["appliesTo"] is None), None))
    if hit is not None:
        return hit["pointsLimit"] or 0
    return min((o["pointsLimit"] for o in mi if o["pointsLimit"] is not None), default=0)


def respelt(records: list[dict], text: str, written: list[str], kind: str, where: str,
            fail, rep: dict) -> list[str]:
    """The records' names as the builder spells them, failing one that differs from
    the printed name in more than case: its slug, and its id, must stay the same.

    The report counts those spelt by rule, and lists a name `written` in the
    builder's files that was in capitals and did not come out in normal case.
    """
    names, capitals = [], set()
    for rec in records:
        name, how = builder.spelling(rec["name"], text)
        if name.casefold() != rec["name"].casefold():
            fail(f"{where} {kind}: {rec['name']} is named {name!r}, more than a change of case")
        if how == "rule":
            rep["recordsRuled"][kind] += 1
        if builder.in_capitals(rec["name"]):
            capitals.add(rec["name"].casefold())
        names.append(name)
    rep["notNormal"] += [f"{where}/{w}" for w in written
                         if w.casefold() in capitals and not builder.normal_case(w)]
    return names


def check_layout(data: dict, files: dict[str, object], fail) -> dict:
    """Verify the builder's files against the bundle they were mapped from.

    Returns what the build report says of them.
    """
    rep: dict = {"factions": {}, "sourceDuplicates": [], "remapped": [], "ruleSpelt": [],
                 "recordsRuled": Counter(), "notNormal": []}

    # 5. Every file conforms to its entry in the builder schema.
    if BUILDER_SCHEMA.exists():
        schema = war_schema.load(BUILDER_SCHEMA)
        for rel, value in files.items():
            ref = {**schema, "$ref": f"#/$defs/{layout_kind(rel)}"}
            for e in war_schema.validate(value, ref):
                fail(f"{rel}: schema: {e}")
    else:
        fail(f"schema: {BUILDER_SCHEMA} is missing")

    # 6. The system files: the manifest lists exactly the armies written.
    manifest = files["manifest.json"]
    units_files = {rel[len("factions/"):-len(".json")] for rel in files
                   if rel.startswith("factions/") and not rel.endswith("-extras.json")}
    if manifest["system"] != "war":
        fail(f"manifest.json: system is {manifest['system']!r}, not 'war'")
    if set(manifest["factions"]) != units_files:
        fail(f"manifest.json: factions differ from the files written: "
             f"{sorted(set(manifest['factions']) ^ units_files)!r}")
    for key in units_files:
        if f"factions/{key}-extras.json" not in files:
            fail(f"factions/{key}-extras.json is not written")
    if len(files["common-magic-items.json"]) != len(data["rulebook"]["items"]):
        fail(f"common-magic-items.json: {len(files['common-magic-items.json'])} items, "
             f"the rulebook has {len(data['rulebook']['items'])}")
    written = [i["name"] for i in files["common-magic-items.json"]]
    common = respelt(data["rulebook"]["items"], builder.book_text(data["rulebook"]), written,
                     "common items", "rulebook", fail, rep)
    if written != common:
        fail("common-magic-items.json: the items are not the rulebook's, in its order")

    for slug_, fac in sorted(data["factions"].items()):
        key = builder.faction_key(slug_)
        units = files.get(f"factions/{key}.json", {}).get("units", [])
        extras = files.get(f"factions/{key}-extras.json", {})

        # 7. Every entry yields its builder units in order: itself, or one per
        # priced profile. An unsplit entry's name differs from the printed one
        # in case alone, so its slug, and every id, is the same.
        derived: list[tuple[dict, list[dict], bool]] = []
        text = builder.book_text(fac)
        pos = 0
        for unit in fac["units"]:
            priced = builder.split_profiles(unit)
            spelt, how = builder.name_spelling(unit, text)
            names = [p["name"] for p in priced] if priced else [spelt]
            got = units[pos:pos + len(names)]
            pos += len(names)
            if [u["name"] for u in got] != names:
                fail(f"{key}: {unit['name']} yields {[u['name'] for u in got]!r}, not {names!r}")
            derived.append((unit, got, priced is not None))
            if priced:
                continue
            if spelt.casefold() != unit["name"].casefold():
                fail(f"{key}: {unit['name']} is named {spelt!r}, more than a change of case")
            # What the comparison above cannot see, as it asks the code that
            # wrote the name: which names fell to the rule, and whether a name
            # in capitals came out in normal case.
            if how == "rule":
                rep["ruleSpelt"].append(f"{key}/{spelt}")
            if got and builder.in_capitals(unit["name"]) and not builder.normal_case(got[0]["name"]):
                rep["notNormal"].append(f"{key}/{got[0]['name']}")
        if pos != len(units):
            fail(f"{key}: {len(units) - pos} builder units come from no entry")

        # ... and every record of the faction is in the extras, by name, an
        # item's, upgrade's or army rule's in the builder's spelling of it.
        written = {
            "army rules": [r["name"] for r in extras.get("armySpecialRules", [])],
            "items": [i["name"] for i in extras.get("magicItems", [])],
            "upgrades": [u["name"] for us in extras.get("factionUpgrades", {}).values()
                         for u in us]}
        for what, want, have in (
                ("army rules", respelt(fac["rules"], text, written["army rules"], "army rules",
                                       key, fail, rep), written["army rules"]),
                ("items", respelt(fac["items"], text, written["items"], "items", key, fail, rep),
                 written["items"]),
                ("upgrades", respelt(fac["upgrades"], text, written["upgrades"], "upgrades",
                                     key, fail, rep), written["upgrades"]),
                ("spells", [s["name"] for lo in fac["lores"] for s in lo["spells"]
                            if s["level"] != "Lore Attribute"],
                 [s["name"] for lo in extras.get("loresOfMagic", []) for s in lo["spells"]])):
            missing = Counter(want) - Counter(have)
            if missing:
                fail(f"{key}: {sum(missing.values())} {what} not in the extras, e.g. "
                     f"{list(missing)[:3]!r}")
            # ... and nothing else, nor anything twice that the source has once.
            extra = Counter(have) - Counter(want)
            if extra:
                fail(f"{key}: {sum(extra.values())} {what} in the extras that the source does "
                     f"not have, e.g. {list(extra)[:3]!r}")

        # 8. Every printed option line reaches the builder: a group's line, or
        # each of its choices' lines, is an option's raw in a unit of its entry.
        for unit, got, _ in derived:
            raws = {o["raw"] for u in got for o in all_options(u["options"])}
            for g in all_groups(unit["optionGroups"]):
                if g["raw"] not in raws and not all(c["raw"] in raws for c in g["choices"]):
                    fail(f"{key}: {unit['name']} option line reaches no builder unit: "
                         f"{g['raw'][:60]!r}")

        families = extras.get("factionUpgrades", {})
        for u in units:
            opts = all_options(u["options"])
            # 9. A faction upgrade names a family the extras define, once per unit.
            named = Counter(o["factionUpgrade"] for o in opts if o["type"] == "faction_upgrade")
            for fam, n in named.items():
                if not families.get(fam):
                    fail(f"{key}: {u['name']} offers {fam!r}, which the extras do not define")
                if n > 1:
                    fail(f"{key}: {u['name']} offers {fam!r} {n} times, which double-charges")
            # 10. The builder's own data tests.
            for o in opts:
                if MAGIC_ITEMS_LINE.search(o["raw"]) and o["type"] not in ("magic_items",
                                                                         "faction_upgrade"):
                    fail(f"{key}: {u['name']} prices magic items on a {o['type']} option: "
                         f"{o['raw'][:60]!r}")
            budget = allowance(u)
            if budget is not None and budget <= 0:
                fail(f"{key}: {u['name']} resolves to no magic-item allowance")

        # 11. A split must not give two units of a faction one name; the
        # builder keys saved lists by it. A name the source repeats is reported.
        by_name: dict[str, list[tuple[str, bool]]] = defaultdict(list)
        for unit, got, split in derived:
            for u in got:
                by_name[u["name"].casefold()].append((u["name"], split))
        for same in by_name.values():
            if len(same) < 2:
                continue
            if any(split for _, split in same):
                fail(f"{key}: the split gives {len(same)} units the name {same[0][0]!r}")
            else:
                rep["sourceDuplicates"].append(f"{key} {same[0][0]}")

        rep["factions"][key] = {
            "units": len(units), "split": sum(1 for _, _, s in derived if s),
            "types": Counter(o["type"] for u in units for o in all_options(u["options"]))}
        rep["remapped"] += [f"{key}/{u['name']}" for u in units
                            if u["pointsCost"] is None and u["unitSize"] is None
                            and u["category"] != "Character Mounts"]
    return rep


# The option types, as the report's columns head them.
TYPE_COLUMNS = (("equipment", "equip"), ("command", "cmd"), ("mount", "mount"),
                ("magic_items", "items"), ("magic_standard", "banner"),
                ("battle_standard", "bsb"), ("wizard_upgrade", "wizard"),
                ("faction_upgrade", "family"), ("upgrade", "upgr"))


def print_layout_report(rep: dict, n_files: int) -> None:
    """The build report's second half: what the builder gets of each army."""
    print(f"builder: {len(rep['factions'])} factions, {n_files} files")
    cols = " ".join(f"{label:>6}" for _, label in TYPE_COLUMNS)
    print(f"  {'faction':<20} {'units':>5} {'split':>5} {cols}")
    tot: Counter = Counter()
    for key, r in sorted(rep["factions"].items()):
        row = " ".join(f"{r['types'][t]:>6}" for t, _ in TYPE_COLUMNS)
        print(f"  {key:<20} {r['units']:>5} {r['split']:>5} {row}")
        tot.update({"units": r["units"], "split": r["split"]})
        tot.update(r["types"])
    row = " ".join(f"{tot[t]:>6}" for t, _ in TYPE_COLUMNS)
    print(f"  {'total':<20} {tot['units']:>5} {tot['split']:>5} {row}")
    dups = rep["sourceDuplicates"]
    print(f"  unit names the source repeats: {len(dups)}"
          + (" - " + ", ".join(dups) if dups else ""))
    ruled, odd = rep["ruleSpelt"], rep["notNormal"]
    print(f"  unit names in capitals spelt by rule, the book having no spelling: {len(ruled)}"
          + (" - " + ", ".join(ruled[:12]) if ruled else ""))
    if len(ruled) > 12:
        print(f"    .. and {len(ruled) - 12} more")
    recs = rep["recordsRuled"]
    print(f"  army rule, item, upgrade and common item names in capitals spelt by rule: "
          f"{sum(recs.values())}"
          + (" - " + ", ".join(f"{k} {n}" for k, n in recs.items()) if recs else ""))
    print(f"  names in capitals not in normal case here: {len(odd)}"
          + (" - " + ", ".join(odd) if odd else ""))
    remapped = rep["remapped"]
    print(f"  units the builder files as Character Mounts (no pointsCost, no unitSize): "
          f"{len(remapped)}" + (" - " + ", ".join(remapped[:12]) if remapped else ""))
    if len(remapped) > 12:
        print(f"    .. and {len(remapped) - 12} more")
