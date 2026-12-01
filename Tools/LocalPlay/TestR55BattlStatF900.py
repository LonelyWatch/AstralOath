"""Reconcile the dedicated QA listener's stage-one result against every battle event."""
# AstralOath naming I/O boundary
import importlib.util as __names_import
import pathlib as __names_pathlib
import sys as __names_sys
__names_file = (__names_pathlib.Path(__file__).resolve().parent / '../CharacterAssets/NamePaths.py').resolve()
__name_paths = __names_sys.modules.get('astraloath_name_paths')
if __name_paths is None or __names_pathlib.Path(__name_paths.__file__).resolve() != __names_file:
    __names_spec = __names_import.spec_from_file_location('astraloath_name_paths', __names_file)
    __name_paths = __names_import.module_from_spec(__names_spec)
    __names_sys.modules['astraloath_name_paths'] = __name_paths
    __names_spec.loader.exec_module(__name_paths)
__name_paths.install_modules()
import argparse
import json
import urllib.request
import uuid
from datetime import datetime, timezone
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", type=int, choices=(55, 56, 57, 58, 59), default=55)
    version = parser.parse_args().version
    port = {55: 7855, 56: 7866, 57: 7867, 58: 7867, 59: 7868}[version]
    api = f"http://127.0.0.1:{port}"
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
    assert sum(u["kills"] for u in records if u["side"] == 0) == sum(
        u["slot"]["side"] == 1 and not u["isAlive"] for u in snap["units"])
    folder = "battle-result-stat" if version == 55 else f"arena-r{version}"
    output = Path(__file__).resolve().parents[2] / ".artifacts" / folder / "isolated-http.json"
    __name_paths.write_path(output.parent).mkdir(parents=True, exist_ok=True)
    __name_paths.write_path(output).write_text(json.dumps({"utc": datetime.now(timezone.utc).isoformat(), "port": port,
        "outcome": "victory", "commands": commands, "events": len(events), "reconnect": True, "heroes": records},
        indent=2) + "\n", encoding="utf-8")
    print(output)


if __name__ == "__main__":
    main()
