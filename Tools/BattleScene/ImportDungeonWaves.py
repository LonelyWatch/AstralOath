"""Convert the observed dungeon entry, wave guide, boss and CLEAR dependencies."""
from pathlib import Path
import argparse
import hashlib
import json
import re
import sys
import uuid

ROOT=Path(__file__).resolve().parents[2]
sys.path[:0]=[str(ROOT/'Tools'),str(ROOT/'Tools/CharacterAssets')]
from SourceOrigins import SourceOrigins
from NamePaths import read_path,write_path
from ImportHudEffects import collect

OUTPUT=ROOT/'Assets/Game/Modules/BattleScene/Res/DungeonWaves'
ROOTS=('effect/uieff_boss_encounter.cfx','effect/uieff_warning_mark.cfx','effect/uieff_stagefailed.cfx','effect/uieff_stageclear.cfx',
       'img/game_hud_bar_boss.png','img/_game_hud_bar_boss_brd.png','img/_game_hud_bar_boss_brd2.png')
NAMES={'uieff_boss_encounter.spine.json':'BossIntroSpine.json',
       'uieff_boss_encounter.atlas.txt':'BossIntroAtlas.txt',
       'uieff_boss_encounter.png':'BossIntroPage.png',
       'uieff_boss_encounter.cfx.json':'BossIntroFx.json',
       'uieff_warning_mark.cfx.json':'BossWarningFx.json',
       'uieff_stageclear_failed.spine.json':'FailIntroSpine.json',
       'uieff_stageclear_failed.atlas.txt':'FailIntroAtlas.txt',
       'uieff_stageclear_failed.png':'FailIntroPage.png',
       'uieff_stagefailed.cfx.json':'FailIntroFx.json',
       'uieff_stageclear.spine.json':'ClearIntroSpine.json',
       'uieff_stageclear.atlas.txt':'ClearIntroAtlas.txt',
       'uieff_stageclear.png':'ClearIntroPage.png',
       'uieff_stageclear.cfx.json':'ClearIntroFx.json',
       'game_hud_bar_boss.png':'BossHealthBase.png',
       '_game_hud_bar_boss_brd.png':'BossHealthFrame.png',
       '_game_hud_bar_boss_brd2.png':'BossHealthSub.png'}
HUD_ROOTS=('img/cm_hud_top_titlebg.png','img/cm_icon_etcbattle.png','img/_game_hud_bar_charge_end.png')+tuple('img/_game_hud_bar_charge_bg_'+str(n)+'.png' for n in range(2,6))+tuple('img/_game_hud_bar_charge_'+str(i)+'_'+str(n)+'.png' for n in range(2,6) for i in range(1,n))
COUNTERS={'game_hud_minimap_bg.png':'CounterPanel','cm_icon_etcbp_b.png':'CounterWave',
          'cm_icon_etcbag_b.png':'CounterBag','game_hud_skill_eff_bg.png':'SkillBanner'}
ROUTE={'now':'Now','now_lig':'Light','icon_dot':'Dot','icon_battle':'Battle','icon_boss':'Boss',
       'icon_tile_ok_0100':'Start','icon_tile_ok_1111':'Road','icon_tile_ok_1000':'End',
       'icon_tile_yet_1111':'Ahead','icon_tile_yet_1000':'Goal'}
COUNTERS.update({'game_map_'+name+'.png':'Map'+stem for name,stem in ROUTE.items()})
ROOTS+=HUD_ROOTS+tuple('img/'+name for name in COUNTERS)
NAMES.update({name:'Hud/'+stem+'.png' for name,stem in COUNTERS.items()})
ROOTS+=('effect/uieff_encounter_banner.cfx','effect/ui_game_hud_go.cfx')
SHARED_DOT='Particles/pati_03.png'
NAMES.update({'ui_game_hud_go.cfx.json':'RunArrowFx.json',
              'ui_move_guide_arrow.spine.json':'RunArrowSpine.json',
              'ui_move_guide_arrow.atlas.txt':'RunArrowAtlas.txt',
              'ui_move_guide_arrow.png':'RunArrowIntroPage.png',
              'Particles/ui_game_hud_go_pati1.particle.json':'RunArrowParticles.json',
              SHARED_DOT:'Assets/Game/Modules/Arena/Res/Animations/DraftFeedback/Particles/Pati03.png'})
NAMES.update({'uieff_encounter_banner.spine.json':'EntryIntroSpine.json',
              'uieff_encounter_banner.atlas.txt':'EntryIntroAtlas.txt',
              'uieff_encounter_banner.png':'EntryIntroPage.png',
              'uieff_encounter_banner.cfx.json':'EntryIntroFx.json'})
NAMES.update({'cm_hud_top_titlebg.png':'Hud/TopBackdrop.png','cm_icon_etcbattle.png':'Hud/WaveSwords.png','_game_hud_bar_charge_end.png':'Hud/ChargeEnd.png'})
NAMES.update({'_game_hud_bar_charge_bg_'+str(n)+'.png':'Hud/ChargeBase'+str(n)+'.png' for n in range(2,6)})
NAMES.update({'_game_hud_bar_charge_'+str(i)+'_'+str(n)+'.png':'Hud/Charge'+str(i)+'Of'+str(n)+'.png' for n in range(2,6) for i in range(1,n)})
LAYOUTS=('wnd/game_hud_battle_step.csb','wnd/hpbar_boss.csb',
         'wnd/game_hud_minimap.csb','wnd/game_eff_skill.csb')

def sha(data):return hashlib.sha256(data).hexdigest()
def guid(path):return uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/'+path.relative_to(ROOT).as_posix()).hex
def meta(path):
    existing=read_path(Path(str(path)+'.meta'))
    if existing.exists():
        data=existing.read_bytes()
        if path.suffix!='.png':return data.replace(b'DefaultImporter:',b'TextScriptImporter:')
        # Spine pages are already PMA. Straight-alpha edge dilation would add RGB to alpha-zero texels.
        if path.name.endswith('IntroPage.png'):return data.replace(b'  alphaIsTransparency: 1',b'  alphaIsTransparency: 0')
        return data
    if path.suffix=='.png':
        template=read_path(ROOT/'Assets/Game/Modules/BattleScene/Res/Effects/Hud/game_hud_btn_burnc_d.png.meta').read_text(encoding='utf8')
        template=re.sub(r'^guid: .*$', 'guid: '+guid(path),template,flags=re.M)
        template=re.sub(r'^  spriteMode: .*$', '  spriteMode: '+('0' if path.name.endswith('IntroPage.png') else '1'),template,flags=re.M)
        if path.name.endswith('IntroPage.png'):template=re.sub(r'^  alphaIsTransparency: .*$', '  alphaIsTransparency: 0',template,flags=re.M)
        return template.encode('utf8')
    return ('fileFormatVersion: 2\nguid: '+guid(path)+'\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n').encode()

def build(source):
    converted=collect(source,roots=ROOTS,output=OUTPUT,white_pma=True)
    manifest=json.loads(converted.pop('source.json'))
    if set(converted)!=set(NAMES):raise ValueError('The original dependency closure changed; review it before adding files.')
    # Already imported in the draft feedback. Leave both its bytes and GUID under that owner.
    dot=read_path(ROOT/NAMES[SHARED_DOT])
    if not dot.is_file() or dot.read_bytes()!=converted.pop(SHARED_DOT):
        raise ValueError('The shared run guide particle no longer matches its original source.')
    payload={NAMES[name]:content for name,content in converted.items()}
    for row in manifest['files']:
        if row['asset']==SHARED_DOT:row['assetRoot']='Project'
        row['asset']=NAMES[row['asset']]
        row['dependencies']=[NAMES[value] for value in row['dependencies']]
        for page in row.get('pages',[]):page['asset']=NAMES[page['asset']]
    manifest['layouts']=[{'source':'SevenEpicRaw/'+name,'sha256':sha((source/name).read_bytes())} for name in LAYOUTS]
    manifest['reference']={'video':'UserRecording20261210T215549','interval':'12:32.817-12:40',
        'selection':'The red skull and serif BOSS match uieff_boss_encounter; the older boss_encounter sans-serif art is deliberately excluded.',
        'sourceScale':2.24,'bossAnimation':'animation','warningAnimation':'uieff_warning_mark',
        'observedRunSeconds':3.2,'timingBoundary':'Run duration is fitted to the visible inter-wave guide at x1; no battle state or rewards are driven by it.'}
    manifest['reference']['runArrow']={'interval':'12:32.817-12:36.017','source':'effect/ui_game_hud_go.cfx',
        'selection':'The right-facing silver guide moves and glows with blue particles at x1. game_hud_arrow is a tap gesture.',
        'placement':'Right inset 202 and centre offset down 2.5 at 720 design height. Fitted to the 2348x1320 recording.',
        'clock':'The two-second loop repeats in about 100 frames at 60 fps. The fitted 1.2 scale only applies to the guide.'}
    manifest['reference']['clear']={'interval':'13:36-13:40','source':'effect/uieff_stageclear.cfx',
        'startAnimation':'start_clear','loopAnimation':'loop_clear','startSeconds':1.666700005531311,'loopSeconds':3,
        'selection':'The gold diamond, centre star and separate serif CLEAR glyphs match the full reference frame at 13:38.',
        'timingBoundary':'The source loops until its UI owner exits; the project scene holds the loop for a bounded configurable interval before notifying the MVP UI. Neither callback awards resources.'}
    manifest['reference']['failed']={'source':'effect/uieff_stagefailed.cfx',
        'startAnimation':'start','loopAnimation':'loop',
        'selection':'Matching stageclear effect family. Neither Dec 19 clip includes a complete defeat.'}
    payload['Source.json']=(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n').encode('utf8')
    return payload

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source',type=Path,default=None)
    parser.add_argument('--check',action='store_true')
    args=parser.parse_args()
    source=SourceOrigins().resolve('SevenEpicRaw',args.source)
    payload=build(source);changed=[]
    for name,data in payload.items():
        path=OUTPUT/name
        if not read_path(path).is_file() or read_path(path).read_bytes()!=data:
            changed.append(name)
            if not args.check:write_path(path.parent).mkdir(parents=True,exist_ok=True);write_path(path).write_bytes(data)
        target=Path(str(path)+'.meta')
        metadata=meta(path)
        if not read_path(target).exists() or read_path(target).read_bytes()!=metadata:
            changed.append(name+'.meta')
            if not args.check:write_path(target).write_bytes(metadata)
    if args.check and changed:parser.exit(1,'Missing or changed dungeon wave assets: '+', '.join(changed)+'\n')
    print(('Verified' if args.check else 'Imported')+' '+str(len(payload))+' dungeon wave files; existing GUIDs are retained.')

if __name__=='__main__':main()
