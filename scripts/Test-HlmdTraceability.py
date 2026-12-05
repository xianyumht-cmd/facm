"""Verify the HLMD scope shared by the matrix, master plan, and capability ledger."""

from collections import Counter
from pathlib import Path
import re


LCU = Path(__file__).resolve().parent.parent / "docs" / "lcu"
ROW = re.compile(r"^\| ([A-I][1-9][0-9]*) \| (.*)$", re.M)
EXCLUDED = {"A1", "A5", "C1", "E1", "F1", "F3", "I1", "I6"}
ORIGINAL = dict(zip("ABCDEFGHI", (6, 12, 5, 12, 3, 3, 5, 6, 9)))


def rows(name):
    items = ROW.findall((LCU / name).read_text(encoding="utf-8"))
    result = dict(items)
    if len(items) != len(result):
        raise ValueError(name + " contains duplicate capability IDs")
    return result


def main():
    expected = {f"{group}{number}" for group, count in ORIGINAL.items()
                for number in range(1, count + 1)}
    matrix = rows("CAPABILITY-MATRIX.md")
    plan = rows("PRODUCT-INTEGRATION-PLAN.md")
    ledger = rows("CAPABILITY-LEDGER.md")
    for name, data in (("matrix", matrix), ("plan", plan), ("ledger", ledger)):
        if data.keys() != expected:
            raise ValueError(f"{name} ID drift: missing {sorted(expected - data.keys())}, "
                             f"extra {sorted(data.keys() - expected)}")
    for name, data in (("plan", plan), ("ledger", ledger)):
        excluded = {key for key, body in data.items()
                    if any(re.match(r"Owner[- ]excluded\b", cell.strip(), re.I)
                           for cell in body.split("|")[1:])}
        if excluded != EXCLUDED:
            raise ValueError(f"{name} owner exclusion drift: {sorted(excluded ^ EXCLUDED)}")
    playbook = (LCU / "FEATURE-PLAYBOOK.md").read_text(encoding="utf-8")
    ledger_text = (LCU / "CAPABILITY-LEDGER.md").read_text(encoding="utf-8")
    playbook_ids = re.findall(r"^### (\d+\.\d+) ", playbook, re.M)
    ledger_playbook_ids = re.findall(r"^\| (\d+(?:\.\d+)?) \|", ledger_text, re.M)
    if len(playbook_ids) != 29 or len(set(playbook_ids)) != 29 or ledger_playbook_ids != playbook_ids + ["6", "7"]:
        raise ValueError("Playbook inventory drift")
    l1 = ledger_text.split("## Additional L1 groups", 1)[-1]
    if len(re.findall(r"^\| [^|-][^|]+ \|", l1, re.M)) != 7:  # Header and six group rows.
        raise ValueError("L1 group inventory drift")
    print("Playbook traceability verified: 29 numbered sections, 2 unnumbered operations and 6 L1 groups.")
    active = Counter(key[0] for key in expected - EXCLUDED)
    print("HLMD traceability verified: 61 original, 53 active, 8 owner-excluded; "
          + "/".join(group + str(active[group]) for group in ORIGINAL))
    print("Owner exclusions: " + ", ".join(sorted(EXCLUDED)))
    print("This check verifies traceability and scope only.")


if __name__ == "__main__":
    main()
