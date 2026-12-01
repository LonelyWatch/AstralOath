"""Exercise the actual shipped GUI launcher against a child that reports selected inputs."""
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
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import time

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("bundle", type=Path, help="Extracted trial directory containing runtime/python")
options = parser.parse_args()
qa = Path(__file__).resolve().parents[2] / ".artifacts/LocalPlay/check"
__name_paths.write_path(qa).mkdir(parents=True, exist_ok=True)
bundle = options.bundle.resolve()
launcher = bundle / "AstralOath-Play.exe"
assert __name_paths.read_path(launcher).exists(), "The double-clickable game launcher is missing"
image = __name_paths.read_path(launcher).read_bytes()
pe = int.from_bytes(image[0x3C:0x40], "little")
assert struct.unpack_from("<H", image, pe+4)[0] == 0x8664
assert struct.unpack_from("<H", image, pe+24+68)[0] == 2, "Expected Windows GUI subsystem"
with tempfile.TemporaryDirectory(prefix="试玩 引号 ", dir=qa) as directory:
    root = Path(directory)
    player_dir = root / "client"
    shutil.copytree(__name_paths.read_path(bundle / "runtime/python"), __name_paths.write_path(player_dir))
    shutil.copy2(__name_paths.read_path(player_dir / "python.exe"), __name_paths.write_path(player_dir / "AstralOath.exe"))
    exe = shutil.copy2(__name_paths.read_path(launcher), __name_paths.write_path(root))
    # Check child CWD independently from the parent's and quote-sensitive argument forwarding.
    probe = root / "收集 输入.py"
    __name_paths.write_path(probe).write_text(
        "import json, os, sys, time\nfrom pathlib import Path\n"
        "Path(sys.argv[1]).write_text(json.dumps([os.getpid(), os.getcwd(), "
        "os.environ.get('ASTRAL_FOUNDATION_URL'), sys.argv[2:]]), encoding='utf-8')\n"
        "time.sleep(0.5)\n", encoding="utf-8")
    args = ["-astral-demo-echo", "-logFile", "中文 路径", "", '嵌入"引号', "with space\\", "& literal"]
    outputs = [root / f"输出 {i}.json" for i in range(2)]
    bad_url = "http://127.0.0.1:1"
    for out in outputs:
        run = subprocess.run([exe, "-I", "-B", probe, out, *args], cwd=qa,
                             env=dict(os.environ, ASTRAL_FOUNDATION_URL=bad_url), timeout=10)
        assert run.returncode == 0
    deadline = time.monotonic() + 8
    while not all(__name_paths.read_path(p).exists() for p in outputs) and time.monotonic() < deadline:
        time.sleep(0.05)
    results = [json.loads(__name_paths.read_path(p).read_text("utf-8")) for p in outputs]
    assert len(set(r[0] for r in results)) == 2, "Each invocation must start its own game process"
    time.sleep(0.7)
    for pid, cwd, url, child_args in results:
        assert Path(cwd) == player_dir and url == "http://localhost:7728" and child_args == args
    print("PASS: x64 GUI; two child processes; correct child URL and CWD; seven argument edge cases")
