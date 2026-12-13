"""Create the reviewed two-wave project compositions, preserving every economy field."""
import hashlib
import json
from pathlib import Path
from EnemyConfig import validate_enemies

ROOT=Path(__file__).resolve().parents[2]
ROSTERS={
 'equipment':('skeleton_f_e',['skeleton_f_e','skeleton_w_n','skeleton_f_e']),
 'accessory':('undeadcd_i_e',['skeleton_i_e','undeadcd_i_e','skeleton_i_e']),
 'equipment_stone':('spirit_d_b_mon1',['skeleton_d_n_mon1','undeadcd_d_n_mon1','undeadcd_d_n_mon1']),
 'accessory_stone':('skeleton_i_e',['skeleton_i_e','skeleton_w_n','skeleton_i_e']),
 'gold':('skeleton_w_n',['skeleton_w_n','skeleton_f_e','undeadcd_w_n']),
 'penguin':('undeadcd_d_n_mon1',['skeleton_d_n_mon1','undeadcd_d_n_mon1','skeleton_d_n_mon1']),
 'spirit_flower':('undeadcd_w_n',['skeleton_w_n','undeadcd_w_n','skeleton_w_n'])}

def main():
    source=ROOT/'Config/Dungeons/Catalog.json';enemy_path=source.with_name('Enemies.json')
    before=json.loads(source.read_text(encoding='utf-8'));catalog=json.loads(json.dumps(before))
    previous=json.loads(enemy_path.read_text(encoding='utf-8'));templates=previous['templates']
    monsters=json.loads((ROOT/'Config/Monsters/Catalog.json').read_text(encoding='utf-8'))
    definitions=[dict(id=r['id'],definitionId=r['id'],nameKey=r['nameKey'],formId=r['formId'],presentationId=r['presentationId'],
        element=r['element'].capitalize(),skillIds=r['skillIds']) for r in monsters['definitions']]
    # Budgets belong to the table. Reauthoring a roster must never collapse per-stage tuning.
    existing={f['id']:f for f in previous['formations']}
    formations=[]
    for stage in catalog['stages']:
        stage['enemyRef']=stage['id'];boss,guards=ROSTERS[stage['typeId']];tier=stage['difficulty']
        refs={(w['id'],u['slot']):u['templateRef'] for w in existing.get(stage['id'],{}).get('waves',[])
              for u in w['units']}
        formations.append(dict(id=stage['id'],waves=[
            dict(id='guards',isBoss=False,units=[dict(slot=i,definitionRef=mid,templateRef=refs.get(('guards',i),f'tier_{tier}_normal')) for i,mid in enumerate(guards,1)]),
            dict(id='boss',isBoss=True,units=[dict(slot=1,definitionRef=boss,templateRef=refs.get(('boss',1),f'tier_{tier}_boss'))])]))
    result=dict(schema=2,provenance=dict(
        balance=previous['provenance']['balance'],
        presentation='Original dark altar and selected skeleton/candle models, skins, skills and dependencies. Other Spirit candidate art is not playable.',
        waveReference='Supplied 2026-12-10 21-55-49 video, 12:00-13:30: three guards followed by a single dark boss. Other seven-type compositions are project-authored.',
        summoning='Dark candle requires a defeated active ally slot; the dark Spirit and ice/wind candles may use vacant slots. No wave grants intermediate rewards.'),
        monsterCatalog='Monsters/Catalog.json',definitions=definitions,templates=templates,formations=formations)
    errors=validate_enemies(result,monster_catalog=monsters)
    if errors:raise ValueError('; '.join(errors))
    stripped_before=json.loads(json.dumps(before));stripped_after=json.loads(json.dumps(catalog))
    for old,new in zip(stripped_before['stages'],stripped_after['stages']):old.pop('enemyRef');new.pop('enemyRef')
    if stripped_before!=stripped_after:raise ValueError('Dungeon economy changed outside enemyRef.')
    if previous['templates']!=result['templates']:raise ValueError('Enemy numerical budgets changed.')
    for path,data in [(source,catalog),(enemy_path,result)]:path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8',newline='\n')
    receipt=dict(stages=len(formations),waves=sum(len(f['waves']) for f in formations),definitions=len(definitions),
        distinctBosses=len({ROSTERS[k][0] for k in ROSTERS}),preservedTemplates=len(templates),economyExceptEnemyRefUnchanged=True,
        catalogSha256=hashlib.sha256(source.read_bytes()).hexdigest(),enemiesSha256=hashlib.sha256(enemy_path.read_bytes()).hexdigest())
    output=ROOT/'.artifacts/DungeonRedo/EnemyAuthor.json';output.parent.mkdir(parents=True,exist_ok=True)
    output.write_text(json.dumps(receipt,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(receipt))

if __name__=='__main__':main()
