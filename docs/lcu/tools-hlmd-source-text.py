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
    print("HLMD source text round-trip self-test passed")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--write", action="store_true")
    mode.add_argument("--check", action="store_true")
    mode.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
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
