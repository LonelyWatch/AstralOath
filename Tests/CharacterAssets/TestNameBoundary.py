import sys
import tempfile
import unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'Tools/CharacterAssets'))
from NamePaths import NamePaths

class NameBoundaryTests(unittest.TestCase):
    def test_preserved_module_identity_allows_valid_new_child(self):
        base=Path(__file__).resolve().parents[2]/'.artifacts/HeroRelease/NextBatch'
        with tempfile.TemporaryDirectory(dir=base) as tmp:
            root=Path(tmp).resolve()
            module='Assets/Game/Modules/CharacterPresentation'
            paths=NamePaths(root, {'PathMoves':[], 'PreservedPaths':[module]})
            valid=root/module/'Res/Characters/C2003/Animations/Camera'
            self.assertEqual(paths.write(valid),valid)
            with self.assertRaises(ValueError):
                paths.write(root/module/'Res/invalid_child.png')
            with self.assertRaises(ValueError):
                paths.write(root/'Assets/Game/Modules/UnapprovedModuleOver20/Res/File.png')

if __name__=='__main__':unittest.main()
