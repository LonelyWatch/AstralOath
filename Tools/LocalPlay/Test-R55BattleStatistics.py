"""Play stage 1 against the R55-only QA listener and reconcile its result against all events."""
import json
import urllib.request
import uuid
from datetime import datetime, timezone
from pathlib import Path


def main():
    api = "http://127.0.0.1:7855"
    http = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    headers = {"Content-Type": "application/json"}

    def request(path, data=None):
        body = json.dumps(data).encode() if data is not None else None
        with http.open(urllib.request.Request(api + path, data=body, headers=headers), timeout=20) as response:
            return json.load(response)

    session = request("/api/arena/sessions", {"displayName": "统计" + uuid.uuid4().hex[:8]})
    headers["Authorization"] = "Bearer " + session["token"]
    heroes = {hero["templateId"]: hero["instanceId"] for hero in request("/api/inventory/heroes")["heroes"]}
    invite = request("/api/arena/tower/stages/1/challenge", {
        "requestId": uuid.uuid4().hex,
        "heroInstanceIds": [heroes["c1001"], "", heroes["c1005"], heroes["c1062"]],
    })
    path = "/api/arena/tower/battles/" + invite["roomId"]
    snap = request(path)["snapshot"]
    commands = 0
    while snap["outcome"] == 0:
        if commands >= 120:
            raise RuntimeError("Fixture did not reach a terminal result.")
        actor = next(u for u in snap["units"] if u["instanceId"] == snap["currentActorId"])
        target = next(u for u in snap["units"] if u["slot"]["side"] == 1 and u["isAlive"])
        snap = request(path + "/commands", {
            "battleId": invite["roomId"], "commandId": uuid.uuid4().hex, "rulesVersion": snap["rulesVersion"],
            "sequence": snap["lastCommandSequence"] + 1, "contentHash": invite["contentHash"],
            "actorId": actor["instanceId"], "skillId": actor["form"]["skillIds"][0], "targetId": target["instanceId"],
        })["snapshot"]
        commands += 1
    entire = request(path + "?after=0")
    events = entire["events"]
    reconnect = request(path + "?after=" + str(snap["lastEventSequence"]))
    assert snap["outcome"] == 1 and commands > 0 and not reconnect["events"]
    assert snap["units"] == reconnect["snapshot"]["units"]
    assert [e["sequence"] for e in events] == list(range(1, snap["lastEventSequence"] + 1))
    records = []
    for unit in snap["units"]:
        source = [e for e in events if e.get("sourceId") == unit["instanceId"]]
        target = [e for e in events if e.get("targetId") == unit["instanceId"]]
        stats = unit["contribution"]
        assert stats["damage"] == sum(e["amount"] for e in source if e["kind"] == 3)
        assert stats["damageTaken"] == sum(e["amount"] for e in target if e["kind"] == 3)
        assert stats["healing"] == sum(e["amount"] for e in source if e["kind"] == 4)
        assert stats["kills"] == sum(e["kind"] == 11 for e in source)
        assert stats["firstTurn"] == next((e["turnNumber"] for e in source if e["kind"] == 1), 0)
        records.append({"hero": unit["definitionId"], "side": unit["slot"]["side"], **stats})
    assert sum(u["kills"] for u in records) == 1
    output = Path(__file__).resolve().parents[2] / ".artifacts/battle-result-stat/isolated-http.json"
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps({"utc": datetime.now(timezone.utc).isoformat(), "port": 7855,
        "outcome": "victory", "commands": commands, "events": len(events), "reconnect": True, "heroes": records},
        indent=2) + "\n", encoding="utf-8")
    print(output)


if __name__ == "__main__":
    main()
