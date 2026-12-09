"""Import the one missing cleanup icon; the external source remains read only."""
from pathlib import Path
import argparse
import hashlib
import re
import uuid

ROOT = Path(__file__).resolve().parents[2]
import sys
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins
SOURCE_ID = 'SevenEpicRaw/img/icon_menu_extract.png'
OUTPUT = ROOT / 'Assets/Game/Modules/Home/Res/Textures/Inventory/Bag/IconMenuExtract.png'
TEMPLATE = ROOT / 'Assets/Game/Modules/Home/Res/Textures/Inventory/Bag/CmIconEtcbin.png.meta'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    options = parser.parse_args()
    SOURCE = SourceOrigins(project=ROOT).resolve(SOURCE_ID)
    data = SOURCE.read_bytes()
    if options.check:
        if not OUTPUT.is_file() or OUTPUT.read_bytes() != data:
            raise RuntimeError('Cleanup icon differs from its exact source bytes.')
    elif OUTPUT.exists():
        if OUTPUT.read_bytes() != data:
            raise RuntimeError('Refuse to overwrite an existing different icon.')
    else:
        OUTPUT.write_bytes(data)
    meta = OUTPUT.with_suffix('.png.meta')
    if not meta.exists():
        if options.check:
            raise RuntimeError('Missing cleanup icon metadata.')
        text = TEMPLATE.read_text(encoding='utf-8-sig')
        text, count = re.subn(r'(?m)^guid: [a-f0-9]{32}$', 'guid: ' + uuid.uuid4().hex, text)
        if count != 1:
            raise RuntimeError('Invalid metadata template.')
        meta.write_text(text, encoding='utf-8')
    if len(re.findall(r'(?m)^guid: [a-f0-9]{32}$', meta.read_text(encoding='utf-8-sig'))) != 1:
        raise RuntimeError('Invalid existing metadata; no GUID regeneration is allowed.')
    print('Source img/icon_menu_extract.png SHA256=' + hashlib.sha256(data).hexdigest())


if __name__ == '__main__':
    main()
