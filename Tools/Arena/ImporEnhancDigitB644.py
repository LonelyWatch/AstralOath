"""Record original numeral sources for the baked Common TMP font."""
import argparse
import hashlib
import json
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
import sys
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins
FONTS = ROOT / 'Assets/Game/Common/Res/Fonts'


def describe(token):
    SOURCE = SourceOrigins(project=ROOT).resolve('SevenEpicRaw/img')
    filename = f'itxt_num{token}_b.png'
    bytes_ = (SOURCE / filename).read_bytes()
    return {
        'glyph': '+' if token == 'plus' else token,
        'source': f'img/{filename}',
        'sha256': hashlib.sha256(bytes_).hexdigest(),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    manifest = {
        'font': 'WhiteDigits.asset',
        'reference': 'Enhancement numeral source: unit_item_upgrade.csb n_up/n_num',
        'generator': 'AstralOath.Editor.ArenaUiBuilder.GenerateNumberLabels',
        'records': [describe(token) for token in [*map(str, range(10)), 'plus']],
    }
    target = FONTS / 'EnhancementSource.json'
    if args.check:
        if json.loads(target.read_text(encoding='utf-8')) != manifest:
            raise ValueError('Enhancement numeral source manifest has drifted.')
    else:
        target.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(f"Verified {len(manifest['records'])} read-only source glyphs for WhiteDigits.asset.")


if __name__ == '__main__':
    main()
