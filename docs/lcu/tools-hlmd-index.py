"""Build HLMD text metadata from existing reports and the pinned original ZIP.

Public index: metadata only. Original source slices stay under ignored artifacts/.
"""
import argparse
import hashlib
import json
import re
import sys
import zipfile
from collections import defaultdict
from pathlib import Path, PurePosixPath

LCU = Path(__file__).resolve().parent
ROOT = LCU.parent.parent
INDEX = LCU / "source-index"
CACHE = ROOT / "artifacts" / "hlmd-index"
ARCHIVE = LCU / "bundles" / "plugin-bundles-16.23-tencent.zip"
ZIP_SHA256 = "2674d8e1ca80e06b2441962fbe530bb01cb1b51ba13388c2647200c2a40c523e"
ZIP_GIT_BLOB = "ae94f171d251ee7877e50a4d2c34a58623e49be8"
ZIP_SIZE = 5473522
JS_SIZE = 26556263
PLUGIN_RE = re.compile(r"^\| \x60(rcp-[a-z0-9-]+)\x60 \| (\d+) \| ([\d.]+ MB) \| (\d+) \| ([^|]+) \|$")
RECORD_RE = re.compile(r"^\| (?:([A-Z]+) \| )?\x60([^\x60]+)\x60 \| (rcp-[^|]+) \|$")
FAMILIES = ("loot", "objectives", "missions", "rewards", "shoppefront", "store", "catalog",
            "inventory", "champ-select", "lobby", "lobby-team-builder", "chat", "gameflow",
            "honor-v2", "end-of-game", "pre-end-of-game", "match-history", "ranked",
            "champion-mastery", "collections", "summoner", "perks", "loadouts", "kiwi-hub",
            "cosmetics", "spectator", "clash", "yourshop")
PATH_RE = re.compile(r"/lol-(?:" + "|".join(sorted(FAMILIES, key=len, reverse=True)) +
                     r")/(?:v\d+/)?[A-Za-z0-9_./{}$:-]{1,180}")
RELATIVE_RE = re.compile(r"^/?v\d+/[A-Za-z0-9_./{}$:-]{1,180}$")
EXCLUDED = re.compile(r"(?:^|[/_-])(?:auth|authentication|token|credentials?|password|rso|vanguard|anticheat|debug|telemetry)(?:$|[/_.-])", re.I)
CHUNK_CHARS = 24000


def fail(message):
    raise ValueError(message)


def write_text(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(value.encode("utf-8"))


def json_text(value):
    return json.dumps(value, ensure_ascii=True, sort_keys=True, separators=(",", ":")) + "\n"


def reports():
    plugins = []
    for line in (LCU / "PLUGIN-BUNDLE-INDEX.md").read_text(encoding="utf-8").splitlines():
        m = PLUGIN_RE.fullmatch(line)
        if m:
            plugins.append(m.groups())
    records = defaultdict(list)
    counts = defaultdict(int)
    names = {p[0] for p in plugins}
    if len(plugins) != 48 or len(names) != 48 or sum(p[4] == "ok" for p in plugins) != 43:
        fail("Historical plugin inventory changed; review version and counts")
    for number, line in enumerate((LCU / "PLUGIN-CAPABILITIES.md").read_text(encoding="utf-8").splitlines(), 1):
        m = RECORD_RE.fullmatch(line)
        if not m:
            continue
        method, route, owners = m.groups()
        method = method or "PATH"
        counts[method] += 1
        for owner in owners.split(", "):
            if owner not in names:
                fail("Unknown historical plugin: " + owner)
            records[owner].append((method, route, number))
    if counts["PATH"] != 1569 or sum(counts.values()) - counts["PATH"] != 200 or len(records) != 10:
        fail("Historical route inventory changed; review version and counts")
    return plugins, records


def recorded_files():
    plugins, records = reports()
    result = {}
    lines = ["# HLMD historical plugin catalog", "",
             "Generated from \x60../PLUGIN-BUNDLE-INDEX.md\x60 and \x60../PLUGIN-CAPABILITIES.md\x60. Recorded counts are not a fresh ZIP scan or proof of callable endpoints.", "",
             "| Plugin | Frames | Historical size | Historical route count | Status | Recorded rows |",
             "|---|---:|---:|---:|---|---:|"]
    for plugin, frames, size, count, status in plugins:
        link = f"[{len(records[plugin])}](recorded/{plugin}.md)" if plugin in records else "0"
        lines.append(f"| \x60{plugin}\x60 | {frames} | {size} | {count} | {status} | {link} |")
    result["catalog.md"] = "\n".join(lines) + "\n"
    for plugin, rows in records.items():
        lines = [f"# {plugin} — historical route records", "",
                 "Generated from \x60../../PLUGIN-CAPABILITIES.md\x60. PATH means a recorded resource/path string, not an HTTP method. Other methods are recorded write-call candidates, not complete request contracts. Relative fragments must not be promoted to full routes without source evidence. Source line refers to the canonical historical report.", "",
                 "| Method | Path or fragment | Source line |", "|---|---|---:|"]
        lines.extend(f"| {method} | \x60{route}\x60 | {number} |" for method, route, number in rows)
        result[f"recorded/{plugin}.md"] = "\n".join(lines) + "\n"
    return result


def compare_files(directory, expected, patterns):
    actual = {p.relative_to(directory).as_posix() for pattern in patterns for p in directory.glob(pattern) if p.is_file()}
    if actual != set(expected):
        fail("Index file set mismatch: missing=" + str(sorted(set(expected) - actual)) + ", extra=" + str(sorted(actual - set(expected))))
    for name, value in expected.items():
        if (directory / name).read_bytes() != value.encode("utf-8"):
            fail("Stale index file: " + name)


def read_archive():
    data = ARCHIVE.read_bytes()
    if len(data) != ZIP_SIZE or hashlib.sha256(data).hexdigest() != ZIP_SHA256:
        fail("Pinned ZIP size or SHA-256 mismatch")
    git_blob = hashlib.sha1(b"blob " + str(len(data)).encode("ascii") + b"\0" + data).hexdigest()
    if git_blob != ZIP_GIT_BLOB:
        fail("Pinned ZIP Git blob mismatch")
    plugins, _ = reports()
    expected = {p[0] + ".js" for p in plugins if p[4] == "ok"}
    members = {}
    with zipfile.ZipFile(ARCHIVE) as z:
        if z.testzip() is not None:
            fail("ZIP CRC failure")
        for info in z.infolist():
            if info.is_dir():
                continue
            name = PurePosixPath(info.filename).name
            if name not in expected:
                if name.endswith(".js"):
                    fail("Unexpected JS member: " + name)
                continue
            if name in members:
                fail("Duplicate JS member: " + name)
            raw = z.read(info)
            text = raw.decode("utf-8", errors="strict")
            members[name] = (info.filename, raw, text)
    if set(members) != expected or sum(len(x[1]) for x in members.values()) != JS_SIZE:
        fail("Pinned ZIP member set or unpacked JS size mismatch")
    return members


def literal_hits(text, literal, limit=32):
    positions = []
    count = 0
    for match in re.finditer(re.escape(literal), text):
        count += 1
        if len(positions) < limit:
            positions.append(match.start())
    return {"count": count, "offsets": positions, "truncated": count > len(positions)}


def safe_literal(route):
    return len(route) <= 220 and not EXCLUDED.search(route) and (
        PATH_RE.fullmatch(route) is not None or RELATIVE_RE.fullmatch(route) is not None)


def source_files(members):
    _, records = reports()
    anchors = json.loads((INDEX / "anchors.json").read_text(encoding="utf-8"))
    if not set(anchors).issubset({n[:-3] for n in members}):
        fail("Unknown anchor plugin")
    result = {}
    member_meta = []
    for name, (original, raw, text) in sorted(members.items()):
        plugin = name[:-3]
        routes = {m.group() for m in PATH_RE.finditer(text) if safe_literal(m.group())}
        routes.update(route for _, route, _ in records.get(plugin, []) if safe_literal(route))
        paths = {route: literal_hits(text, route) for route in sorted(routes)}
        paths = {route: hit for route, hit in paths.items() if hit["count"]}
        symbols = {anchor: literal_hits(text, anchor) for anchor in anchors.get(plugin, [])}
        meta = {"member": original, "bytes": len(raw), "characters": len(text),
                "sha256": hashlib.sha256(raw).hexdigest(), "route_count": len(paths),
                "anchor_count": len(symbols)}
        member_meta.append(meta)
        result[plugin + ".json"] = json_text({"schema": 1, "archive_sha256": ZIP_SHA256,
                                              **meta, "routes": paths, "anchors": symbols})
    result["manifest.json"] = json_text({"schema": 1, "archive_sha256": ZIP_SHA256, "git_blob": ZIP_GIT_BLOB,
                                          "archive_bytes": ZIP_SIZE, "unpacked_js_bytes": JS_SIZE,
                                          "offset_unit": "zero-based Unicode code points",
                                          "scope": "lexical ordinary player-facing paths and curated anchors; not semantic contracts",
                                          "members": member_meta})
    return result


def emit_files(files):
    # ASCII JSON, bounded log lines, lossless reassembly; no source payload.
    for name, value in sorted(files.items()):
        parts = [value[i:i + 12000] for i in range(0, len(value), 12000)]
        for i, part in enumerate(parts):
            print("HLMD_INDEX_PART " + json_text({"name": name, "part": i, "total": len(parts), "data": part}).strip())


def private_chunks(members):
    directory = CACHE / "private-source"
    manifest = {"archive_sha256": ZIP_SHA256, "offset_unit": "zero-based Unicode code points", "members": {}}
    for name, (original, raw, text) in sorted(members.items()):
        parts = []
        for start in range(0, len(text), CHUNK_CHARS):
            end = min(len(text), start + CHUNK_CHARS)
            filename = f"{name[:-3]}/{start:08d}-{end:08d}.txt"
            write_text(directory / filename, text[start:end])
            parts.append({"file": filename, "start": start, "end": end})
        manifest["members"][name] = {"member": original, "sha256": hashlib.sha256(raw).hexdigest(), "chunks": parts}
    write_text(directory / "manifest.json", json_text(manifest))
    print("Private source chunks generated in ignored artifacts/hlmd-index/private-source; do not publish.")


def self_test():
    text = "中文 /lol-loot/v1/player-loot-map; /lol-loot/v1/player-loot-map"
    assert literal_hits(text, "/lol-loot/v1/player-loot-map", 1) == {"count": 2, "offsets": [3], "truncated": True}
    assert literal_hits(text, "absent") == {"count": 0, "offsets": [], "truncated": False}
    assert safe_literal("/lol-loot/v1/player-loot-map")
    assert safe_literal("/v1/player-loot/\x24{e}/redeem")
    assert not safe_literal("/lol-vanguard/v1/test")
    assert not safe_literal("/lol-chat/v1/auth/token")
    assert not safe_literal("/v1/debug")
    assert len(recorded_files()) == 11
    print("HLMD index self-tests passed")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    for flag in ("check-recorded", "write-recorded", "verify-archive", "scan",
                 "check-locations", "private-chunks", "self-test"):
        mode.add_argument("--" + flag, action="store_true")
    mode.add_argument("--find", nargs=2, metavar=("PLUGIN", "LITERAL"))
    parser.add_argument("--emit", action="store_true", help="With --scan, emit metadata only to CI log")
    args = parser.parse_args()
    if args.emit and not args.scan:
        parser.error("--emit requires --scan")
    if args.self_test:
        self_test()
        return
    if args.check_recorded or args.write_recorded:
        files = recorded_files()
        if args.write_recorded:
            for name, value in files.items():
                write_text(INDEX / name, value)
        compare_files(INDEX, files, ["catalog.md", "recorded/*.md"])
        print("Historical text index verified:", len(files), "files")
        return
    members = read_archive()
    print("Pinned ZIP verified:", len(members), "JS members,", JS_SIZE, "unpacked bytes")
    if args.verify_archive:
        return
    if args.find:
        plugin, literal = args.find
        name = plugin if plugin.endswith(".js") else plugin + ".js"
        if name not in members or not literal:
            fail("Unknown member or empty literal")
        print(json_text(literal_hits(members[name][2], literal)), end="")
        return
    if args.private_chunks:
        private_chunks(members)
        return
    files = source_files(members)
    if args.check_locations:
        compare_files(INDEX / "locations", files, ["*.json"])
        print("Original-source location index verified:", len(files), "files")
    else:
        for name, value in files.items():
            write_text(CACHE / "locations" / name, value)
        if args.emit:
            emit_files(files)
        print("Original-source location metadata generated:", len(files), "files")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, zipfile.BadZipFile) as exc:
        print("HLMD index error:", exc, file=sys.stderr)
        sys.exit(1)
