"""使用本机构建的生成器验收选源、收益阈值、路径约束和逐字节还原。"""
import json
import random
import struct
import subprocess
import sys
import tempfile
from pathlib import Path


# 解码输出并复核全部命令。patch 为 bytes 补丁，source 为 bytes 原文件，返回 bytes 新内容。
def decode(patch, source):
    magic, before, after, count = struct.unpack_from("<4siii", patch)
    assert magic == b"ABD1" and before == len(source) and 1 <= count <= 131072
    index = 16
    data = bytearray()
    for _ in range(count):
        length, = struct.unpack_from("<i", patch, index)
        index += 4
        assert length != 0
        if length > 0:
            offset, = struct.unpack_from("<i", patch, index)
            index += 4
            assert 0 <= offset <= len(source) - length
            data += source[offset:offset + length]
        else:
            data += patch[index:index - length]
            index -= length
    assert len(data) == after and index == len(patch)
    return bytes(data)


# 以合成数据测试生成器。dotnet 和 dll 为 str 运行时及程序集路径，root 为 Path 临时目录。无返回值。
def check(dotnet, dll, root):
    data = random.Random(1652).randbytes(2 ** 20)
    target = b"header" + data[64000:900000] + b"new" + data[:64000] + data[900015:] + b"end"
    contents = [b"." * len(data), data, target, data[:1047], data[:1048], bytes(len(target))]
    files = [root / (str(i) * 32 + ".bundle") for i in range(len(contents))]
    for name, raw in zip(files, contents):
        name.write_bytes(raw)
    pairs = root / "Pairs.json"
    out = root / "Output"
    pairs.write_text(json.dumps([dict(source=str(files[s]), target=str(files[t]))
                                 for s, t in ((0, 2), (1, 2), (1, 3), (1, 4), (1, 5))]))
    cmd = [dotnet, dll, str(pairs), str(out)]
    subprocess.run(cmd, check=True)
    names = {f"Delta_{files[1].stem}_{files[t].stem}.bytes" for t in (2, 4)}
    assert {p.name for p in out.iterdir()} == names
    for t in (2, 4):
        patch = (out / f"Delta_{files[1].stem}_{files[t].stem}.bytes").read_bytes()
        assert len(patch) <= 1024
        assert decode(patch, data) == contents[t]
    # 恰好节省 5% 仍跳过；多节省一个字节就能保留。
    cutoff = [root / (str(i) * 32 + ".bundle") for i in (6, 7)]
    assert data[1052] and data[1053]
    for i, path in enumerate(cutoff, start=1052):
        path.write_bytes(data[:i] + bytes(20480 - i))
    pairs.write_text(json.dumps([dict(source=str(files[1]), target=str(t)) for t in cutoff]))
    edge = root / "Edge"
    subprocess.run(cmd[:-1] + [str(edge)], check=True)
    assert [p.name for p in edge.iterdir()] == [f"Delta_{files[1].stem}_{cutoff[1].stem}.bytes"]

    # 大量短命中不能用尽命令预算，迫使末尾的连续公共区整段写入。
    a, b = [root / (str(i) * 32 + ".bundle") for i in (8, 9)]
    fragmented = random.Random(88).randbytes(24 * 1024 * 1024)
    edited = bytearray(fragmented)
    edited[95:12 * 1024 * 1024:96] = bytes(x ^ 255 for x in edited[95:12 * 1024 * 1024:96])
    a.write_bytes(fragmented)
    b.write_bytes(edited)
    pairs.write_text(json.dumps([dict(source=str(a), target=str(b))]))
    run = root / "Fragmented"
    subprocess.run(cmd[:-1] + [str(run)], check=True)
    patch = (run / f"Delta_{a.stem}_{b.stem}.bytes").read_bytes()
    assert len(patch) < 12 * 1024 * 1024
    assert decode(patch, fragmented) == edited

    invalid = root / ("F" * 32 + ".bundle")
    invalid.write_bytes(data)
    for i, source in enumerate([str(invalid), files[1].name]):
        pairs.write_text(json.dumps([dict(source=source, target=str(files[2]))]))
        error = subprocess.run(cmd[:-1] + [str(root / f"Invalid{i}")], cwd=root, capture_output=True)
        assert error.returncode != 0
    # 大旧包可切出小目标，目标上限和旧包上限各自独立。
    maximum = 320 * 1024 * 1024
    with a.open("wb") as source:
        source.seek(maximum - len(data))
        source.write(data)
    pairs.write_text(json.dumps([dict(source=str(a), target=str(files[1]))]))
    large = root / "Large"
    subprocess.run(cmd[:-1] + [str(large)], check=True)
    patch = (large / f"Delta_{a.stem}_{files[1].stem}.bytes").read_bytes()
    assert struct.unpack("<4siiiii", patch) == (b"ABD1", maximum, len(data), 1, len(data), maximum - len(data))
    with a.open("wb") as source:
        source.truncate(maximum + 1)
    for i, (x, y) in enumerate(((a, b), (b, a))):
        pairs.write_text(json.dumps([dict(source=str(x), target=str(y))]))
        error = subprocess.run(cmd[:-1] + [str(root / f"Oversize{i}")], capture_output=True)
        assert error.returncode != 0


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="BundleDelta") as temp:
        check(str(Path(sys.argv[1]).resolve()), str(Path(sys.argv[2]).resolve()), Path(temp))
    print("BundleDelta checks passed")
