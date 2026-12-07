"""Evaluate draft-time win estimates on sanitized, chronologically separate cohorts."""
import argparse
from collections import defaultdict
from dataclasses import dataclass
import json
import math
from pathlib import Path
from random import Random
import re
import sys


MAX_ROWS = 500_000
MAX_STRATA = 1_024
MAX_LINE_BYTES = 2_048
MAX_EXPORT_BYTES = 128 * 1024
MAX_EXPORT_FILES = 20_000
MIN_PAIRED_INTERVAL = 30
PAIR_RESAMPLES = 500
FIELDS = {"episode", "patch", "queueId", "phase", "observedAtMs", "outcomeAtMs", "ally", "enemy", "won"}
ROLE_FIELDS = {"allyRoles", "enemyRoles"}
ROLES = ("TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY")
MAX_EPOCH_MS = 253402300799999


@dataclass(frozen=True)
class Draft:
    episode: str
    patch: str
    queue: int
    phase: str
    observed: int
    outcome: int
    ally: tuple
    enemy: tuple
    ally_roles: tuple
    enemy_roles: tuple
    won: bool

    @property
    def group(self):
        return self.patch, self.queue, self.phase

    @property
    def visibility(self):
        return "both-visible" if self.ally and self.enemy else "ally-visible" if self.ally else "unavailable"


def valid_int(value, low, high):
    return type(value) is int and low <= value <= high


def read_team(team):
    if not isinstance(team, list) or len(team) != 5:
        raise ValueError("team must contain five known champion IDs or null slots")
    heroes = tuple(champion for champion in team if champion is not None)
    if any(not valid_int(hero, 1, 65535) for hero in heroes) or len(set(heroes)) != len(heroes):
        raise ValueError("invalid or duplicate champion in one team")
    return heroes


def read_roles(team, roles):
    if not isinstance(roles, list) or len(roles) != len(team):
        raise ValueError("role arrays must align with the five draft slots")
    if any(role is not None and role not in ROLES for role in roles):
        raise ValueError("invalid assigned draft role")
    return tuple((hero, role) for hero, role in zip(team, roles) if hero is not None and role is not None)


def read_draft(row):
    if not isinstance(row, dict) or set(row) - ROLE_FIELDS != FIELDS:
        raise ValueError("unexpected columns in v1 draft row")
    if not isinstance(row["episode"], str) or not re.fullmatch("[0-9a-f]{32}", row["episode"]):
        raise ValueError("episode must be a locally generated opaque key")
    if not isinstance(row["patch"], str) or not re.fullmatch(r"[0-9]{1,3}\.[0-9]{1,3}", row["patch"]):
        raise ValueError("patch must identify a major.minor version")
    if not valid_int(row["queueId"], 1, 65535) or row["phase"] not in ("BAN_PICK", "FINALIZATION"):
        raise ValueError("unsupported queue or draft phase")
    if not valid_int(row["observedAtMs"], 1, MAX_EPOCH_MS) or not valid_int(row["outcomeAtMs"], 1, MAX_EPOCH_MS):
        raise ValueError("invalid UTC epoch timestamp")
    if row["observedAtMs"] >= row["outcomeAtMs"] or type(row["won"]) is not bool:
        raise ValueError("need a draft preceding a known binary outcome")
    ally, enemy = read_team(row["ally"]), read_team(row["enemy"])
    ally_roles = read_roles(row["ally"], row["allyRoles"]) if "allyRoles" in row else ()
    enemy_roles = read_roles(row["enemy"], row["enemyRoles"]) if "enemyRoles" in row else ()
    return Draft(row["episode"], row["patch"], row["queueId"], row["phase"], row["observedAtMs"],
                 row["outcomeAtMs"], ally, enemy, ally_roles, enemy_roles, row["won"])


def unique_json_object(items):
    data = {}
    for key, value in items:
        if key in data:
            raise ValueError("duplicate JSON field")
        data[key] = value
    return data


def game_id(value):
    return isinstance(value, str) and re.fullmatch(r"[1-9][0-9]{0,18}", value) and int(value) <= 2**63 - 1


def load_outcome_exports(directory):
    outcomes = {}
    for number, file in enumerate(directory.glob("*.json"), 1):
        if number > MAX_EXPORT_FILES:
            raise ValueError("match export limit exceeded")
        if file.is_symlink() or not file.is_file():
            raise ValueError(f"match export #{number}: expected a regular file")
        with file.open("rb") as stream:
            payload = stream.read(MAX_EXPORT_BYTES + 1)
        if len(payload) > MAX_EXPORT_BYTES:
            raise ValueError(f"match export #{number}: size exceeds limit")
        try:
            record = json.loads(payload.decode("utf-8-sig"), object_pairs_hook=unique_json_object)
        except (ValueError, RecursionError) as exc:
            raise ValueError(f"match export #{number}: invalid JSON") from exc
        if (not isinstance(record, dict) or record.get("schema") != "ggman-match-detail"
                or type(record.get("version")) is not int or record["version"] != 1
                or not game_id(record.get("gameId")) or record["gameId"] in outcomes
                or not valid_int(record.get("queueId"), 1, 65535) or record.get("mode") != "CLASSIC"
                or record.get("selectedOutcome") not in ("win", "loss")
                or not valid_int(record.get("selectedParticipant"), 1, 30)
                or not isinstance(record.get("participants"), list)):
            raise ValueError(f"match export #{number}: require a unique CLASSIC match with a resolved outcome")
        selected = [row for row in record["participants"] if isinstance(row, dict)
                    and type(row.get("participantId")) is int and row["participantId"] == record["selectedParticipant"]]
        if len(selected) != 1 or not valid_int(selected[0].get("championId"), 1, 65535):
            raise ValueError(f"match export #{number}: selected champion is unresolved")
        created, duration = record.get("playedAtUnixMs"), record.get("durationSeconds")
        if ((created is not None and not valid_int(created, 1, MAX_EPOCH_MS))
                or (duration is not None and not valid_int(duration, 1, 2**31 - 1))):
            raise ValueError(f"match export #{number}: invalid match timing")
        earliest_end = created + duration * 1000 if created is not None and duration is not None else None
        if earliest_end is not None and earliest_end > MAX_EPOCH_MS:
            raise ValueError(f"match export #{number}: invalid match completion time")
        outcomes[record["gameId"]] = (record["queueId"], selected[0]["championId"],
                                      record["selectedOutcome"] == "win", earliest_end)
    if not outcomes:
        raise ValueError("no ggman-match-detail exports found")
    return outcomes


def pair_outcome(row, outcomes):
    if (not isinstance(row, dict) or set(row) - ROLE_FIELDS != ((FIELDS - {"won"}) | {"gameId", "selfChampion"})
            or not game_id(row["gameId"]) or not valid_int(row["selfChampion"], 1, 65535)):
        raise ValueError("unexpected fields for local export pairing")
    match = outcomes.get(row["gameId"])
    if match is None or (row["queueId"], row["selfChampion"]) != match[:2] or row["selfChampion"] not in read_team(row["ally"]):
        raise ValueError("no outcome matches the draft's game, queue and local champion")
    # A result dated before the exported game could have ended must not leak into an earlier cohort.
    earliest_end = match[3]
    if earliest_end is not None and (not valid_int(row["outcomeAtMs"], 1, MAX_EPOCH_MS)
                                     or row["outcomeAtMs"] < earliest_end):
        raise ValueError("claimed outcome predates the exported match's possible completion")
    if (earliest_end is not None and valid_int(row["observedAtMs"], 1, MAX_EPOCH_MS)
            and row["observedAtMs"] >= earliest_end):
        raise ValueError("draft observation is not before exported match completion")
    return {key: value for key, value in row.items() if key not in ("gameId", "selfChampion")} | {"won": match[2]}


def split_drafts(path, calibration_start, evaluation_start, outcomes=None):
    strata = defaultdict(lambda: ([], [], []))
    episodes = {}
    paired_games = {}
    dropped = 0
    with path.open("rb") as stream:
        line_number = 0
        while raw := stream.readline(MAX_LINE_BYTES + 1):
            line_number += 1
            if line_number > MAX_ROWS:
                raise ValueError("input exceeds row limit")
            try:
                if len(raw) > MAX_LINE_BYTES:
                    raise ValueError("row exceeds byte limit")
                row = json.loads(raw.decode("utf-8-sig" if line_number == 1 else "utf-8"),
                                 object_pairs_hook=unique_json_object)
                draft = read_draft(pair_outcome(row, outcomes) if outcomes is not None else row)
                game = row["gameId"] if outcomes is not None else None
                if game is not None and paired_games.setdefault(game, draft.episode) != draft.episode:
                    raise ValueError("one game maps to multiple draft episodes")
                episode_key = (draft.patch, draft.queue, draft.outcome, draft.won, game)
                if draft.episode not in episodes:
                    episodes[draft.episode] = (episode_key, {})
                key, phases = episodes[draft.episode]
                if key != episode_key or draft.phase in phases:
                    raise ValueError("duplicate or conflicting episode observation")
                phases[draft.phase] = draft.observed
                # File order is irrelevant; a phase from after finalization cannot
                # serve as the earlier BAN_PICK observation for the same game.
                if ("BAN_PICK" in phases and "FINALIZATION" in phases
                        and phases["BAN_PICK"] > phases["FINALIZATION"]):
                    raise ValueError("BAN_PICK observation follows FINALIZATION in the same episode")
            except json.JSONDecodeError as exc:
                raise ValueError(f"line {line_number}: malformed JSON") from exc
            except (ValueError, RecursionError) as exc:
                message = str(exc) if type(exc) is ValueError else "invalid UTF-8 or JSON nesting"
                raise ValueError(f"line {line_number}: {message}") from exc

            if draft.outcome < calibration_start:
                cohort = 0
            elif draft.observed >= calibration_start and draft.outcome < evaluation_start:
                cohort = 1
            elif draft.observed >= evaluation_start:
                cohort = 2
            else:
                dropped += 1
                continue
            if draft.group not in strata and len(strata) >= MAX_STRATA:
                raise ValueError("input exceeds patch, queue and phase group limit")
            strata[draft.group][cohort].append(draft)
    if not episodes:
        raise ValueError("no draft rows supplied")
    return strata, dropped


def rate(wins, count):
    return (wins + 1) / (count + 2)


def train(rows, minimum):
    baseline = rate(sum(row.won for row in rows), len(rows))
    stats = defaultdict(lambda: [0, 0])
    role_stats = defaultdict(lambda: [0, 0])
    for row in rows:
        for side, heroes in (("ally", row.ally), ("enemy", row.enemy)):
            for hero in heroes:
                stats[side, hero][0] += row.won
                stats[side, hero][1] += 1
        for side, pairs in (("ally", row.ally_roles), ("enemy", row.enemy_roles)):
            for hero, role in pairs:
                role_stats[side, hero, role][0] += row.won
                role_stats[side, hero, role][1] += 1
    # Shrink sparse single-champion rates toward the training stratum baseline.
    effects = {key: (wins + minimum * baseline) / (count + minimum) - baseline
               for key, (wins, count) in stats.items() if count >= minimum}
    for (side, hero, role), (wins, count) in role_stats.items():
        if count >= minimum:
            prior = baseline + effects[side, hero]
            effects[side, hero, role] = (wins + minimum * prior) / (count + minimum) - baseline
    return baseline, effects


def team_effects(side, heroes, observed_roles, effects):
    roles = dict(observed_roles)
    return [effects.get((side, hero, roles.get(hero)), effects[side, hero])
            for hero in heroes if (side, hero) in effects]


def score(row, baseline, effects, use_enemy):
    allies = team_effects("ally", row.ally, row.ally_roles, effects)
    enemies = team_effects("enemy", row.enemy, row.enemy_roles, effects) if use_enemy else []
    if not allies or (use_enemy and not enemies):
        return None
    mean_ally = sum(allies) / len(allies)
    if not enemies:
        return baseline + mean_ally
    return baseline + (mean_ally + sum(enemies) / len(enemies)) / 2


def score_bin(value):
    return min(9, int(10 * value))


def wilson(wins, size):
    z = 1.959963984540054
    observed = wins / size
    divisor = 1 + z * z / size
    center = (observed + z * z / (2 * size)) / divisor
    radius = z * math.sqrt(observed * (1 - observed) / size + z * z / (4 * size * size)) / divisor
    return [round(max(0.0, center - radius), 6), round(min(1.0, center + radius), 6)]


def metrics(rows):
    count = len(rows)
    if not count:
        return None
    return {"brier": round(sum((p - won) ** 2 for p, won in rows) / count, 8),
            "logLoss": round(-sum(math.log(p if won else 1 - p) for p, won in rows) / count, 8)}


def paired_deltas(rows):
    """Candidate minus reference loss on the same chronological holdout rows."""
    bp, lp = [0.0], [0.0]
    for candidate, reference, won in rows:
        bp.append(bp[-1] + ((candidate - won) ** 2 - (reference - won) ** 2))
        c, r = (candidate, reference) if won else (1 - candidate, 1 - reference)
        lp.append(lp[-1] + (math.log(r) - math.log(c)))
    count = len(bp) - 1
    if not count:
        return {"n": 0, "brierDelta": None, "logLossDelta": None, "interval95": None}
    result = {"n": count, "brierDelta": round(bp[-1] / count, 8),
              "logLossDelta": round(lp[-1] / count, 8), "interval95": None}
    if count < MIN_PAIRED_INTERVAL:
        return result

    def circular_sum(prefix, start, length):
        end = start + length
        return (prefix[end] if end <= count else prefix[count] + prefix[end - count]) - prefix[start]

    # Use one set of consecutive-block draws for both losses on every replicate.
    length = math.isqrt(count)
    blocks, remainder = divmod(count, length)
    rng = Random(0)
    b_draws, l_draws = [], []
    for _ in range(PAIR_RESAMPLES):
        b_total = l_total = 0.0
        for _ in range(blocks):
            start = rng.randrange(count)
            b_total += circular_sum(bp, start, length)
            l_total += circular_sum(lp, start, length)
        if remainder:
            start = rng.randrange(count)
            b_total += circular_sum(bp, start, remainder)
            l_total += circular_sum(lp, start, remainder)
        b_draws.append(b_total / count)
        l_draws.append(l_total / count)

    def limits(draws):
        draws.sort()
        return [round(draws[math.floor(0.025 * (PAIR_RESAMPLES - 1))], 8),
                round(draws[math.ceil(0.975 * (PAIR_RESAMPLES - 1))], 8)]

    result["interval95"] = {"method": "chronological-circular-block-percentile",
                            "blockLength": length, "resamples": PAIR_RESAMPLES,
                            "brier": limits(b_draws), "logLoss": limits(l_draws)}
    return result


def evaluate_visibility(name, use_enemy, calib, test, baseline, effects, minimum):
    bins = defaultdict(list)
    calibrated = defaultdict(list)
    for row in calib:
        if row.visibility != name:
            continue
        value = score(row, baseline, effects, use_enemy)
        if value is not None:
            bins[score_bin(value)].append(row.won)

    eligible = [row for row in test if row.visibility == name]
    insufficient_features, insufficient_calibration = 0, 0
    for row in eligible:
        value = score(row, baseline, effects, use_enemy)
        if value is None:
            insufficient_features += 1
            continue
        bin_id = score_bin(value)
        if len(bins[bin_id]) < minimum:
            insufficient_calibration += 1
            continue
        calibrated[bin_id].append(row)

    predictions, reliability = {}, []
    for bin_id, outcomes in sorted(bins.items()):
        wins, count = sum(outcomes), len(outcomes)
        observed = calibrated[bin_id]
        probability = rate(wins, count) if count >= minimum else None
        predictions.update((row.episode, (probability, row.won)) for row in observed)
        reliability.append({"rawBin": bin_id, "calibrationN": count, "estimate": probability,
                            "calibrationOutcomeInterval95": wilson(wins, count) if probability is not None else None,
                            "evaluationN": len(observed),
                            "evaluationObservedRate": sum(row.won for row in observed) / len(observed) if observed else None})

    return {"eligible": len(eligible), "predicted": len(predictions),
            "coverage": len(predictions) / len(eligible) if eligible else None,
            "abstainedInsufficientFeatures": insufficient_features,
            "abstainedInsufficientCalibration": insufficient_calibration,
            "candidate": metrics(list(predictions.values())),
            "matchedBaseline": metrics([(baseline, won) for _, won in predictions.values()]),
            "pairedVsBaseline": paired_deltas((predictions[row.episode][0], baseline, row.won)
                                              for row in eligible if row.episode in predictions),
            "bins": reliability}, predictions


def evaluate(strata, dropped, calibration_start, evaluation_start, minimum):
    results = []
    for (patch, queue, phase), (training, calib, test) in sorted(strata.items()):
        result = {"patch": patch, "queueId": queue, "phase": phase,
                  "trainingN": len(training), "calibrationN": len(calib), "evaluationN": len(test),
                  "unavailableEvaluationN": sum(row.visibility == "unavailable" for row in test)}
        if len(training) < minimum or len(calib) < minimum or len(test) < minimum:
            result["status"] = "insufficient-cohorts"
        else:
            baseline, effects = train(training, minimum)
            test = sorted(test, key=lambda row: (row.observed, row.episode))
            result["baseline"] = metrics([(baseline, row.won) for row in test])
            ally, _ = evaluate_visibility("ally-visible", False, calib, test, baseline, effects, minimum)
            both, both_predictions = evaluate_visibility("both-visible", True, calib, test, baseline, effects, minimum)
            ally_when_both, ally_predictions = evaluate_visibility("both-visible", False, calib, test, baseline, effects, minimum)
            result["visibility"] = {"ally-visible": ally, "both-visible": both,
                                    "ally-model-on-both-visible": ally_when_both}
            shared_keys = both_predictions.keys() & ally_predictions.keys()
            shared = [row.episode for row in test if row.episode in shared_keys]
            result["matchedBothVisible"] = {
                "count": len(shared),
                "baseline": metrics([(baseline, both_predictions[key][1]) for key in shared]),
                "ally": metrics([ally_predictions[key] for key in shared]),
                "both": metrics([both_predictions[key] for key in shared]),
                "pairedBothVsAlly": paired_deltas((both_predictions[key][0], ally_predictions[key][0],
                                                  both_predictions[key][1]) for key in shared),
            }
            result["status"] = ("evaluated" if any(x["predicted"] for x in result["visibility"].values())
                                else "no-supported-predictions")
        results.append(result)
    return {"schema": "hlmd-draft-calibration-v1", "calibrationStartMs": calibration_start,
            "evaluationStartMs": evaluation_start, "minimumSupport": minimum,
            "excludedCrossBoundaryRows": dropped, "strata": results}


def self_test():
    import tempfile
    first, second = 1000, 2000
    records = []
    for base in (1, first, second):
        for i in range(100):
            ally = 1 if i % 50 < 25 else 2
            enemy = [5 if ally == 1 else 6, None, None, None, None] if i >= 50 else [None] * 5
            records.append({"episode": f"{len(records):032x}", "patch": "16.23", "queueId": 420,
                            "phase": "FINALIZATION", "observedAtMs": base + i, "outcomeAtMs": base + i + 40,
                            "ally": [ally, None, None, None, None], "enemy": enemy, "won": ally == 1})
    crossing = dict(records[0], episode="a" * 32, observedAtMs=first - 1, outcomeAtMs=first)
    unseen = dict(records[-1], episode="b" * 32, ally=[3, None, None, None, None],
                  enemy=[4, None, None, None, None])
    records.extend((crossing, unseen))
    with tempfile.TemporaryDirectory() as temp:
        path = Path(temp) / "fixture.jsonl"
        def write(rows):
            path.write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8-sig")

        write(records)
        strata, dropped = split_drafts(path, first, second)
        assert dropped == 1
        report = evaluate(strata, dropped, first, second, 20)["strata"][0]
        assert (report["trainingN"], report["calibrationN"], report["evaluationN"]) == (100, 100, 101)
        ally = report["visibility"]["ally-visible"]
        both = report["visibility"]["both-visible"]
        assert ally["predicted"] == 50 and ally["candidate"]["brier"] < ally["matchedBaseline"]["brier"]
        assert both["predicted"] == 50 and both["abstainedInsufficientFeatures"] == 1
        assert report["matchedBothVisible"]["count"] == 50
        delta = ally["pairedVsBaseline"]
        assert delta["n"] == 50 and delta["brierDelta"] < 0 and delta["interval95"]["brier"][1] < 0
        assert abs(delta["brierDelta"] - (ally["candidate"]["brier"] - ally["matchedBaseline"]["brier"])) < 2e-8
        assert report["matchedBothVisible"]["pairedBothVsAlly"]["n"] == 50
        assert paired_deltas([(0.7, 0.7, True)] * 31)["interval95"]["brier"] == [0.0, 0.0]
        small = paired_deltas([(0.8, 0.5, True)] * 29)
        assert small["logLossDelta"] < 0 and small["interval95"] is None
        assert paired_deltas([])["brierDelta"] is None
        balanced = paired_deltas([(0.8, 0.5, True)] * 25 + [(0.5, 0.8, True)] * 25)
        assert abs(balanced["brierDelta"]) < 1e-8
        assert balanced["interval95"]["brier"][0] < 0 < balanced["interval95"]["brier"][1]
        write(list(reversed(records)))
        shuffled, excluded = split_drafts(path, first, second)
        shuffled_report = evaluate(shuffled, excluded, first, second, 20)["strata"][0]
        assert shuffled_report["matchedBothVisible"]["pairedBothVsAlly"] == report["matchedBothVisible"]["pairedBothVsAlly"]
        assert shuffled_report["visibility"]["ally-visible"]["pairedVsBaseline"] == delta
        assert evaluate(strata, dropped, first, second, 120)["strata"][0]["status"] == "insufficient-cohorts"
        alternate_roles = [read_draft(dict(record, ally=[1, None, None, None, None],
                                           allyRoles=["TOP" if record["won"] else "MIDDLE", None, None, None, None]))
                           for record in records[:100]]
        prior, effects = train(alternate_roles, 20)
        assert score(alternate_roles[0], prior, effects, False) > prior
        assert score(alternate_roles[25], prior, effects, False) < prior
        assert score(read_draft(records[0]), prior, effects, False) == prior
        write(records + [records[0]])
        try:
            split_drafts(path, first, second)
        except ValueError as exc:
            assert "duplicate or conflicting" in str(exc)
        else:
            raise AssertionError("accepted duplicated episode")

        final = dict(records[10], observedAtMs=24)
        earlier = dict(final, phase="BAN_PICK", observedAtMs=20)
        for ordered_rows in ([earlier, final], [final, earlier],
                             [final, dict(earlier, observedAtMs=final["observedAtMs"])]):
            write(ordered_rows)
            phase_strata, excluded = split_drafts(path, first, second)
            assert len(phase_strata) == 2 and excluded == 0
        reversed_phase = dict(earlier, observedAtMs=25)
        for ordered_rows in ([reversed_phase, final], [final, reversed_phase]):
            write(ordered_rows)
            try:
                split_drafts(path, first, second)
            except ValueError as exc:
                assert "BAN_PICK observation follows FINALIZATION" in str(exc) and final["episode"] not in str(exc)
            else:
                raise AssertionError("accepted reversed episode phase times")

        directory = Path(temp) / "outcomes"
        directory.mkdir()
        known_match = "9007199254740993"
        (directory / "export.json").write_text(json.dumps({
            "schema": "ggman-match-detail", "version": 1, "gameId": known_match, "queueId": 420, "mode": "CLASSIC",
            "selectedOutcome": "win", "selectedParticipant": 7, "participants": [{"participantId": 7, "championId": 1}],
        }), encoding="utf-8-sig")
        outcomes = load_outcome_exports(directory)
        pair = {key: value for key, value in records[0].items() if key != "won"} | {"gameId": known_match, "selfChampion": 1}
        write([pair])
        strata, _ = split_drafts(path, first, second, outcomes)
        assert strata[("16.23", 420, "FINALIZATION")][0][0].won
        try:
            pair_outcome(dict(pair, selfChampion=2), outcomes)
        except ValueError as exc:
            assert "local champion" in str(exc) and known_match not in str(exc)
        else:
            raise AssertionError("accepted mismatched outcome export")
        export = directory / "export.json"
        earned = json.loads(export.read_text(encoding="utf-8-sig"))
        export.write_text(json.dumps(dict(earned, playedAtUnixMs=100, durationSeconds=1)), encoding="utf-8")
        dated = load_outcome_exports(directory)
        try:
            write([pair])
            split_drafts(path, first, second, dated)
        except ValueError as exc:
            assert "predates" in str(exc) and known_match not in str(exc)
        else:
            raise AssertionError("accepted a result before exported completion")
        write([dict(pair, outcomeAtMs=1100)])
        kept, excluded = split_drafts(path, first, second, dated)
        assert not kept and excluded == 1  # The outcome crossing the first boundary cannot train either cohort.
        assert pair_outcome(dict(pair, observedAtMs=1099, outcomeAtMs=1101), dated)["won"]
        for observed_at in (1100, 1101):
            suspicious = dict(pair, observedAtMs=observed_at, outcomeAtMs=1200)
            try:
                pair_outcome(suspicious, dated)
            except ValueError as exc:
                assert "not before exported match completion" in str(exc) and known_match not in str(exc)
            else:
                raise AssertionError("accepted a draft observed after the exported game could have finished")
        write([pair, dict(pair, episode="c" * 32)])
        try:
            split_drafts(path, first, second, outcomes)
        except ValueError as exc:
            assert "multiple draft episodes" in str(exc)
        else:
            raise AssertionError("counted a paired game twice")
    print("HLMD draft calibration self-test passed")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--input", type=Path)
    parser.add_argument("--outcomes-dir", type=Path, help="Pair locally with GGman My Matches JSON exports")
    parser.add_argument("--calibration-start-ms", type=int)
    parser.add_argument("--evaluation-start-ms", type=int)
    parser.add_argument("--minimum-support", type=int, default=30)
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return
    first, second = args.calibration_start_ms, args.evaluation_start_ms
    if (args.input is None or not valid_int(first, 1, MAX_EPOCH_MS)
            or not valid_int(second, 1, MAX_EPOCH_MS) or first >= second):
        parser.error("provide --input and increasing UTC epoch milliseconds for both holdout boundaries")
    if not valid_int(args.minimum_support, 20, 10_000):
        parser.error("--minimum-support must be 20 to 10000")
    outcomes = load_outcome_exports(args.outcomes_dir) if args.outcomes_dir else None
    strata, dropped = split_drafts(args.input, first, second, outcomes)
    print(json.dumps(evaluate(strata, dropped, first, second, args.minimum_support), indent=2, allow_nan=False))


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError) as exc:
        sys.exit(f"HLMD draft calibration error: {exc}")
