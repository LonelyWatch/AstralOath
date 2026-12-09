"""Import the one original alpha banner required by the reusable reward notice."""
from pathlib import Path
import argparse
import hashlib
import json
import re
import sys
import uuid

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins
DEST=ROOT/'Assets/Game/Common/Res/RewardNotice'


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--check',action='store_true');args=parser.parse_args()
    sys.path.insert(0,str(ROOT/'Tools/Arena'))
    from ImportArenaArt import texture_importer,UNCOMPRESSED_UI
    source=SourceOrigins(project=ROOT).resolve('SevenEpicRaw/img/renew_popup_bg_2_alpha.png')
    dest=DEST/'RewardBanner.png';content=source.read_bytes()
    if args.check:
        assert dest.read_bytes()==content
        assert 'spriteBorder: {x: 0, y: 30, z: 0, w: 30}' in Path(str(dest)+'.meta').read_text()
    else:
        DEST.mkdir(parents=True,exist_ok=True);dest.write_bytes(content)
        meta=Path(str(dest)+'.meta')
        if not meta.exists():
            UNCOMPRESSED_UI.add(dest.stem)
            importer=texture_importer(dest,sprite=True)
            importer=re.sub(r'(?m)^  spriteBorder: .*','  spriteBorder: {x: 0, y: 30, z: 0, w: 30}',importer)
            meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\n'+importer,encoding='utf8')
    manifest={'source':'img/renew_popup_bg_2_alpha.png','sourceSha256':hashlib.sha256(content).hexdigest(),
              'layout':'wnd/friend_calculate.csb','capInsets':[0,30,256,350],'border':[0,30,0,30]}
    data=(json.dumps(manifest,indent=2)+'\n').encode();path=DEST/'SourceManifest.json'
    if args.check:assert path.read_bytes()==data
    else:path.write_bytes(data)
    print('Reward notice: one original alpha banner, original 0/30/0/30 slice, no unrelated source import.')


if __name__=='__main__':main()
