"""Writes src/Server/Foulborn/legacy-uniques.tsv: every legacy version of every unique, from Path of Building's export data.

Path of Building Community (MIT; item data (c) Grinding Gear Games) lists each unique in src/Export/Uniques/*.lua with
the game's mod ids, one line per modifier, tagged with the versions and variants that have it; a legacy roll range is
written after the id ("IncreasedLifeUnique__60[60,70]", one [min,max] per stat). A version or variant named
"Pre X.Y.Z" is legacy for a game older than X.Y.Z only if X.Y.Z is not newer than --game: "Pre 3.30.0" is how the
unique was in 3.29, so a 3.29 game already has it.

Uniques whose lines are picked by more than one selector (alt variants, variant groups) are left out and listed.

Usage: python -I tools/gen_legacy_uniques.py [--commit SHA] [--game 3.29] [--source DIR] [--mods-db client.db]
--source reads the .lua files from DIR instead of downloading them. --mods-db (LocalExile's data/client.db) reports
the versions that name a mod the game data does not have; the Gateway leaves those out at load time anyway.
"""

import argparse
import os
import re
import sqlite3
import sys
import urllib.request

DEFAULT_COMMIT = "55021d35f0c4c60a34a5abc3408966fe219a4174"
FILES = ["amulet", "axe", "belt", "body", "boots", "bow", "claw", "dagger", "fishing", "flask", "gloves", "helmet",
         "jewel", "mace", "quiver", "ring", "shield", "staff", "sword", "tincture", "wand"]
OUT = os.path.join(os.path.dirname(__file__), "..", "src", "Server", "Foulborn", "legacy-uniques.tsv")

TAG = re.compile(r"^\{(\w+)(?::([^}]*))?\}")
# Lines that are properties of the item, not modifiers.
PROPERTIES = {"Corrupted", "Mirrored", "Shaper Item", "Elder Item", "Crusader Item", "Hunter Item", "Redeemer Item",
              "Warlord Item", "Searing Exarch Item", "Eater of Worlds Item"}
MOD = re.compile(r"^([A-Za-z0-9_]+)((?:\[-?\d+(?:\.\d+)?,-?\d+(?:\.\d+)?\])*)$")
KEY = re.compile(r"^[A-Z][A-Za-z ]*:")
PRE = re.compile(r"\bPre (\d+)\.(\d+)(?:\.(\d+))?")
SKIP_KEYS = ("Has Alt Variant", "Selected Variant Group")


def version_tuple(text):
    parts = [int(p) for p in text.split(".")]
    return tuple(parts + [0] * (3 - len(parts)))


def is_legacy(label, game):
    """Pre X.Y.Z older than or equal to the game's X.Y: the unique changed at or before the game's version."""
    m = PRE.search(label)
    return bool(m) and (int(m[1]), int(m[2]), int(m[3] or 0)) <= game


def tags_of(line):
    tags = {}
    while (m := TAG.match(line)):
        tags[m[1].lower()] = m[2] or ""
        line = line[m.end():]
    return tags, line.strip()


def selected(tags, key, number):
    return key not in tags or str(number) in [p.strip() for p in tags[key].split(",")]


def blocks(text):
    for m in re.finditer(r"\[\[\n(.*?)\n\]\]", text, re.S):
        yield [line.rstrip() for line in m[1].split("\n") if line.strip()]


def parse(block):
    """name, bases [(tags, name)], versions, variants, implicit count, mods [(tags, text)], skip reason."""
    name = block[0]
    bases, versions, variants, mods, skip = [], [], [], [], None
    implicits = 0
    # The base comes straight after the name; more bases follow only when each is tagged with its variants (a mod id
    # never has a space, a base name almost always does).
    bases.append(tags_of(block[1]))
    i = 2
    while i < len(block):
        tags, rest = tags_of(block[i])
        if not tags or " " not in rest or KEY.match(rest):
            break
        bases.append((tags, rest))
        i += 1
    for line in block[i:]:
        tags, rest = tags_of(line)
        if KEY.match(rest):
            key, _, value = rest.partition(":")
            key, value = key.strip(), value.strip()
            if key == "Version":
                versions.append(value)
            elif key == "Variant":
                variants.append(value)
            elif key == "Implicits":
                implicits = int(value)
            elif key.startswith(SKIP_KEYS):
                skip = key
            continue
        mods.append((tags, rest))
    return name, bases, versions, variants, implicits, mods, skip


def legacy_versions(block, game):
    """Rows (unique, label, base, implicits, explicits) of the unique's legacy versions, or (None, reason)."""
    name, bases, versions, variants, implicit_count, mods, skip = parse(block)
    if skip:
        return None, f"{name}: {skip}"
    # Each choice: (label, version number or None, variant number or None).
    choices = []
    if versions:
        legacy = [(n + 1, v) for n, v in enumerate(versions) if is_legacy(v, game)]
        if variants:
            choices = [(f"{v}, {var}", vn, wn + 1) for vn, v in legacy for wn, var in enumerate(variants)]
        else:
            choices = [(v, vn, None) for vn, v in legacy]
    elif variants:
        choices = [(v, None, n + 1) for n, v in enumerate(variants) if is_legacy(v, game)]
    rows = []
    for label, version, variant in choices:
        def applies(tags):
            return ((version is None or selected(tags, "version", version))
                    and (variant is None or selected(tags, "variant", variant)))
        base = next((b for t, b in bases if applies(t)), None)
        if base is None:
            continue
        lines = [(n < implicit_count, rest) for n, (tags, rest) in enumerate(mods)
                 if applies(tags) and rest not in PROPERTIES]
        bad = [rest for _, rest in lines if not MOD.match(rest)]
        if bad:
            rows.append((None, f"{name} ({label}): not a mod id: {bad[0]}"))
            continue
        implicit = [rest for imp, rest in lines if imp]
        explicit = [rest for imp, rest in lines if not imp]
        rows.append(((name, label.replace("\t", " "), base, " | ".join(implicit), " | ".join(explicit)), None))
    return rows, None


def read_files(commit, source):
    for f in FILES:
        if source:
            with open(os.path.join(source, f + ".lua"), encoding="utf-8") as h:
                yield f, h.read()
        else:
            url = f"https://raw.githubusercontent.com/PathOfBuildingCommunity/PathOfBuilding/{commit}/src/Export/Uniques/{f}.lua"
            with urllib.request.urlopen(url) as r:
                yield f, r.read().decode("utf-8")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--commit", default=DEFAULT_COMMIT)
    ap.add_argument("--game", default="3.29")
    ap.add_argument("--source")
    ap.add_argument("--mods-db")
    ap.add_argument("--out", default=OUT)
    args = ap.parse_args()
    game = version_tuple(args.game)

    rows, skipped = [], []
    for _, text in read_files(args.commit, args.source):
        for block in blocks(text):
            result, reason = legacy_versions(block, game)
            if reason:
                skipped.append(reason)
                continue
            for row, problem in result:
                if problem:
                    skipped.append(problem)
                else:
                    rows.append(row)

    known = None
    if args.mods_db:
        db = sqlite3.connect(f"file:{args.mods_db}?mode=ro", uri=True)
        known = {r[0] for r in db.execute("select Id from Mods")}
        unknown = [r for r in rows if any(MOD.match(m)[1] not in known
                                          for col in (3, 4) for m in r[col].split(" | ") if m)]
        print(f"{len(unknown)} version(s) name a mod the game data does not have", file=sys.stderr)

    with open(args.out, "w", encoding="utf-8", newline="\n") as out:
        out.write("# Legacy versions of uniques, from Path of Building Community's src/Export/Uniques (MIT; item data (c)\n")
        out.write(f"# Grinding Gear Games), commit {args.commit}, for a {args.game} game. Written by tools/gen_legacy_uniques.py:\n")
        out.write("# do not edit by hand. Columns: unique, version, base, implicits, explicits; modifiers are mod ids joined\n")
        out.write("# by \" | \", each with an optional legacy range per stat: Id[min,max][min,max].\n")
        for row in rows:
            out.write("\t".join(row) + "\n")
    print(f"{len(rows)} legacy version(s) of {len({r[0] for r in rows})} unique(s); {len(skipped)} left out", file=sys.stderr)
    for s in skipped:
        print("  left out: " + s, file=sys.stderr)


if __name__ == "__main__":
    main()
