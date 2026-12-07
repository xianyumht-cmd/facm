#!/usr/bin/env python3
"""Replay or compare GGman's exported startup evidence offline. No network or raw payloads."""

import argparse
import json
import re
import sys
import zipfile
from pathlib import Path

MAX_EVIDENCE = 1024 * 1024
ENTRY = "league-client-evidence.txt"
STAGES = (
    ("login", "/lol-login/v1/session", "StartupLogin", "succeeded", "not_succeeded"),
    ("platform_config", "/lol-platform-config/v1/initial-configuration-complete", "StartupPlatformConfig", "ready", "not_ready"),
    ("settings", "/lol-settings/v2/ready", "StartupSettings", "ready", "not_ready"),
    ("summoner", "/lol-summoner/v1/summoner-requests-ready", "StartupSummoner", "ready", "not_ready"),
)
QUEUE = "/lol-login/v1/login-queue-state"
ROW = re.compile(r"StartupRequest=GET;Route=([a-z0-9/-]{1,100});HttpStatus=(unavailable|[1-5][0-9]{2});"
                 r"ElapsedMs=([0-9]{1,8});Shape=(not_read|unreadable|empty|null|object|array|boolean|scalar|invalid_json)")
SKIPPED = {"not_run_authorization_rejected", "not_run_deadline"}
STATES = SKIPPED | {"authorization_rejected", "endpoint_unavailable", "http_error", "transport_error", "timeout", "unknown"}
NOT_RUN = {"not_run_client_not_running", "not_run_no_valid_candidate", "not_run_authorization_rejected",
           "not_run_owner_unconfirmed", "not_run_owner_changed"}


def load(path):
    source = Path(path)
    if source.suffix.lower() == ".zip":
        with zipfile.ZipFile(source) as archive:
            entries = [entry for entry in archive.infolist() if entry.filename == ENTRY]
            if len(entries) != 1 or entries[0].file_size > MAX_EVIDENCE:
                raise ValueError("expected one bounded diagnostics evidence entry")
            with archive.open(entries[0]) as stream:
                raw = stream.read(MAX_EVIDENCE + 1)
    else:
        with source.open("rb") as stream:
            raw = stream.read(MAX_EVIDENCE + 1)
    if len(raw) > MAX_EVIDENCE:
        raise ValueError("diagnostics evidence too large")
    return raw.decode("utf-8-sig", errors="strict")


def replay(document):
    values = {}
    requests = []
    labels = {stage[2] + suffix for stage in STAGES for suffix in ("", "ElapsedMs")}
    allowed = labels | {"StartupProbe", "StartupAssessment"}
    for line in document.splitlines():
        key, sep, val = line.partition("=")
        if key == "StartupRequest":
            match = ROW.fullmatch(line)
            if not match or len(requests) >= 5:
                raise ValueError("invalid startup request evidence")
            route, status, elapsed, shape = match.groups()
            requests.append({"route": route, "http": None if status == "unavailable" else int(status),
                             "elapsed_ms": int(elapsed), "shape": shape})
        elif sep and key in allowed:
            if key in values:
                raise ValueError("duplicate startup evidence field")
            values[key] = val

    probe = values.get("StartupProbe")
    if probe in NOT_RUN and not requests and not (labels & values.keys()) and "StartupAssessment" not in values:
        return {"probe": probe, "assessment": None, "stages": [], "optional_queue": None}
    if probe not in {"complete", "partial", "authorization_rejected"} or not labels <= values.keys():
        raise ValueError("missing or incomplete startup evidence (not a replayable export)")

    results = []
    attempted = 0
    stopped = None
    derived = "readiness_observed"
    for label, route, key, success, pending in STAGES:
        state, elapsed = values[key], values[key + "ElapsedMs"]
        if state not in STATES | {success, pending}:
            raise ValueError("invalid startup stage state")
        request = None
        if state in SKIPPED:
            if elapsed != "unknown" or (stopped == "authorization") != (state == "not_run_authorization_rejected"):
                raise ValueError("inconsistent skipped stage")
            stopped = stopped or "deadline"
        else:
            if stopped or attempted >= len(requests):
                raise ValueError("missing or unexpected startup request")
            request = requests[attempted]
            attempted += 1
            if request["route"] != route or str(request["elapsed_ms"]) != elapsed:
                raise ValueError("request order or elapsed time disagrees with stage evidence")
            status = request["http"]
            if (status in (401, 403)) != (state == "authorization_rejected") or (status == 404) != (state == "endpoint_unavailable"):
                raise ValueError("HTTP status disagrees with stage evidence")
            if state in {success, pending} and (status is None or not 200 <= status < 300):
                raise ValueError("reported stage has no successful response")
            if state == "authorization_rejected":
                stopped = "authorization"
        results.append({"stage": label, "state": state, "request": request})
        if derived == "readiness_observed" and state != success:
            derived = ("login_not_succeeded" if label == "login" else label + "_not_ready") if state == pending else label + "_unconfirmed"

    queue = None
    if len(requests) > attempted:
        if (len(requests) != attempted + 1 or stopped or requests[-1]["route"] != QUEUE
                or results[0]["state"] not in {"not_succeeded", "unknown"}):
            raise ValueError("unexpected queue request evidence")
        queue = requests[-1]
    if stopped == "authorization":
        derived = "authorization_rejected"
    observed = all(row["state"] in stages[3:] for row, stages in zip(results, STAGES))
    expected_probe = "authorization_rejected" if stopped == "authorization" else "complete" if observed else "partial"
    if probe != expected_probe or values.get("StartupAssessment") != derived:
        raise ValueError("recorded startup assessment disagrees with replay")

    return {"probe": probe, "assessment": derived, "stages": results, "optional_queue": queue}


def compare(before, after):
    output = []
    for left, right in zip(before["stages"], after["stages"]):
        lreq, rreq = left["request"], right["request"]
        output.append({"stage": left["stage"], "before": left["state"], "after": right["state"],
                       "comparable_elapsed_delta_ms": rreq["elapsed_ms"] - lreq["elapsed_ms"]
                       if lreq and rreq and lreq["http"] is not None and lreq["http"] == rreq["http"]
                       and lreq["shape"] == rreq["shape"] and left["state"] == right["state"] else None})
    return {"before": before, "after": after, "comparison": output}


def self_test():
    def evidence(states, statuses, assessment, probe):
        lines = ["UnrelatedField=must not appear in output", "StartupProbe=" + probe, "StartupAssessment=" + assessment]
        for (_, route, key, *_), state, status in zip(STAGES, states, statuses):
            lines.extend([f"{key}={state}", f"{key}ElapsedMs=" + ("7" if status else "unknown")])
            if status:
                lines.append(f"StartupRequest=GET;Route={route};HttpStatus={status};ElapsedMs=7;Shape=" +
                             ("not_read" if status == 401 else "boolean"))
        return "\n".join(lines)

    ready = evidence(["succeeded", "ready", "ready", "ready"], [200] * 4, "readiness_observed", "complete")
    blocked = evidence(["succeeded", "authorization_rejected"] + ["not_run_authorization_rejected"] * 2,
                       [200, 401, None, None], "authorization_rejected", "authorization_rejected")
    parsed = replay(ready)
    assert parsed["assessment"] == "readiness_observed"
    assert replay(blocked)["stages"][2]["request"] is None
    assert compare(parsed, replay(blocked))["comparison"][1]["comparable_elapsed_delta_ms"] is None
    assert replay("StartupProbe=not_run_owner_changed")["assessment"] is None
    for invalid in [ready.replace("/lol-login/v1/session", "/unknown"), ready.replace("ElapsedMs=7;Shape", "ElapsedMs=8;Shape"),
                    blocked.replace("HttpStatus=401", "HttpStatus=200"), ready + "\nStartupProbe=complete"]:
        try:
            replay(invalid)
        except ValueError:
            continue
        raise AssertionError("invalid fixture accepted")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("exports", nargs="*", help="One diagnostics ZIP/text to replay, or two to compare in order.")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test and not args.exports:
        self_test()
        print("Startup trace replay fixtures passed.")
        return 0
    if args.self_test or not 1 <= len(args.exports) <= 2:
        parser.error("choose --self-test or provide one or two diagnostics exports")
    try:
        snapshots = [replay(load(path)) for path in args.exports]
    except (OSError, RuntimeError, UnicodeError, ValueError, zipfile.BadZipFile):
        print("Invalid or unavailable GGman startup evidence.", file=sys.stderr)
        return 2
    print(json.dumps(snapshots[0] if len(snapshots) == 1 else compare(*snapshots), indent=2, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
