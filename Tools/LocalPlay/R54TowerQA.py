"""Set up local, account-scoped arena acceptance fixtures through the actual battle API."""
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
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import urllib.request
import uuid

repo = Path(__file__).resolve().parents[2]
mode = sys.argv[1]
version = next((int(arg) for arg in sys.argv[2:] if arg in ("54","55","56","57","58","59")), 54)
name = {"win":"TowerQAWin", "loss":"TowerQALoss", "opening-loss":"TowerQAOpeningLoss"}[mode] + str(version)
origin = "http://127.0.0.1:" + str({54: 7853, 55: 7855, 56: 7866, 57: 7867, 58: 7867, 59: 7868}[version])
check_opening = "--opening" in sys.argv
player = os.environ["ASTRAL_TOWER_QA_PLAYER_ID"]
assert re.fullmatch("[0-9a-f]{32}", player)
api = urllib.request.build_opener(urllib.request.ProxyHandler({}))
tower = "/api/arena/tower"

def sql(statement):
    command = [str(repo/".tools/mysql/mysql-8.4.13-winx64/bin/mysql.exe"),
               "--defaults-file="+str(repo/".artifacts/mysql/admin.cnf"), "--protocol=tcp",
               "--host=127.0.0.1", "--port=3307", "--database=astraloath_r53_manual_20261129",
               "--batch", "--raw", "--skip-column-names", "-e", statement]
    return subprocess.check_output(command,text=True).strip()

def request(path, data=None, method=None):
    headers={"Authorization":"Bearer "+os.environ["ASTRAL_TOWER_QA_TOKEN"],"Content-Type":"application/json"}
    form=None if data is None else json.dumps(data).encode()
    with api.open(urllib.request.Request(origin+path,data=form,headers=headers,method=method),timeout=15) as response:
        return json.load(response)

def reset_flags():
    sql(f"UPDATE arena_tower_player SET flags=5,flag_clock=UTC_TIMESTAMP(6) WHERE player_id='{player}'")

def growth(level, stars):
    sql(f"UPDATE inventory_hero SET level={int(level)},stars={stars} WHERE player_id='{player}' AND template_id IN('c1001','c1005','c1062')")

assert sql(f"SELECT display_name FROM arena_player WHERE id='{player}'")==name
inventory=request("/api/inventory/heroes")["heroes"]
by_hero={v["templateId"]:v["instanceId"] for v in inventory}
slots=[by_hero["c1001"],"",by_hero["c1005"],by_hero["c1062"]]
hero_for_slot={1:"c1001",3:"c1005",4:"c1062"}

def status(snapshot):
    return [{"slot":u["slot"]["position"], "hero":hero_for_slot[u["slot"]["position"]],
             "alive":u["isAlive"], "hp":u["currentHealth"] if "currentHealth" in u else u["currentHp"]}
            for u in snapshot["units"] if u["slot"]["side"]==0]

def fight(stage, inspect=False):
    reset_flags()
    ticket=request(f"{tower}/stages/{stage}/challenge",{"requestId":uuid.uuid4().hex,"heroInstanceIds":slots})
    path=tower+"/battles/"+ticket["roomId"]
    battle=request(path)
    snap=battle["snapshot"]
    report={"stage":stage,"initial":status(snap),"initialOutcome":snap["outcome"]}
    if check_opening and inspect:
        opening=battle.get("openingSnapshot")
        if opening is None:
            raise RuntimeError("Missing R54 action-start snapshot for this battle.")
        report["opening"]=status(opening)
        assert opening["outcome"]==0 and all(u["alive"] for u in report["opening"])
    count=0
    while snap["outcome"]==0 and count<220:
        actor=next(u for u in snap["units"] if u["instanceId"]==snap["currentActorId"])
        target=next(u for u in snap["units"] if u["slot"]["side"]==1 and u["isAlive"])
        command={"battleId":ticket["roomId"],"rulesVersion":snap["rulesVersion"],"sequence":snap["lastCommandSequence"]+1,
                 "commandId":uuid.uuid4().hex,"actorId":actor["instanceId"],"skillId":actor["form"]["skillIds"][0],
                 "targetId":target["instanceId"],"contentHash":ticket["contentHash"]}
        snap=request(path+"/commands",command)["snapshot"]
        count+=1
    return dict(report,commands=count,outcome=snap["outcome"])

request(tower+"/squads/1",{"number":1,"name":"TowerQA","heroInstanceIds":slots},"PUT")
request(tower+"/squads/selected/1",{},"PUT")
current=request(tower)["currentStage"]
stage=1 if mode=="win" else 32
if version >= 56 and mode == "loss":
    stage = 33
if current>stage:
    raise RuntimeError("This fixture already cleared its target. Keep its history and use a new guest for a fresh run.")
if current<stage:
    try:
        growth(60,"6")
        for target_stage in range(current,stage):
            assert fight(target_stage)["outcome"]==1
    finally:
        growth(1,"IF(template_id='c1001',3,4)")
if mode=="loss":
    growth(38 if version >= 56 else 50,"5")
else:
    growth(1,"IF(template_id='c1001',3,4)")
tests=[]
if mode!="win":
    for _ in range(4 if mode=="loss" else 2):
        test=fight(stage,True)
        tests.append(test)
        assert test["outcome"]==2, test
        if mode=="loss":
            # Fixed defenses may kill a frontliner during their opening; the normal-loss case requires a playable turn.
            survivors = [v["alive"] for v in test["initial"]]
            assert (any(survivors) if version >= 56 else all(survivors)) and test["commands"]>0, test
        else:
            assert test["commands"]==0 and test["initialOutcome"]==2
reset_flags()
report={"account":name,"selectedSlots":[1,3,4],"target":stage,"currentStage":request(tower)["currentStage"],"probes":tests}
dest=repo/f".artifacts/arena-r{version}"/("qa-"+mode+".json")
__name_paths.write_path(dest).write_text(json.dumps(report,indent=2),encoding="utf-8")
print(name, "stage", stage, "commands",[v["commands"] for v in tests])
