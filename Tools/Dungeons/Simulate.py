"""只读副本模拟与 64 关审阅表导出，不连接服务或写文件。"""
import argparse
import bisect
import csv
import hashlib
import itertools
import json
import math
import re
import sys
from fractions import Fraction

from Validate import ROOT, CATALOG, artifact_costs, materials, read_json, source_path, validate


# 参数 catalog 为目录字典，rank 为账号等级，type_id 为可选类别 ID。返回 list[dict]，入门排在正式难度之前。
def available_stages(catalog, rank, type_id=None):
    matches = [s for s in catalog["stages"] if s["unlockRank"] <= rank and (type_id is None or s["typeId"]==type_id)]
    return sorted(matches, key=lambda s: s["difficulty"])


def rank_sources(catalog, root):
    refs = catalog["references"]
    thresholds = read_json(source_path(root, refs["rankExperience"]))["experienceAtRank"]
    sql = source_path(root, refs["rankEnergySeed"]).read_text(encoding="utf-8-sig")
    block = re.search(r"INSERT IGNORE INTO player_rank_level_config.*?VALUES(.*?);", sql, re.S).group(1)
    rows = [tuple(map(int, r)) for r in re.findall(r"\((\d+),\s*(\d+),\s*(\d+)\)", block)]
    if [r[0] for r in rows] != list(range(1,len(thresholds)+1)) or [r[1] for r in rows] != thresholds:
        raise ValueError("Rank JSON and seed thresholds differ")
    return thresholds, [r[2] for r in rows]


def rank_progress(catalog, root=ROOT, days=4, battle_seconds=0):
    """All-win highest-unlocked-XP strategy, immediate unlock; finite battles are sequential."""
    if type(days) is not int or not 1 <= days <= 30 or type(battle_seconds) is not int or not 0 <= battle_seconds <= 86400:
        raise ValueError("days must be 1..30; battle_seconds must be 0..86400")
    thresholds, caps = rank_sources(catalog, root)
    model = catalog["accountModel"]
    refund = Fraction(model["refundNumerator"], model["refundDenominator"])
    day_seconds, recover_seconds = model["daySeconds"], model["recoverSeconds"]
    t, xp, energy = 0, model["initialExperience"], model["initialEnergy"]
    rank = bisect.bisect_right(thresholds, xp)
    anchor = None
    natural = refunds = spent = started = completed = 0
    finish, pending_xp = None, 0
    checkpoints = [day_seconds*d for d in range(1,days+1)]
    gates = {s["unlockRank"] for s in catalog["stages"]}
    snapshots, reached, tier_runs = [], {1:0}, {str(u):0 for u in sorted(gates)}

    def cap():
        return caps[rank-1]

    def align():
        nonlocal anchor
        if energy >= cap():
            anchor = None
        elif anchor is None:
            anchor = t

    def recover(now):
        nonlocal energy, anchor, natural
        if energy >= cap():
            anchor = None
        elif anchor is not None:
            gain = min(cap()-energy, (now-anchor)//recover_seconds)
            energy += gain
            natural += gain
            anchor = None if energy >= cap() else anchor+gain*recover_seconds

    def award(value):
        nonlocal xp, rank, energy, refunds, completed
        xp += value
        next_rank = bisect.bisect_right(thresholds, xp)
        for level in range(rank+1,next_rank+1):
            credit = math.ceil(caps[level-1]*refund)
            energy += credit
            refunds += credit
            reached.setdefault(level,t)
        rank = next_rank
        completed += 1
        align()

    def selected_stage():
        return max(available_stages(catalog, rank), key=lambda s: s["accountExperience"], default=None)

    def start(stage):
        nonlocal energy, spent, started, finish, pending_xp
        if energy < stage["energyCost"]:
            raise ValueError("A battle cannot spend unavailable energy")
        energy -= stage["energyCost"]
        spent += stage["energyCost"]
        started += 1
        tier_runs[str(stage["unlockRank"])] += 1
        pending_xp = stage["accountExperience"]
        align()
        if battle_seconds==0:
            award(pending_xp)
        else:
            finish = t+battle_seconds

    while checkpoints:
        if finish==t:
            finish=None
            award(pending_xp)
        if battle_seconds==0:
            stage = selected_stage()
            while stage is not None and energy >= stage["energyCost"]:
                start(stage)
                stage = selected_stage()
        if t==checkpoints[0]:
            snapshots.append({"day":t//day_seconds,"seconds":t,"rank":rank,"totalXp":xp,
                              "energyCarry":energy,"naturalCap":cap(),"naturalReceived":natural,
                              "nominalNaturalPotential":t//recover_seconds,"rankRefundReceived":refunds,
                              "runsCompleted":completed,"runsStarted":started,"energySpent":spent,
                              "battleHours":completed*battle_seconds/3600,"battleInProgress":finish is not None,
                              "runsByUnlockTier":dict(tier_runs)})
            checkpoints.pop(0)
            if not checkpoints:
                break
        stage = selected_stage()
        if finish is None and stage is not None and energy >= stage["energyCost"]:
            start(stage)
            continue
        event = checkpoints[0]
        if finish is not None:
            event = finish
        elif stage is not None and stage["energyCost"] <= cap():
            event = (anchor if anchor is not None else t) + (stage["energyCost"] - energy) * recover_seconds
        event = min(event,checkpoints[0])
        if event <= t:
            raise ValueError("Recovery schedule failed to advance")
        recover(event)
        t=event
    if any(model["initialEnergy"]+s["naturalReceived"]+s["rankRefundReceived"]-s["energySpent"] != s["energyCarry"] for s in snapshots):
        raise ValueError("Energy ledger does not close")
    return {"daySeconds":day_seconds,"battleSeconds":battle_seconds,"refundFraction":str(refund),
            "strategy":"Highest unlocked account-XP difficulty immediately; all wins; no arena, quests or purchases",
            "zeroTimeIsUpperBound":battle_seconds==0,"snapshots":snapshots,
            "rankReachedSeconds":{str(k):v for k,v in reached.items() if k in gates}}


def enhancement_budget(catalog, root=ROOT):
    """One equipment and one accessory, already-owned 85 epic, no random success bonus."""
    source_materials = materials(catalog,root)
    profiles_path = source_path(root,catalog["references"]["enhancementProfiles"])
    with profiles_path.open(encoding="utf-8-sig",newline="") as handle:
        profiles=list(csv.DictReader(handle))
    targets=[]
    def highest(type_id):
        return max((s for s in catalog["stages"] if s["typeId"] == type_id), key=lambda s: s["difficulty"])

    budget = catalog["accountModel"]["daySeconds"] // catalog["accountModel"]["recoverSeconds"]
    for family,slot in [("equipment","weapon"),("accessory","ring")]:
        profile=next(p for p in profiles if int(p["itemLevel"])==85 and p["grade"]=="epic" and p["slot"]==slot and int(p["enhance"])==15)
        required=int(profile["xpThreshold"])
        stage=highest(family+"_stone")
        rewards=stage["fixedRewards"]
        xp_per_run=sum(r["quantity"]*source_materials[r["id"]]["experience"] for r in rewards)
        runs=math.ceil(required/xp_per_run)
        amounts=[r["quantity"]*runs for r in rewards]
        choices=[]
        bounds = [min(q, math.ceil(required / source_materials[r["id"]]["experience"])) for q, r in zip(amounts, rewards)]
        for counts in itertools.product(*(range(q+1) for q in bounds)):
            xp=sum(q*source_materials[r["id"]]["experience"] for q,r in zip(counts,rewards))
            gold=sum(q*source_materials[r["id"]]["goldPerUnit"] for q,r in zip(counts,rewards))
            if xp >= required:
                choices.append((gold,xp,sum(counts),counts))
        gold,fed,_,counts=min(choices)
        targets.append({"family":family,"slot":slot,"requiredExperience":required,"fedExperience":fed,
                        "goldConsumed":gold,"runs":runs,"energy":runs*stage["energyCost"],
                        "fedMaterials":[{"id":r["id"],"quantity":q} for r,q in zip(rewards,counts) if q],
                        "unfedStoneExperience":runs*xp_per_run-fed,"returnedPowder":(fed-required)//100})
    target_stone_energy=sum(t["energy"] for t in targets)
    remaining=budget
    stone_runs=0
    for target in targets:
        cost=highest(target["family"]+"_stone")["energyCost"]
        target["affordableRuns"]=min(target["runs"], remaining//cost)
        target["affordableEnergy"]=target["affordableRuns"]*cost
        remaining-=target["affordableEnergy"]
        stone_runs+=target["affordableRuns"]
    gold_stage=highest("gold")
    gold_runs=remaining//gold_stage["energyCost"]
    produced=gold_runs*sum(r["quantity"] for r in gold_stage["fixedRewards"] if r["id"]=="gold")
    remaining-=gold_runs*gold_stage["energyCost"]
    consumed=sum(t["goldConsumed"] for t in targets)
    return {"basis":"Already-owned 85 epic pair; one equipment, one accessory; fixed rewards; no enhancement bonus",
            "energy":budget-remaining,"energyBudget":budget,"energyCarry":remaining,
            "targetStoneEnergy":target_stone_energy,"stoneRuns":stone_runs,"targetStoneRuns":sum(t["runs"] for t in targets),
            "goldRuns":gold_runs,"goldProduced":produced,"goldConsumed":consumed,
            "goldShortfall":max(0,consumed-produced),"sufficient":produced>=consumed and target_stone_energy<=budget,
            "requiredExperience":[t["requiredExperience"] for t in targets],"fedExperience":[t["fedExperience"] for t in targets],
            "unfedStoneExperience":sum(t["unfedStoneExperience"] for t in targets),
            "returnedPowder":sum(t["returnedPowder"] for t in targets),"targets":targets}


# catalog 为当前目录，root 为仓库根路径。返回 dict，逐档核算同难度石头和金币本，单独列出未喂入和溢出经验。
def artifact_budget(catalog, root=ROOT):
    xp, levels, price = artifact_costs(root)
    gold = {s["difficulty"]: s for s in catalog["stages"] if s["typeId"] == "gold"}
    stages = sorted((s for s in catalog["stages"] if s["typeId"] == "artifact_stone"), key=lambda s: s["difficulty"])
    model = catalog["accountModel"]
    budget = model["daySeconds"] // model["recoverSeconds"]
    rows = []
    for stage in stages:
        coins = gold[stage["difficulty"]]
        per_gold = sum(r["quantity"] for r in coins["fixedRewards"] if r["id"] == "gold")
        rewards = stage["fixedRewards"]
        per_run = sum(xp[r["id"]] * r["quantity"] for r in rewards)
        targets = []
        for level in (15, 30):
            required = levels[level]
            runs = math.ceil(required / per_run)
            # 最少场次下选择够用且经验浪费最少的整颗材料。强化金币按喂入值计费，上限外经验不返还。
            bounds = [min(r["quantity"] * runs, math.ceil(required / xp[r["id"]])) for r in rewards]
            choices = ((sum(q * xp[r["id"]] for q, r in zip(counts, rewards)), sum(counts), counts)
                       for counts in itertools.product(*(range(n + 1) for n in bounds)))
            fed, _, counts = min(option for option in choices if option[0] >= required)
            cost = fed * price
            coin_runs = math.ceil(cost / per_gold)
            energy = runs * stage["energyCost"] + coin_runs * coins["energyCost"]
            targets.append({"level": level, "requiredExperience": required, "fedExperience": fed,
                            "fedMaterials": [{"id": r["id"], "quantity": n} for r, n in zip(rewards, counts) if n],
                            "unfedStoneExperience": per_run * runs - fed, "wastedExperience": fed - required,
                            "stoneRuns": runs, "goldConsumed": cost, "goldRuns": coin_runs,
                            "energy": energy, "withinDailyBudget": energy <= budget})
        rows.append({"id": stage["id"], "difficulty": stage["difficulty"], "xpPerRun": per_run,
                     "stoneEnergyPerRun": stage["energyCost"], "goldPerRun": per_gold,
                     "goldEnergyPerRun": coins["energyCost"], "targets": targets})
    return {"basis": "From +0 with no materials or gold. +30 assumes five limit breaks. No bonus or rank refunds.",
            "energyBudget": budget, "goldPerExperience": price, "charmExperience": xp, "stages": rows}


# 参数 catalog 为配置目录字典。按客户端展示顺序逐行返回 dict，供 CSV 和 JSON 审阅。
def stage_rows(catalog):
    names={t["id"]:t["displayName"] for t in catalog["types"]}
    labels={"gold":"金币","reforge_crystal":"星辉熔晶","ma_est2e":"下级装备强化石","ma_est4e":"上级装备强化石","ma_est6e":"传说装备强化石",
            "ma_est2j":"下级饰品强化石","ma_est4j":"上级饰品强化石","ma_est6j":"传说饰品强化石",
            "lesserCharm":"下级神器强化石","greaterCharm":"上级神器强化石","epicCharm":"传说神器强化石",
            "ma_m8011":"初始企鹅","ma_m8021":"老练企鹅","ma_m8031":"传说企鹅",
            "ma_elemental_1":"下级精灵之花","ma_elemental_2":"上级精灵之花","ma_elemental_3":"最上级精灵之花"}
    tables={t["id"]:t for t in catalog["equipmentDropTables"]}
    type_order = {t["id"]: index for index, t in enumerate(catalog["types"])}
    for stage in sorted(catalog["stages"], key=lambda row: (type_order[row["typeId"]], row["difficulty"])):
        reward="；".join(labels[r["id"]]+"×"+str(r["quantity"]) for r in stage["fixedRewards"])
        for bonus in stage.get("chanceRewards", []):
            reward = f'{bonus["probabilityBp"] / 100:g}%概率获得{labels[bonus["id"]]}×{bonus["quantity"]}'
        table=stage["equipmentDropTableId"]
        if table:
            levels=sorted({r["itemLevel"] for r in tables[table]["rows"]})
            items = "2–3件装备，至少1件速度套" if stage["typeId"] == "equipment" else "1件饰品"
            reward=items+'；等级'+"/".join(map(str,levels))+f'；等级×品质概率见{table}'+("；"+reward if reward else "")
        yield {"关卡ID":stage["id"],"副本类型":names[stage["typeId"]],"难度档位":stage["displayName"],
               "解锁账号等级":stage["unlockRank"],"体力":stage["energyCost"],"账号经验":stage["accountExperience"],
               "该类型实际奖励":reward,"开放规则":"当日解锁，低难度持续可选"}


# 无参数，按命令行选项推算副本经验、金币及材料消耗。返回 int，成功时为 0。
def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mode",choices=["summary","rank","budget","artifact","stages"],default="summary")
    parser.add_argument("--format",choices=["json","csv"],default="json")
    parser.add_argument("--days",type=int,default=4)
    parser.add_argument("--battle-seconds",type=int,default=0)
    args=parser.parse_args()
    if not 1 <= args.days <= 30 or not 0 <= args.battle_seconds <= 86400:
        parser.error("--days must be 1..30; --battle-seconds must be 0..86400")
    catalog=read_json(CATALOG)
    errors=validate(catalog)
    if errors:
        print(json.dumps({"valid":False,"errors":errors},ensure_ascii=False,indent=2))
        return 1
    if args.format=="csv":
        if args.mode!="stages":
            parser.error("CSV output requires --mode stages")
        rows=list(stage_rows(catalog))
        writer=csv.DictWriter(sys.stdout,fieldnames=list(rows[0]),lineterminator="\n")
        writer.writeheader(); writer.writerows(rows)
        return 0
    result={}
    if args.mode in ["summary","rank"]:
        result["rank"]=rank_progress(catalog,days=args.days,battle_seconds=args.battle_seconds)
    if args.mode in ["summary","budget"]:
        result["enhancementBudget"]=enhancement_budget(catalog)
    if args.mode in ["summary","artifact"]:
        result["artifactBudget"]=artifact_budget(catalog)
    if args.mode=="stages":
        result["stages"]=list(stage_rows(catalog))
    result.update(catalogSha256=hashlib.sha256(CATALOG.read_bytes()).hexdigest(),serverIntegrated=False,battleIntegrated=False)
    print(json.dumps(result,ensure_ascii=False,indent=2))
    return 0


if __name__=="__main__":
    sys.exit(main())
