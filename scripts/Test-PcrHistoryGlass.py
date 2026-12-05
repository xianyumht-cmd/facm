"""Exercise the shipped Glass history page with a local synthetic WebView bridge."""
import argparse
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[1]
PAGE = ROOT / "src/FACM/Presentation/Glass/GGman-Unified-Workspace.html"

BRIDGE = """
<script>
window.pcrCommands = [];
window.chrome = window.chrome || {};
window.chrome.webview = {
  postMessage(command) { window.pcrCommands.push(command); },
  addEventListener(name, handler) {
    if (name === "message") window.pcrDeliver = data => handler({data});
  }
};
</script>
"""

PROBE = """
<script>
try {
  const deliver = window.pcrDeliver;
  const newest = "9007199254740993", older = "9007199254740992";
  const get = id => document.getElementById(id);
  const check = (ok, message) => { if (!ok) throw Error(message); };
  const row = (id, champion, kills) => ({
    gameId: id, champion, kills, deaths: 1, assists: 0, outcome: "win"
  });
  const cards = () => Array.from(get("historyList").querySelectorAll("[data-recent-game-id]"));
  deliver("detail:player");
  deliver({type:"history-details", name:"Fixture", rows:[row(newest,"A",1),row(older,"B",9)]});
  check(cards()[0].dataset.recentGameId === newest, "recent order");
  get("historySort").value = "kills";
  get("historySort").dispatchEvent(new Event("change"));
  check(cards()[0].dataset.recentGameId === older, "sorted first row must differ");
  get("historySearch").value = "A";
  get("historySearch").dispatchEvent(new Event("input"));
  check(cards().length === 1, "filtered count");
  cards()[0].click();
  check(window.pcrCommands.at(-1) === "history-open-detail:"+newest, "exact selected string ID");

  deliver("detail:player-advanced");
  deliver({type:"history-advanced-list",rows:[{id:older},{id:newest}]});
  deliver({type:"history-select-local",id:newest});
  check(get("advancedHistoryDetailTitle").textContent.includes(newest), "handoff ID");
  deliver({type:"history-advanced-detail",id:older,status:"Ready",players:[],teams:[],
    review:{champion:"B",outcome:"win",kills:9,deaths:1,assists:0}});
  check(get("advancedHistoryReview").hidden, "late other-match review");
  deliver({type:"history-advanced-detail",id:newest,status:"Ready",players:[],teams:[],
    review:{champion:"A",outcome:"win",kills:1,deaths:1,assists:0}});
  check(!get("advancedHistoryReview").hidden, "selected review");
  deliver({type:"history-advanced-list",rows:[],error:true});
  deliver({type:"history-select-local",id:newest});
  check(get("advancedHistoryDetail").hidden, "missing membership after list replacement");
  // The bridge records the actual browser requests; the route echo below
  // is synthetic and does not claim to test native host navigation.
  const key = (target, name, options = {}) => target.dispatchEvent(new KeyboardEvent(
    "keydown", {key:name,bubbles:true,cancelable:true,...options}));
  const beforeBack = window.pcrCommands.length;
  get("routeTitle").dispatchEvent(new KeyboardEvent("keydown", {
    key:"Escape",bubbles:true,cancelable:true,isComposing:true
  }));
  check(window.pcrCommands.length === beforeBack, "IME escape must not leave analysis");
  key(get("routeTitle"), "ArrowLeft", {altKey:true});
  check(window.pcrCommands.length === beforeBack + 1 &&
    window.pcrCommands.at(-1) === "back", "analysis keyboard back command");
  deliver("detail:player");
  deliver({type:"history-details", name:"Fixture", rows:[row(newest,"A",1),row(older,"B",9)]});
  check(get("historySearch").value === "A" && get("historySort").value === "kills",
    "return lost search or sort");
  check(cards().length === 1 && cards()[0].dataset.recentGameId === newest,
    "return replaced the exact filtered match");
  const beforeClear = window.pcrCommands.length;
  key(get("historySearch"), "Escape");
  check(get("historySearch").value === "" && window.pcrCommands.length === beforeClear &&
    cards().length === 2 && cards()[0].dataset.recentGameId === older,
    "Escape in a populated search must clear locally and preserve sort");
  key(get("historySearch"), "Escape");
  check(window.pcrCommands.length === beforeClear + 1 && window.pcrCommands.at(-1) === "back",
    "Escape after clearing search must navigate back");

  document.documentElement.dataset.pcrResult = "pass";
} catch (error) {
  document.documentElement.dataset.pcrResult = "fail";
  document.documentElement.dataset.pcrError = String(error);
}
</script>
"""

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("browser", help="Path to a local Chromium or Edge executable")
    args = parser.parse_args()
    source = PAGE.read_text(encoding="utf-8")
    if source.count("</head>") != 1 or source.count("</body>") != 1:
        raise SystemExit("Unexpected Glass HTML structure")
    with tempfile.TemporaryDirectory() as directory:
        work = Path(directory)
        page = work / "history.html"
        page.write_text(source.replace("</head>", BRIDGE + "</head>")
                        .replace("</body>", PROBE + "</body>"), encoding="utf-8")
        run = subprocess.run(
            [args.browser, "--headless", "--disable-gpu", "--disable-background-networking",
             "--no-first-run", "--user-data-dir=" + str(work / "profile"),
             "--dump-dom", page.as_uri()], capture_output=True, timeout=75, check=True)
        rendered = run.stdout.decode("utf-8", errors="replace")
        root = next((line for line in rendered.splitlines() if "<html " in line), "")
        if 'data-pcr-result="pass"' not in root:
            raise SystemExit("Glass history fixture failed: " + root[:500])
    print("Glass history selection, review, invalidation and keyboard return passed")

if __name__ == "__main__":
    main()
