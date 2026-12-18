"""The army books as the converter takes them, read from upstream's src/<slug>.json.

warhammer-armies-revamped keeps each army book as data, `src/<slug>.json`, in the
format its docs/faction-source.md sets out, and sets every page of the book from
it with src/template.typ. `read` builds from those files the record builder.layout
maps onto this app's files and checks.check_layout holds them to:

    {"factions": {slug: {id, name, version, align, rules, items, upgrades, lores, units}}}

an army per slug, which docs/war-faction-files.md describes. Each value is what the
book prints, by the template's rules:

- a unit's field is the line the page prints: a unit size `10-30`, a troop type
  `Infantry (Lizardman, Saurus)`, a list of names joined with ", "; a block under
  a field is its named rules, its bullets or its text, as below;
- a unit's `optionGroups` are its option lines' kinds and typed keys, with the
  defaults docs/faction-source.md gives them; no wording is read;
- a body (an item's, a spell's, an upgrade's, an army rule's, a field's block) is
  text: a paragraph a line, a list item a "• " line (a nested one "  - "), a table
  a row a line with its cells divided by " | ", a run-in head its name on a line.

Nothing here touches the disk: the parsed files in, the record out.
"""
from __future__ import annotations

import re
from collections import Counter

from .ids import Ids, slug


class SourceError(ValueError):
    """A book holds what this reader does not know: upstream's format moved on."""


# A units chapter's category: the category the mapping reads, the army-list slot it
# fills, the tier of a book that splits its characters, and whether its characters
# are named.
UNIT_CATEGORIES = {
    "characters": ("Characters", "characters", None, False),
    "lords": ("Lords", "characters", "lord", False),
    "heroes": ("Heroes", "characters", "hero", False),
    "special-characters": ("Special Characters", "characters", None, True),
    "mounts": ("Mounts", "mounts", None, False),
    "core": ("Core", "core", None, False),
    "special": ("Special", "special", None, False),
    "rare": ("Rare", "rare", None, False),
}

# The keys upstream's template (src/template.typ) lets each object hold at the pin; it
# rejects any other, and so does this reader in every object it reads: the book, its meta,
# a chapter by its kind, an army rule, an upgrades group, a magic-items section, an item, an
# upgrade and its price list's entries, a spell, a unit's fields, a profile row, a unit size,
# a troop type, a body's blocks by kind, a weapon's or armour's profile, a list item, a run,
# and an option line by its place and kind. So a key the template adds cannot be dropped
# unread. A key here that the mapping does not read is allowed and left unread knowingly:
# layout (a list's `tight`, a diagram's `fraction` and `span`), the intros and prose of the
# chapters other than ARMY_RULES and of upgrades groups and magic-items sections, a group's
# note, credits, meta's cover and based-on, a unit's limits and labels; a prose chapter
# (PROSE_RULES) is not read at all.
BOOK_KEYS = ("meta", "chapters", "credits")
META_KEYS = ("slug", "army", "version", "align", "cover", "based-on")
CHAPTER_KEYS = {
    "special-rules": ("kind", "title", "intro", "rules"),
    "lore": ("kind", "title", "intro", "spells"),
    "upgrades": ("kind", "title", "intro", "prose", "upgrades", "groups"),
    "magic-items": ("kind", "title", "intro", "sections"),
    "units": ("kind", "title", "category", "solo", "units"),
}
CHAPTER_KINDS = tuple(CHAPTER_KEYS)
RULE_KEYS = ("name", "body")
GROUP_KEYS = ("name", "note", "intro", "upgrades")
SECTION_KEYS = ("category", "intro", "prose", "items")
ITEM_KEYS = ("name", "cost", "type", "only", "bound", "one-use", "common", "body")
UPGRADE_KEYS = ("name", "cost", "only", "bound", "one-use", "body")
SPELL_KEYS = ("name", "level", "cast", "body")
# An option line's, a nested line's and a menu choice's alike: the line as printed, then
# its typed keys.
OPTION_KEYS = ("text", "cost", "per", "choices", "options", "kind", "name", "role", "slot",
               "select", "min", "max", "every-models", "applies-to", "condition", "replaces",
               "rule", "unit", "level", "level-delta", "limit", "item-types", "families",
               "family")
# The keys a menu's head, a line with no choices and a menu's choice each may not take.
OPTION_NOT_ON = {"head": ("name", "every-models", "rule", "unit", "level", "level-delta"),
                 "single": ("select", "slot"),
                 "choice": ("kind", "role", "slot", "select", "min", "limit", "item-types",
                            "families", "family")}
OPTION_PLACES = {"head": "a menu's head", "single": "a line with no choices",
                 "choice": "a menu's choice"}
# The keys only the lines of some kinds take, a menu's choices taking its kind.
OPTION_KIND_KEYS = {"role": ("command",), "slot": ("equipment",),
                    "limit": ("magic-standard", "magic-items", "faction-upgrade"),
                    "item-types": ("magic-items",), "families": ("magic-items",),
                    "family": ("faction-upgrade",), "unit": ("mount",),
                    "level": ("wizard-level",), "level-delta": ("wizard-level",),
                    "rule": ("special-rule", "upgrade")}
UNIT_SIZE_KEYS = ("min", "max")
TROOP_TYPE_KEYS = ("type", "keywords")
PRICE_KEYS = ("who", "price")


def closed(d: dict, keys, where: str) -> None:
    """Stop on a key the template did not know at the pin: a format change to map first."""
    unknown = [k for k in d if k not in keys]
    if unknown:
        raise SourceError(f"{where}: unknown key {', '.join(unknown)}")


def option_closed(o: dict, place: str, kind: str, where: str) -> None:
    """Stop on a key an option line may not take: any the template did not know, and any
    not for its place ("head", "single" or "choice") or its kind (a choice's, its menu's)."""
    closed(o, OPTION_KEYS, where)
    if "choices" in o and "options" in o:
        raise SourceError(f"{where}: choices or options, not both")
    for k in OPTION_NOT_ON[place]:
        if k in o:
            raise SourceError(f"{where}: {k} is not for {OPTION_PLACES[place]}")
    # A choice's own menu: the template sets it, but option_groups reads only its options.
    if place == "choice" and "choices" in o:
        raise SourceError(f"{where}: choices is not for a menu's choice, which this reader "
                          "would drop")
    for k, kinds in OPTION_KIND_KEYS.items():
        if k in o and kind not in kinds:
            raise SourceError(f"{where}: {k} is for a {' or '.join(kinds)} line, not {kind}")


# The special-rules chapter whose rules are the army's, one a book, and the special-rules
# chapters known to be prose, which the mapping does not read; any other title stops.
ARMY_RULES = "ARMY SPECIAL RULES"
PROSE_RULES = ("THE CULT OF ULRIC",)

# A unit's fields in the order the page sets them, unless the unit's `order` says
# otherwise: the template's UNIT_FIELDS.
UNIT_FIELDS = ("unit-size", "troop-type", "mount", "crew", "handler", "handlers", "drawn-by",
               "base-size", "equipment", "magic", "daemonic-gifts",
               "disciplines-of-the-old-ones", "gifts-of-the-gods", "magic-items",
               "gifts-of-khaine", "vampiric-powers", "special-rules", "upgrades", "options",
               "notes")
# The fields written as a list of names, and those written as a body.
NAME_FIELDS = ("equipment", "special-rules")
BODY_FIELDS = ("magic-items", "upgrades", "notes")
UNIT_SETTINGS = ("name", "subtitle", "compact", "profiles", "limits", "order", "labels")

STATS = {"m": "M", "ws": "WS", "bs": "BS", "s": "S", "t": "T", "w": "W", "i": "I", "a": "A",
         "ld": "Ld", "points": "points"}
# A profile row: its name and the template's CHARACTERISTICS.
PROFILE_ROW_KEYS = ("name", *STATS)

# A magic weapon that names no type is a hand weapon.
WEAPON_TYPE = "Hand weapon"


def camel(key: str) -> str:
    head, *rest = key.split("-")
    return head + "".join(w.capitalize() for w in rest)


# --- text ---------------------------------------------------------------------

def clean(s: str) -> str:
    """Whitespace as the page sets it: a run of spaces one, each line trimmed, no soft hyphen."""
    lines = [re.sub(r"[ \t]+", " ", ln).strip() for ln in s.replace("­", "").split("\n")]
    return "\n".join(lines).strip()


RUN_KEYS = ("emph", "strong", "runin")


def runs(rs: list) -> str:
    """A paragraph written in runs, as one string."""
    out = []
    for r in rs:
        if isinstance(r, str):
            out.append(r)
        elif isinstance(r, dict) and len(r) == 1 and next(iter(r)) in RUN_KEYS:
            out.append(next(iter(r.values())))
        else:
            raise SourceError(f"unknown run {r!r}")
    return "".join(out)


def cell(text: str) -> str:
    """A table cell as one line."""
    return " ".join(clean(text).split())


# A weapon or armour profile's table: its heads, and the keys of the values under them.
PROFILES = {"weapon": (["RANGE", "STRENGTH", "SPECIAL RULES"], ("range", "strength")),
            "armour": (["COMBAT", "MISSILE", "SPECIAL RULES"], ("combat", "missile"))}

# A body block's keys by its kind, the template's _F_BLOCK_KEYS and _BLOCK_KEYS.
BLOCK_KEYS = {"rule": ("rule", "body"), "weapon": ("weapon",), "armour": ("armour",),
              "spell": ("spell",), "chart-label": ("chart-label",), "list": ("list", "tight"),
              "head": ("head",), "diagram": ("diagram", "fraction", "span"), "note": ("note",),
              "chart": ("chart",)}
BLOCK_KINDS = tuple(BLOCK_KEYS)


def block_kind(b) -> str:
    """A body block's kind, the block closed to that kind's keys."""
    kind = next((k for k in BLOCK_KINDS if k in b), None) if isinstance(b, dict) else None
    if kind is None:
        raise SourceError(f"unknown block {b!r}"[:120])
    closed(b, BLOCK_KEYS[kind], f"{kind} block")
    return kind


class Flat:
    """A body as the page reads it, in blocks: ("p", text), ("list", [item]),
    ("table", [row]) and ("head", name), an item {"text", "sub"} its
    paragraphs one a line and the items of the lists under it.

    The blocks of a body stand a paragraph apart; two lists with nothing
    between them read as one, as they print as one.
    """

    def __init__(self, in_field: bool = False) -> None:
        self.out: list[tuple] = []
        self.cur: list[str] = []
        # A unit's field body, where a spell block is the unit's own spell (spells_in).
        self.in_field = in_field

    def inline(self, s: str) -> None:
        self.cur.append(s)

    def flush(self) -> None:
        text = clean("".join(self.cur))
        self.cur = []
        if text:
            self.out.append(("p", text))

    def push(self, block: tuple) -> None:
        self.flush()
        self.out.append(block)

    def item(self, item: dict) -> None:
        self.flush()
        if self.out and self.out[-1][0] == "list":
            self.out[-1][1].append(item)
        else:
            self.out.append(("list", [item]))

    def body(self, blocks: list, rules: bool = False) -> None:
        """`rules`: a unit field's body, where a run of rule blocks is one list."""
        for i, b in enumerate(blocks):
            if i:
                self.flush()
            self.block(b, rules)

    def block(self, b, rules: bool) -> None:
        if isinstance(b, str):
            self.inline(b)
            return
        if isinstance(b, list):
            self.inline(runs(b))
            return
        kind = block_kind(b)
        if kind == "rule":
            if not rules:
                raise SourceError(f"rule {b['rule']!r} outside a unit's field body")
            # A named bullet: the name in bold, its colon, then the rule's body.
            inner = Flat(self.in_field)
            inner.inline(b["rule"] + ": ")
            inner.body(b["body"])
            inner.flush()
            self.item(list_item(inner))
        elif kind in PROFILES:
            heads, keys = PROFILES[kind]
            p = b[kind]
            closed(p, keys + ("special-rules",), f"{kind} profile")
            names = p.get("special-rules") or []
            self.push(("table", [heads, [cell(p[k]) for k in keys]
                                 + [cell(", ".join(names) if names else "-")]]))
        elif kind == "spell":
            # A special character's own spell is a spell of the book (spells_in);
            # the page's reader leaves it out of the field's text. Anywhere else no lore
            # would take it, and it would vanish.
            if not self.in_field:
                raise SourceError(f"spell {b['spell'].get('name')!r} outside a unit's field, "
                                  "where no lore takes it")
        elif kind in ("chart-label", "note"):
            # A caption, set in capitals, or an italic note: a paragraph of its own.
            self.flush()
            self.inline(b[kind].upper() if kind == "chart-label" else b[kind])
            self.flush()
        elif kind == "list":
            for it in b["list"]:
                self.item(list_entry(it))
        elif kind == "head":
            self.push(("head", b["head"]))
        elif kind == "chart":
            self.push(("table", [[cell(c) for c in row] for row in b["chart"]]))
        # A diagram is a picture: no words.


def list_item(inner: Flat) -> dict:
    return {"text": "\n".join(b[1] for b in inner.out if b[0] == "p"),
            "sub": [it for b in inner.out if b[0] == "list" for it in b[1]]}


def list_entry(it) -> dict:
    """A list's item: a line, a line in runs, or a line over a nested list."""
    inner = Flat()
    if isinstance(it, str):
        inner.inline(it)
    elif isinstance(it, list):
        inner.inline(runs(it))
    elif isinstance(it, dict) and set(it) == {"text", "items"}:
        inner.inline(it["text"] if isinstance(it["text"], str) else runs(it["text"]))
        for s in it["items"]:
            inner.item(list_entry(s))
    else:
        raise SourceError(f"unknown list item {it!r}"[:120])
    inner.flush()
    return list_item(inner)


def flat(blocks: list, rules: bool = False) -> list[tuple]:
    f = Flat(in_field=rules)
    f.body(blocks, rules)
    f.flush()
    return f.out


def render_items(items: list[dict], depth: int = 0) -> list[str]:
    lines = []
    for it in items:
        bullet = "• " if depth == 0 else "- "
        lines.append("  " * depth + bullet + it["text"])
        lines.extend(render_items(it["sub"], depth + 1))
    return lines


def render(blocks: list[tuple]) -> str:
    """Blocks as the text a description holds."""
    parts = []
    for b in blocks:
        if b[0] == "p":
            parts.append(b[1])
        elif b[0] == "list":
            parts.append("\n".join(render_items(b[1])))
        elif b[0] == "table":
            parts.append("\n".join(" | ".join(r) for r in b[1]))
        elif b[0] == "head":
            parts.append(b[1])
    return "\n".join(p for p in parts if p)


def text(blocks: list, in_field: bool = False) -> str:
    """A body as text; `in_field`: a body in a unit's field, whose spells are the unit's own."""
    f = Flat(in_field)
    f.body(blocks)
    f.flush()
    return render(f.out)


def heads_of(blocks: list[tuple]) -> list[dict]:
    """A chapter cut at its run-in heads: a record per head, its name and its text,
    and the tables in it; what stands before the first head is no record."""
    records: list[dict] = []
    for b in blocks:
        if b[0] == "head":
            records.append({"name": b[1], "blocks": []})
        elif records:
            records[-1]["blocks"].append(b)
    out = []
    for r in records:
        rec = {"name": r["name"], "text": render(r["blocks"])}
        tables = [b[1] for b in r["blocks"] if b[0] == "table"]
        if tables:
            rec["tables"] = tables
        out.append(rec)
    return out


# --- options ------------------------------------------------------------------

def price(cost, per) -> str:
    """An option's price as the page prints it: "+5 points", "+1 point/model", "free"."""
    if cost == 0:
        return "free"
    n = int(cost) if float(cost).is_integer() else cost
    return f"+{n} {'point' if cost <= 1 else 'points'}" + (f"/{per}" if per else "")


def line(o: dict) -> str:
    """An option line as the page prints it, its price after its text."""
    return f"{o['text']} {price(o['cost'], o.get('per'))}" if "cost" in o else o["text"]


# The printed lines, the price read back off the end of each: words the mapping's name
# search (builder.book_text) counts.
COST = re.compile(
    r"\s*\+\s*(?P<n>\d+(?:\.\d+)?)\s*(?:points?|pts)"
    r"(?P<per>\s*/\s*model|\s+per\s+model)?\s*\.?\s*$", re.I)
LIMIT = re.compile(r"(?:up to|worth up to|of up to)\s+(\d+)\s*points", re.I)


def options_as_printed(opts: list[dict]) -> list[dict]:
    out = []
    for o in opts:
        raw = clean(line(o))
        opt: dict = {"raw": raw}
        m = COST.search(raw)
        if m:
            n = m.group("n")
            opt["text"] = raw[:m.start()].rstrip(" .")
            opt["cost"] = float(n) if "." in n else int(n)
            opt["perModel"] = bool(m.group("per"))
        else:
            opt["text"] = raw
            lim = LIMIT.search(raw)
            if lim:
                opt["limit"] = int(lim.group(1))
        sub = options_as_printed(o.get("choices") or o.get("options") or [])
        if sub:
            opt["sub"] = sub
        out.append(opt)
    return out


# The source's kebab-case kinds and roles, as optionGroups spells them.
KINDS = {"equipment": "equipment", "mount": "mount", "command": "command",
         "magic-standard": "magicStandard", "magic-items": "magicItems",
         "battle-standard": "battleStandard", "wizard-level": "wizardLevel",
         "faction-upgrade": "factionUpgrade", "special-rule": "specialRule",
         "upgrade": "upgrade"}
ROLES = {"champion": "champion", "musician": "musician", "standard-bearer": "standardBearer"}
# A line on its own named by its kind or its role, where it names nothing itself.
KIND_NAMES = {"battle-standard": "Battle Standard", "magic-standard": "Magic Standard",
              "magic-items": "Magic Items"}
ROLE_NAMES = {"champion": "Leader", "musician": "Musician", "standard-bearer": "Standard Bearer"}
# A group's id where its kind says it, whatever the line.
KIND_BASES = {"mount": "mount", "magicStandard": "magic-standard",
              "battleStandard": "battle-standard", "wizardLevel": "wizard-level"}


def norm_rule(s: str) -> str:
    """A rule name as looked up: value dropped, case folded, no leading 'the'."""
    s = re.sub(r"\s*\([^)]*\)", "", s).strip().casefold()
    return re.sub(r"^the\s+", "", s)


def option_name(o: dict, kind: str | None) -> str:
    """A choice's name: `name`, else `rule`, else what a single line's kind or role
    says, else the text less the bracket `condition` or `applies-to` came from."""
    if "name" in o:
        return o["name"]
    if "rule" in o:
        return o["rule"]
    if kind in KIND_NAMES:
        return KIND_NAMES[kind]
    if kind == "command":
        return ROLE_NAMES[o["role"]]
    if "condition" in o or "applies-to" in o:
        return re.sub(r"\s*\([^()]*\)\s*$", "", o["text"])
    return o["text"]


def option_groups(u: dict, ids: Ids, unit_ids: dict[str, str], unit_named: dict[str, str],
                  profile_ids: dict[str, str]) -> list[dict]:
    """A unit's option lines as groups of choices, from the kind and typed keys each
    line stores. `unit_named` is the book's units by name, case folded: a mount
    choice's unit when it names none."""
    uname = u["name"]
    keys: Counter = Counter()

    def choice_of(o: dict, kind: str | None, replaces: str | None, mount: bool) -> dict:
        per = o.get("per")
        ch: dict = {"id": None, "name": option_name(o, kind), "points": o.get("cost"),
                    "perModel": per == "model", "raw": line(o)}
        if per and per != "model":
            ch["per"] = per
        if "replaces" in o or replaces:
            ch["replaces"] = o.get("replaces", replaces)
        if "level" in o:
            ch["level"] = o["level"]
        if "level-delta" in o:
            ch["level"], ch["levelDelta"] = None, o["level-delta"]
        if "rule" in o:
            ch["rule"] = o["rule"]
        if kind is None and "applies-to" in o:
            ch["appliesTo"] = profile_ids[o["applies-to"]]
        if "condition" in o:
            ch["condition"] = o["condition"]
        if "max" in o:
            ch["min"], ch["max"] = 0, o["max"]
        if "every-models" in o:
            ch["everyModels"] = o["every-models"]
        # A mount is the book's unit of its name, unless the line names another or none.
        if mount and "unit" in o:
            if o["unit"] is not None:
                ch["unitId"] = unit_ids[o["unit"]]
        elif mount and ch["name"].casefold() in unit_named:
            ch["unitId"] = unit_named[ch["name"].casefold()]
        return ch

    def group_of(o: dict, path: str) -> dict:
        if o.get("kind") not in KINDS:
            raise SourceError(f"{uname}: option {o.get('text')!r} has no kind this reader "
                              f"knows: {o.get('kind')!r}")
        kind = KINDS[o["kind"]]
        menu = "choices" in o
        option_closed(o, "head" if menu else "single", o["kind"],
                      f"{uname}: option {o.get('text')!r}")
        replaces = o.get("replaces") if menu else None
        if menu:
            for c in o["choices"]:
                option_closed(c, "choice", o["kind"],
                              f"{uname}: option {c.get('text') or c.get('name')!r}")
            choices = [choice_of(c, None, replaces, kind == "mount") for c in o["choices"]]
            select = o.get("select", "one")
            mn = o.get("min", 0)
            mx = o.get("max", 1 if select == "one" else len(choices))
        else:
            choices = [choice_of(o, o["kind"], None, kind == "mount")]
            count = "max" in o or "every-models" in o
            select, mn, mx = ("count" if count else "any"), o.get("min", 0), (None if count else 1)
        # A command line applies to the unit's first profile, unless it names another or none.
        who = o.get("applies-to", u["profiles"][0]["name"] if kind == "command" else None)
        applies = profile_ids[who] if who is not None else None
        if kind == "equipment":
            base = o.get("slot", "equipment") if menu else slug(choices[0]["name"])
        elif kind == "command":
            base = o["role"]
        elif kind == "magicItems":
            base = "magic-items" + (f"-{applies}" if applies else "")
        elif kind == "factionUpgrade":
            base = slug(o["family"])
        elif kind in KIND_BASES:
            base = KIND_BASES[kind]
        elif kind == "specialRule" and (rule := choices[0].get("rule") if len(choices) == 1
                                        else None):
            base = slug(norm_rule(rule))
        elif menu:
            base = slug(replaces) if replaces else "upgrade"
        else:
            base = slug(" ".join(choices[0]["name"].split()[:5])) if choices[0]["name"] \
                else "upgrade"
        keys[path + o["text"]] += 1
        n = keys[path + o["text"]]
        gid = ids.assign(("groups", uname), path + o["text"] + ("" if n == 1 else f" #{n}"), base)
        g: dict = {"id": gid, "kind": kind, "select": select, "min": mn, "max": mx,
                   "appliesTo": applies, "raw": line(o)}
        if kind == "command":
            g["role"] = ROLES[o["role"]]
        elif kind == "magicStandard":
            g["pointsLimit"] = o.get("limit")
        elif kind == "magicItems":
            g["pointsLimit"] = o.get("limit")
            g["itemTypes"] = o.get("item-types")
            if "families" in o:
                g["families"] = [slug(t) for t in o["families"]]
        elif kind == "battleStandard":
            g["points"] = o.get("cost")
        elif kind == "factionUpgrade":
            g["family"] = slug(o["family"])
            if "limit" in o:
                g["pointsLimit"] = o["limit"]
        elif kind == "specialRule":
            g["rule"] = choices[0].get("rule") if len(choices) == 1 else None
        if "condition" in o:
            g["condition"] = o["condition"]
        for ch, c in zip(choices, o["choices"] if menu else [o]):
            ch["id"] = ids.assign(("choices", uname, gid), ch["name"])
            nested = c.get("options") or []
            if nested:
                ch["options"] = [group_of(s, path + o["text"] + " > " + ch["name"] + " > ")
                                 for s in nested]
        g["choices"] = choices
        return g

    return [group_of(o, "") for o in u.get("options") or []]


# --- units --------------------------------------------------------------------

def field_body(blocks: list):
    """A block under a field: its named rules, its bullets, or its text."""
    if blocks and all(isinstance(b, dict) and "rule" in b for b in blocks):
        for b in blocks:
            block_kind(b)
        # A rule's body is the field's, as below: a spell in it is the unit's own (spells_in).
        return [{"name": b["rule"], "text": text(b["body"], in_field=True)} for b in blocks]
    out = flat(blocks, rules=True)
    if out and all(b[0] == "list" for b in out):
        items = [it for b in out for it in b[1]]
        if all(not it["sub"] and "\n" not in it["text"] for it in items):
            return [it["text"] for it in items]
    return render(out)


def field_value(u: dict, key: str):
    """A field as the page prints it."""
    v = u[key]
    if key == "unit-size":
        closed(v, UNIT_SIZE_KEYS, f"unit {u['name']}: unit-size")
        if v["max"] == v["min"]:
            return str(v["min"])
        return f"{v['min']}+" if v["max"] is None else f"{v['min']}-{v['max']}"
    if key == "troop-type":
        if isinstance(v, str):
            return v
        closed(v, TROOP_TYPE_KEYS, f"unit {u['name']}: troop-type")
        return v["type"] + (f" ({', '.join(v['keywords'])})" if "keywords" in v else "")
    if key in NAME_FIELDS:
        # No names over a block: the block is the field's value.
        if not v and key + "-body" in u:
            return field_body(u[key + "-body"])
        return ", ".join(v)
    if key in BODY_FIELDS:
        return field_body(v)
    if key == "options":
        return options_as_printed(v)
    return v


def profile_row(row: dict, unit: str) -> dict:
    closed(row, PROFILE_ROW_KEYS, f"unit {unit}: profile {row.get('name')!r}")
    out = {"name": row["name"]}
    for k, label in STATS.items():
        v = row.get(k)
        out[label] = None if v == "" else v
    return out


def field_keys(u: dict) -> list[str]:
    """The unit's fields in the order the page sets them."""
    unknown = [k for k in u if k not in UNIT_SETTINGS and k not in UNIT_FIELDS
               and not (k.endswith("-body") and k[:-5] in UNIT_FIELDS)]
    if unknown:
        raise SourceError(f"unit {u['name']}: unknown field {', '.join(unknown)}")
    order = u.get("order", UNIT_FIELDS)
    return [k for k in order if k in u] + [k for k in UNIT_FIELDS if k in u and k not in order]


def spells_in(blocks: list):
    """The spells a body holds, a special character's own, in print order."""
    for b in blocks:
        if isinstance(b, dict):
            if "spell" in b:
                yield b["spell"]
            elif "rule" in b:
                yield from spells_in(b["body"])


def unit_record(u: dict, chapter: dict, title: str) -> tuple[dict, list[dict]]:
    """A unit, and the spells its fields hold."""
    category, section, tier, named = UNIT_CATEGORIES[chapter["category"]]
    unit: dict = {"name": u["name"], "chapter": title, "category": category}
    if "subtitle" in u:
        unit["subtitle"] = u["subtitle"]
    if chapter["category"] == "special-characters" and chapter.get("solo", True):
        unit["solo"] = True
    if u.get("compact"):
        unit["compact"] = True
    unit["profiles"] = [profile_row(r, u["name"]) for r in u["profiles"]]
    spells: list[dict] = []
    for key in field_keys(u):
        unit[camel(key)] = field_value(u, key)
        if key in BODY_FIELDS:
            spells += spells_in(u[key])
        body = u.get(key + "-body")
        if body is not None:
            spells += spells_in(body)
            # A field with no names took its body as its value.
            if not (key in NAME_FIELDS and not u[key]):
                unit[camel(key + "-body")] = field_body(body)
    unit["section"], unit["tier"], unit["named"] = section, tier, named
    return unit, spells


# --- books --------------------------------------------------------------------

def spell_record(s: dict) -> dict:
    closed(s, SPELL_KEYS, f"spell {s.get('name')!r}")
    return {"name": s["name"], "level": s["level"], "cast": s.get("cast"),
            "text": text(s["body"])}


def item_record(it: dict, category: str, chapter: str) -> dict:
    closed(it, ITEM_KEYS, f"item {it.get('name')!r}")
    types = it.get("type")
    given = [] if types is None else [types] if isinstance(types, str) else types
    # Several types worn at once are joined, the later ones in lower case.
    typed = " and ".join(t if i == 0 else t.lower() for i, t in enumerate(given)) or None
    return {"category": category, "name": it["name"], "cost": it["cost"],
            "type": typed if typed is not None else WEAPON_TYPE if category == "weapon" else None,
            "only": it.get("only"), "bound": it.get("bound"),
            "oneUse": it.get("one-use", False), "common": it.get("common", False),
            "chapter": chapter, "text": text(it["body"])}


def upgrade_record(up: dict, chapter: str, group: str | None) -> dict:
    closed(up, UPGRADE_KEYS, f"upgrade {up.get('name')!r}")
    cost = up["cost"]
    if isinstance(cost, list) and cost and all(isinstance(c, dict) for c in cost):
        # A price list: (who, price) a line.
        for c in cost:
            closed(c, PRICE_KEYS, f"upgrade {up['name']!r}: cost")
        cost = [[c["who"], c["price"]] for c in cost]
    return {"chapter": chapter, "group": group, "name": up["name"], "cost": cost,
            "only": up.get("only"), "bound": up.get("bound"),
            "oneUse": up.get("one-use", False), "text": text(up["body"])}


def faction(src: dict) -> dict:
    """One army book as the mapping reads it."""
    closed(src, BOOK_KEYS, "the book")
    meta = src["meta"]
    closed(meta, META_KEYS, "meta")
    fac: dict = {"id": meta["slug"], "name": meta["army"], "version": meta["version"],
                 "align": meta.get("align"), "rules": [], "items": [], "upgrades": [],
                 "lores": [], "units": []}
    sources: list[dict] = []    # each unit as the book writes it
    army_rules = 0
    for c in src["chapters"]:
        kind, title = c.get("kind"), clean(c["title"])
        if kind not in CHAPTER_KINDS:
            raise SourceError(f"chapter {c['title']}: unknown kind {kind!r}")
        closed(c, CHAPTER_KEYS[kind], f"chapter {c['title']}")
        if kind == "special-rules":
            if title.upper() not in (ARMY_RULES, *PROSE_RULES):
                raise SourceError(f"chapter {c['title']}: a special-rules chapter neither "
                                  f"{ARMY_RULES} nor prose this reader knows")
            # The rules cut at their heads, as the page sets them; a prose chapter is not read.
            if title.upper() == ARMY_RULES:
                army_rules += 1
                f = Flat()
                f.body(c.get("intro") or [])
                for r in c["rules"]:
                    closed(r, RULE_KEYS, f"rule {r.get('name')!r}")
                    f.push(("head", r["name"]))
                    f.body(r["body"])
                f.flush()
                fac["rules"].extend(heads_of(f.out))
        elif kind == "lore":
            fac["lores"].append({"name": title, "spells": [spell_record(s) for s in c["spells"]]})
        elif kind == "upgrades":
            fac["upgrades"] += [upgrade_record(up, title, None) for up in c["upgrades"]]
            for g in c.get("groups") or []:
                closed(g, GROUP_KEYS, f"group {g.get('name')!r}")
                fac["upgrades"] += [upgrade_record(up, title, clean(g["name"]))
                                    for up in g["upgrades"]]
        elif kind == "magic-items":
            for s in c["sections"]:
                closed(s, SECTION_KEYS, f"section {s.get('category')!r}")
                fac["items"] += [item_record(it, s["category"], title) for it in s["items"]]
        else:
            if c.get("category") not in UNIT_CATEGORIES:
                raise SourceError(f"chapter {c['title']}: unknown category {c.get('category')!r}")
            lore = None
            for u in c["units"]:
                unit, spells = unit_record(u, c, title)
                fac["units"].append(unit)
                sources.append(u)
                # A special character's own spell: a lore named by the chapter it is in.
                for s in spells:
                    if lore is None:
                        lore = {"name": title, "spells": []}
                        fac["lores"].append(lore)
                    lore["spells"].append(spell_record(s))
    if army_rules != 1:
        raise SourceError(f"the book has {army_rules} special-rules chapters titled "
                          f"{ARMY_RULES}, not one")

    # The ids, minted from the names as upstream mints them (ids.py): every unit's
    # first, then each unit's profiles and option groups.
    ids = Ids()
    unit_ids = {u["name"]: ids.assign(("units",), u["name"]) for u in sources}
    unit_named = {u["name"].casefold(): unit_ids[u["name"]] for u in sources}
    for unit, u in zip(fac["units"], sources):
        profile_ids: dict[str, str] = {}
        seen: Counter = Counter()
        for row in unit["profiles"]:
            seen[row["name"]] += 1
            n = seen[row["name"]]
            row["id"] = ids.assign(("profiles", u["name"]),
                                   row["name"] if n == 1 else f"{row['name']} #{n}")
            profile_ids.setdefault(row["name"], row["id"])
        unit["optionGroups"] = option_groups(u, ids, unit_ids, unit_named, profile_ids)
    return fac


def read(books: dict[str, dict]) -> dict:
    """The army books, each `src/<slug>.json` parsed and keyed by its slug, as the
    record builder.layout maps and checks.check_layout checks."""
    factions = {}
    for name, src in sorted(books.items()):
        try:
            meta_slug = src["meta"]["slug"]
            if meta_slug != name:
                raise SourceError(f"its meta slug is {meta_slug!r}")
            factions[name] = faction(src)
        except SourceError as e:
            raise SourceError(f"src/{name}.json: {e}") from None
        except (KeyError, TypeError, AttributeError, IndexError, ValueError) as e:
            raise SourceError(f"src/{name}.json: not the army book format this reader "
                              f"knows ({type(e).__name__}: {e})") from None
    return {"factions": factions}
