"""Regenerate owned importer/config examples only into a bounded D-drive fixture."""
import hashlib
import importlib.util
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / ".artifacts/naming-audit/GeneratedProof"
PROJECT = OUT / "Project"
OUT.mkdir(parents=True, exist_ok=True)
PROJECT.mkdir(exist_ok=True)
sys.path[:0] = [str(ROOT / "Tools/Arena"), str(ROOT / "Tools/BattleScene"), str(ROOT / "Tools/CharacterAssets")]


def load(name, relative):
    spec = importlib.util.spec_from_file_location(name, ROOT / relative)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


arena = load("proof_arena", "Tools/Arena/ImportArenaArt.py")
paths = arena.__name_paths
inventory = load("proof_inventory", "Tools/Arena/ImportHeroInventoryArt.py")
shield = load("proof_shield", "Tools/BattleScene/ImportBattleShieldAura.py")


def copy_owned(relative):
    actual = Path(paths.read_path(ROOT / relative))
    if not actual.exists():
        actual = ROOT / relative  # non-Assets files await the coordinator's physical move
    target = PROJECT / paths.project_path(relative)
    if not target.resolve().is_relative_to(PROJECT.resolve()):
        raise ValueError("Fixture output escaped the project")
    target.parent.mkdir(parents=True, exist_ok=True)
    if actual.is_dir():
        shutil.copytree(actual, target, dirs_exist_ok=True)
        meta = Path(str(actual) + ".meta")
        if meta.is_file():
            shutil.copyfile(meta, Path(str(target) + ".meta"))
    else:
        shutil.copyfile(actual, target)
    return target


for relative in (
    "Assets/Game/Modules/Home/Res/Textures/Inventory",
    "Assets/Game/Modules/BattleScene/Res/Effects/Shield",
    "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills/sk_c1001_1.png.meta",
    "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1031/Textures/portrait/c1031.png.meta",
    "Tools/CharacterAssets/convert.py",
):
    copy_owned(relative)
paths.configure_project(PROJECT)
arena.REPO = PROJECT
arena.MODULES = PROJECT / "Assets/Game/Modules"
# The inventory imported the same product functions into its own module.
inventory.REPO = PROJECT
inventory.DEST = PROJECT / "Assets/Game/Modules/Home/Res/Textures/Inventory"
inventory.metadata.__globals__["REPO"] = PROJECT
inventory.metadata.__globals__["MODULES"] = PROJECT / "Assets/Game/Modules"
shield.REPO = PROJECT
shield.OUTPUT = PROJECT / "Assets/Game/Modules/BattleScene/Res/Effects/Shield"
for module in (inventory, shield):
    for args in ([], ["--check"]):
        sys.argv = [module.__file__, *args]
        module.main()

changes = []
for file in PROJECT.joinpath("Assets").rglob("*"):
    if not file.is_file():
        continue
    relative = file.relative_to(PROJECT).as_posix()
    original = ROOT / relative
    if original.is_file() and original.read_bytes() != file.read_bytes():
        changes.append({"Path": relative, "BeforeSha256": hashlib.sha256(original.read_bytes()).hexdigest(),
                        "AfterSha256": hashlib.sha256(file.read_bytes()).hexdigest(), "Candidate": str(file)})
unexpected = [row for row in changes if not row["Path"].endswith(("Source.json", "SourceManifest.json"))]
if unexpected:
    raise ValueError("Unexpected asset bytes/GUID differences: " + json.dumps(unexpected))

# The selected server configuration generator runs in its own full path scope.
paths.configure_project(None)
for relative in ("Tools/CharacterAssets/NamePaths.py", "Tools/Config/Generate-EquipmentEnhancement.py",
                 "Tools/Config/EquipEnhance.py", "Config/Equipment/EnhanceRules.json",
                 "Config/NameMap.json", "Config/Tables/equipment_enhancement_profiles.csv",
                 "Config/Tables/equipment_enhancement_rolls.csv", "Config/Tables/equipment_enhancement_materials.csv"):
    copy_owned(relative)
(PROJECT / "Server/Host/Inventory").mkdir(parents=True, exist_ok=True)
generator = PROJECT / paths.project_path("Tools/Config/Generate-EquipmentEnhancement.py")
result = subprocess.run([sys.executable, "-B", str(generator)], cwd=PROJECT, text=True, encoding="utf-8", capture_output=True)
if result.returncode:
    raise ValueError(result.stdout + result.stderr)
generated = PROJECT / "Server/Host/Inventory/EquipmentEnhancementSource.g.cs"
numeric_equal=generated.read_bytes().splitlines()[2:] == (ROOT / "Server/Host/Inventory/EquipmentEnhancementSource.g.cs").read_bytes().splitlines()[2:]
if not numeric_equal:
    raise ValueError("Configuration generated different server numeric source")
report = {"Status": "Passed", "Importers": ["ImportHeroInventoryArt regenerate + --check", "ImportBattleShieldAura regenerate + --check"],
          "ConfigGenerator": result.stdout.strip(), "ServerNumericSourceByteIdentical": numeric_equal,
          "GeneratedMaintenanceComment": generated.read_text(encoding='utf-8').splitlines()[1],
          "GeneratedServerCandidate": str(generated),
          "AssetBytesOrGuidDifferences": 0, "ProvenanceChanges": changes,
          "ProductsWritten": False, "Output": str(PROJECT)}
(OUT / "Result.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps(report, ensure_ascii=False))
