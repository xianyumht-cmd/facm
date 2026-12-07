"""Verify the HLMD scope shared by the matrix, master plan, and capability ledger."""

import argparse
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


def delivery_queue(text, expected, excluded):
    statuses = {"BUILD", "FIELD", "CONTRACT", "CALIBRATION", "EXCLUDED"}
    result = {}
    for key, raw in ROW.findall(text):
        fields = [item.strip() for item in raw.split("|")]
        if len(fields) != 3 or fields[2] or fields[0] not in statuses or len(fields[1]) < 8 or key in result:
            raise ValueError("Invalid or duplicate delivery row: " + key)
        result[key] = (fields[0], fields[1])
    if set(result) != expected:
        raise ValueError("Delivery queue ID drift: " + ", ".join(sorted(set(result) ^ expected)))
    if {key for key, (state, _) in result.items() if state == "EXCLUDED"} != excluded:
        raise ValueError("Delivery queue owner exclusions drifted")
    return result


def test_delivery_queue():
    expected, excluded = {"A1", "B1"}, {"A1"}
    source = "| A1 | EXCLUDED | Owner explicitly excluded this scope |\n| B1 | FIELD | Verify the original client on site |"
    result = delivery_queue(source, expected, excluded)
    assert result["B1"][0] == "FIELD"
    for invalid in (source.replace("B1", "A1"), source.replace("FIELD", "READY"), source.replace("EXCLUDED", "BUILD"),
                    source.splitlines()[0], source.replace("Verify the original client on site", "")):
        try:
            delivery_queue(invalid, expected, excluded)
        except ValueError:
            continue
        raise AssertionError("Accepted a duplicate, missing, or misclassified delivery row")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--queue", action="store_true", help="Show exact rows still needing build, contracts or calibration.")
    options = parser.parse_args()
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
    test_delivery_queue()
    queue = delivery_queue((LCU / "DELIVERY-QUEUE.md").read_text(encoding="utf-8"), expected, EXCLUDED)
    counts = Counter(state for state, _ in queue.values())
    for name in ("BUILD", "CONTRACT", "CALIBRATION", "FIELD", "EXCLUDED"):
        print(f"{name}: {counts[name]}")
        if options.queue and name in {"BUILD", "CONTRACT", "CALIBRATION"}:
            for key, (state, action) in queue.items():
                if state == name:
                    print(f"  {key}: {action}")
    print("This check verifies scope and the next-action inventory, not implementation or field acceptance.")


if __name__ == "__main__":
    main()
