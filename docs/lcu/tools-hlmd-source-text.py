"""Lossless text-access representation of the existing pinned HLMD ZIP.

Research only; never part of GGman application or release inputs.
Each JSONL line holds one exact source string. No source contents go to stdout.
"""
import argparse
import hashlib
import importlib.util
import json
import re
import sys
from pathlib import Path

LCU = Path(__file__).resolve().parent
DEST = LCU / "source-text" / "16.23-tencent"
CHUNK_CHARS = 24000
LINES_PER_FILE = 4
MAX_FILE_BYTES = 600000
SPEC = importlib.util.spec_from_file_location("hlmd_index", LCU / "tools-hlmd-index.py")
INDEX = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(INDEX)

# Block unmistakable credential/private-key formats rather than copy them into text.
# A clean scan is not a claim that every possible secret format was detected.
SECRET_PATTERNS = (
    re.compile(r"-----BEGIN (?:RSA |EC |OPENSSH |DSA |ENCRYPTED )?PRIVATE KEY-----"),
    re.compile(r"\b(?:gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{60,})\b"),
    re.compile(r"\b(?:AKIA|ASIA)[A-Z0-9]{16}\b"),
    re.compile(r"\bsk-(?:proj-|live-)[A-Za-z0-9_-]{35,}\b"),
)
REVIEW = LCU / "contracts" / "lobby-core-review.md"
REVIEW_ANCHOR = re.compile(
    r"^\| `(?P<member>rcp-[a-z0-9-]+\.js)` \| (?P<offset>[0-9]+) \| `(?P<literal>[^`]+)` \| "
    r"\[text\]\(\.\./source-text/16\.23-tencent/(?P<part>[^#)]+)#L(?P<line>[0-9]+)\) \|$"
)


def encode_member(name, source):
    if not re.fullmatch(r"rcp-[a-z0-9-]+\.js", name):
        raise ValueError("Invalid member name")
    parts = {}
    locations = []
    stride = CHUNK_CHARS * LINES_PER_FILE
    for start in range(0, len(source), stride):
        end = min(len(source), start + stride)
        rows = [json.dumps(source[i:min(i + CHUNK_CHARS, end)], ensure_ascii=False)
                .replace("\u0085", "\\u0085").replace("\u2028", "\\u2028").replace("\u2029", "\\u2029")
                for i in range(start, end, CHUNK_CHARS)]
        body = ("\n".join(rows) + "\n").encode("utf-8")
        if len(body) > MAX_FILE_BYTES:
            raise ValueError("Text part exceeds safe connector size")
        path = f"{name[:-3]}/{start:08d}.jsonl"
        reconstructed = "".join(json.loads(row) for row in rows)
        if reconstructed != source[start:end]:
            raise ValueError("Text part round-trip mismatch")
        parts[path] = body
        locations.append({"file": path, "start": start, "end": end, "lines": len(rows),
                          "sha256": hashlib.sha256(body).hexdigest()})
    return parts, locations


def expected_files():
    members = INDEX.read_archive()
    files = {}
    manifest = {"schema": 1, "archive_sha256": INDEX.ZIP_SHA256,
                "git_blob": INDEX.ZIP_GIT_BLOB, "offset_unit": "zero-based Unicode code points",
                "chunk_chars": CHUNK_CHARS, "lines_per_file": LINES_PER_FILE, "members": {}}
    for name, (original, raw, source) in sorted(members.items()):
        if any(pattern.search(source) for pattern in SECRET_PATTERNS):
            raise ValueError("Credential-like pattern requires review in member " + name)
        parts, locations = encode_member(name, source)
        restored = "".join(json.loads(line)
                           for part in locations
                           for line in parts[part["file"]].decode("utf-8").split("\n") if line)
        if restored.encode("utf-8") != raw:
            raise ValueError("Full member round-trip mismatch: " + name)
        files.update(parts)
        manifest["members"][name] = {"member": original, "characters": len(source),
                                     "bytes": len(raw), "sha256": hashlib.sha256(raw).hexdigest(),
                                     "parts": locations}
    files["manifest.json"] = (json.dumps(manifest, sort_keys=True, ensure_ascii=True,
                                         separators=(",", ":")) + "\n").encode("ascii")
    return files, manifest


def check(files):
    actual = {p.relative_to(DEST).as_posix() for p in DEST.rglob("*") if p.is_file()}
    if actual != set(files):
        raise ValueError(f"Text source file set mismatch: {len(set(files) - actual)} missing, {len(actual - set(files))} extra")
    for name, value in files.items():
        if (DEST / name).read_bytes() != value:
            raise ValueError("Text source bytes mismatch: " + name)


def code_point_offset(raw, source, offset, unit):
    length = len(raw) if unit == "utf8-byte" else len(source)
    if not 0 <= offset < length:
        raise ValueError("Offset is outside the member")
    if unit == "utf8-byte":
        try:
            return len(raw[:offset].decode("utf-8"))
        except UnicodeDecodeError as exc:
            raise ValueError("UTF-8 byte offset splits a code point") from exc
    return offset


def part_location(name, offset):
    stride = CHUNK_CHARS * LINES_PER_FILE
    start = offset // stride * stride
    return f"{name[:-3]}/{start:08d}.jsonl", (offset - start) // CHUNK_CHARS + 1


def locate(members, name, offset, unit):
    if name not in members:
        raise ValueError("Unknown source member")
    _, raw, source = members[name]
    point = code_point_offset(raw, source, offset, unit)
    part, line = part_location(name, point)
    with (DEST / part).open(encoding="utf-8", newline="\n") as stream:
        rows = stream.readlines()
    start = point // CHUNK_CHARS * CHUNK_CHARS
    if line > len(rows) or json.loads(rows[line - 1]) != source[start:start + CHUNK_CHARS]:
        raise ValueError("Committed text row does not match the pinned member: " + part)
    byte_offset = offset if unit == "utf8-byte" else len(source[:point].encode("utf-8"))
    return {"member": name, "code_point_offset": point, "utf8_byte_offset": byte_offset, "part": part, "line": line}


def check_review(members):
    seen = set()
    for row in REVIEW.read_text(encoding="utf-8").splitlines():
        if not row.startswith("| `rcp-"):
            continue
        match = REVIEW_ANCHOR.fullmatch(row)
        if match is None:
            raise ValueError("Invalid reviewed source anchor row")
        name, point, literal, part, line = match.groups()
        offset = int(point)
        location = locate(members, name, offset, "code-point")
        if not members[name][2].startswith(literal, offset) or (part, int(line)) != (location["part"], location["line"]):
            raise ValueError(f"Reviewed anchor mismatch: {name} at code point {offset}")
        if (name, offset) in seen:
            raise ValueError(f"Duplicate reviewed anchor: {name} at code point {offset}")
        seen.add((name, offset))
    if not seen:
        raise ValueError("Reviewed source anchors are missing")
    print(f"Verified {len(seen)} reviewed source anchors and text links")


def self_test():
    sample = "中😀\r\n\t\0\"\\\u2028" + "A" * (CHUNK_CHARS * LINES_PER_FILE + 17)
    parts, locations = encode_member("rcp-fe-fixture.js", sample)
    assert len(parts) == 2 and locations[0]["lines"] == 4
    assert locations[1]["start"] == CHUNK_CHARS * LINES_PER_FILE
    reconstructed = "".join(json.loads(line)
                            for p in locations
                            for line in parts[p["file"]].decode("utf-8").split("\n") if line)
    assert reconstructed == sample
    assert all(len(x) <= MAX_FILE_BYTES for x in parts.values())
    raw = sample.encode("utf-8")
    assert code_point_offset(raw, sample, 7, "utf8-byte") == 2
    assert code_point_offset(raw, sample, 2, "code-point") == 2
    for offset, unit in ((1, "utf8-byte"), (4, "utf8-byte"), (len(raw), "utf8-byte"), (-1, "code-point")):
        try:
            code_point_offset(raw, sample, offset, unit)
        except ValueError:
            continue
        raise AssertionError("Accepted an invalid source coordinate")
    assert part_location("rcp-fe-fixture.js", 95999) == ("rcp-fe-fixture/00000000.jsonl", 4)
    assert part_location("rcp-fe-fixture.js", 96000) == ("rcp-fe-fixture/00096000.jsonl", 1)
    print("HLMD source text round-trip and coordinate self-tests passed")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--write", action="store_true")
    mode.add_argument("--check", action="store_true")
    mode.add_argument("--self-test", action="store_true")
    mode.add_argument("--locate", nargs=2, metavar=("MEMBER", "OFFSET"))
    mode.add_argument("--check-review", action="store_true")
    parser.add_argument("--unit", choices=("code-point", "utf8-byte"),
                        help="Input unit for --locate, default code-point")
    args = parser.parse_args()
    if args.unit is not None and not args.locate:
        parser.error("--unit requires --locate")
    if args.self_test:
        self_test()
        return
    if args.locate:
        name, offset = args.locate
        result = locate(INDEX.read_archive(), name, int(offset), args.unit or "code-point")
        print(json.dumps(result, sort_keys=True))
        return
    if args.check_review:
        check_review(INDEX.read_archive())
        return
    files, manifest = expected_files()
    if args.write:
        if DEST.exists() and any(DEST.iterdir()):
            # Never overwrite an unexpectedly different research version.
            check(files)
        else:
            for name, value in files.items():
                path = DEST / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(value)
    check(files)
    count = sum(len(x["parts"]) for x in manifest["members"].values())
    size = sum(x["bytes"] for x in manifest["members"].values())
    print(f"HLMD source text verified: {len(manifest['members'])} members, {count} parts, {size} original bytes")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError) as exc:
        print("HLMD source text error:", exc, file=sys.stderr)
        sys.exit(1)
