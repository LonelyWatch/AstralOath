"""仅在制包端复用完全相同的 UnityFS 数据块，保留 Unity 原始文件目录和所有解压字节。"""
from collections import Counter, defaultdict
import hashlib
import json
from pathlib import Path
import re
import struct
import sys
import zlib
import lz4.block
import numpy as np


BLOCK = 131072
MIB = 1024 * 1024
MAGIC = b"UnityFS\0\0\0\0\x08"


# data 为 bytes 压缩块，size 为 int 原大小，mode 为 int UnityFS 压缩方式。返回校验长度后的 bytes。
def unpack(data, size, mode):
    if mode == 0 and len(data) == size:
        return data
    if mode in (2, 3) and 0 < len(data) <= size:
        try:
            raw = lz4.block.decompress(data, uncompressed_size=size)
        except lz4.block.LZ4BlockError as exc:
            raise ValueError("Bad LZ4 data") from exc
        if len(raw) == size:
            return raw
    raise ValueError("Unsupported UnityFS block")


# data 为本项目 2022.3 UnityFS bytes。返回解压数据、原样目录与校验信息、块位置表及头部偏移。
def parse(data):
    if not data.startswith(MAGIC) or len(data) < 64:
        raise ValueError("Expected UnityFS 8")
    offset = data.index(0, data.index(0, 12, 40) + 1, 44) + 1
    size, compressed, expanded, flags = struct.unpack_from(">QIII", data, offset)
    if size != len(data) or flags != 0x243 or offset + 20 > 64 or expanded > 4 * MIB or expanded < 24:
        raise ValueError("Unsupported UnityFS header")
    info = unpack(data[64:64 + compressed], expanded, flags & 63)
    count, = struct.unpack_from(">I", info, 16)
    if count < 1 or count > 16384 or 20 + count * 10 + 4 > expanded:
        raise ValueError("Bad UnityFS index")
    cursor = (64 + compressed + 15) & ~15
    parts = []
    index = []
    start = 0
    for i in range(count):
        n, length, mode = struct.unpack_from(">IIH", info, 20 + i * 10)
        if n < 1 or n > BLOCK or start + n > 512 * MIB or cursor + length > size:
            raise ValueError("Oversized UnityFS block")
        parts.append(unpack(data[cursor:cursor + length], n, mode))
        index.append((start, n, cursor, length, mode))
        start += n
        cursor += length
    if cursor != size:
        raise ValueError("Trailing UnityFS bytes")
    return b"".join(parts), (info[:16], info[20 + count * 10:]), index, offset


# data 是旧容器的 bytes，返回旧解压内容、块索引与稀疏锚点，不索引重复的纯色区。
def anchors(data):
    raw, _, index, _ = parse(data)
    points = defaultdict(list)
    for i, (start, length, _, _, _) in enumerate(index):
        for relative in (30841, 77771, 17371, 99001, 247, 49937, 130011, 111173, 67342, 22612, 88190, 43144):
            if relative + 8 > length:
                continue
            part = raw[start + relative:start + relative + 8]
            if len(set(part)) >= 6:
                if len(points[part]) < 4:
                    points[part].append((relative, i))
                break
    return raw, index, points


# values 为 uint64 向量，返回 uint64 哈希槽数组。锚点只筛候选，所有复用内容必须完整比较。
def slots(values):
    return (values * 11400714819323198485) >> 44


# source 为 anchors 返回的旧块索引，target 是目标解压 bytes。返回按新偏移排序的完整匹配区间。
def matches(source, target):
    before, blocks, points = source
    table = np.zeros(1 << 20, dtype=np.uint8)
    table[slots(np.frombuffer(b"".join(points), dtype="<u8"))] = 1
    used = set()
    found = {}
    if not points:
        return []
    for start in range(0, len(target) - 7, MIB):
        count = min(len(target) - 7 - start, MIB)
        values = np.ndarray((count,), dtype="<u8", buffer=target, offset=start, strides=(1,))
        for j in np.flatnonzero(table[slots(values)]).tolist():
            x = start + j
            for relative, i in points.get(target[x:x + 8], ()):
                position = x - relative
                old, n, _, _, _ = blocks[i]
                if i not in used and 0 <= position <= len(target) - n and position not in found and \
                        target[position:position + n] == before[old:old + n]:
                    found[position] = blocks[i]
                    used.add(i)
    return sorted(found.items())


# part 为部分目标解压 bytes。返回包含原长度、压缩方式与有效载荷的块描述。
def encode(part):
    data = lz4.block.compress(part, mode="high_compression", compression=12, store_size=False)
    return (len(part), 3, data) if len(data) < len(part) else (len(part), 0, part)


# old 和 target 为旧、新 UnityFS bytes。prepared 可复用同一旧源的索引。返回新容器与实际借用的压缩字节数。
def realign(old, target, prepared=None):
    raw, directory, blocks, header = parse(target)
    if old == target:
        return target, len(target)
    ranges = matches(prepared or anchors(old), raw)
    if not ranges:
        return target, 0
    native = {row[0]: row for row in blocks}
    result = []
    cursor = reused = 0
    for position, block in ranges + [(len(raw), None)]:
        if position < cursor:
            continue
        while cursor < position:
            length = min(BLOCK, position - cursor)
            row = native.get(cursor)
            if row and row[1] == length:
                _, _, at, n, mode = row
                result.append((length, mode, target[at:at + n]))
            else:
                result.append(encode(raw[cursor:cursor + length]))
            cursor += length
        if block:
            _, length, at, n, mode = block
            result.append((length, mode, old[at:at + n]))
            reused += n
            cursor += length
    index = b"".join(struct.pack(">IIH", length, len(buf), mode) for length, mode, buf in result)
    info = directory[0] + struct.pack(">I", len(result)) + index + directory[1]
    meta = lz4.block.compress(info, mode="high_compression", compression=12, store_size=False)
    size = 64 + ((len(meta) + 15) & ~15) + sum(len(buf) for _, _, buf in result)
    if size > 128 * MIB or size - len(target) > max(65536, len(target) // 50):
        return target, 0
    prefix = target[:header] + struct.pack(">QIII", size, len(meta), len(info), 0x243)
    packed = prefix.ljust(64, b"\0") + meta + bytes(-len(meta) % 16) + b"".join(buf for _, _, buf in result)
    # 重新解析最终实际字节，逐字节核实所有原数据和目录；从不写入 Unity 的构建缓存。
    if parse(packed)[:2] != (raw, directory):
        raise ValueError("UnityFS content changed")
    return packed, reused

# 从固定根目录读取常规输入。path 是 Path，limit 是允许的最大字节数，返回 bytes。
def bounded(path, limit):
    if not path.is_file() or path.is_symlink() or path.resolve() != path.absolute() or path.stat().st_size > limit:
        raise ValueError("Unexpected or oversized input " + str(path))
    return path.read_bytes()


# 计算字节摘要。data 为 bytes，返回十六进制 SHA-256 字符串。
def digest(data):
    return hashlib.sha256(data).hexdigest()


# job_file 为 Unity 写入本批独立输出目录的 Path。校验平台、序号、引用和输入后返回候选分组及原生包位置。
def select(job_file):
    job = json.loads(bounded(job_file, 32 * MIB))
    base = Path(job["release"])
    pipeline = Path(job["pipeline"])
    report = json.loads(bounded(Path(job["report"]), 24 * MIB))
    manifest = json.loads(bounded(base / "manifest.json", MIB))
    items = {row["path"]: row for row in manifest["files"]}
    identity_data = bounded(base / "ReplayIdentity.json", 4096)
    identity = json.loads(identity_data)
    if digest(identity_data) != items["ReplayIdentity.json"]["sha256"] or identity["platform"] != job["platform"] or \
            report["Summary"]["BuildPackageVersion"] != "foundation-" + str(manifest["version"]) or \
            manifest["version"] >= job["version"] or identity["packageVersion"] != report["Summary"]["BuildPackageVersion"]:
        raise ValueError("Inconsistent alignment reference")
    by_asset = defaultdict(list)
    old_names = {}
    for entry in report["BundleInfos"]:
        name = entry["FileName"]
        if not re.fullmatch("[a-f0-9]{32}\\.bundle", name):
            raise ValueError("Invalid reference bundle name")
        signed = items["yooasset/Foundation/" + name]
        if signed["size"] != entry["FileSize"]:
            raise ValueError("Old release does not match its report")
        if not 65536 <= signed["size"] <= 320 * MIB:
            continue
        old_names[entry["BundleName"]] = name
        for asset in entry["BundleContents"]:
            by_asset[asset["AssetPath"]].append(name)
    groups = defaultdict(list)
    for new in job["bundles"]:
        name = new["name"]
        if not re.fullmatch("[A-Za-z0-9_-]{1,200}\\.bundle", name):
            raise ValueError("Invalid pipeline name")
        file = pipeline / name
        if not 192 * 1024 <= file.stat().st_size <= 128 * MIB:
            continue
        candidates = Counter(old for key in new["assets"] for old in by_asset[key])
        if name in old_names:
            candidates[old_names[name]] += 1
        if not candidates:
            continue
        best = min(candidates, key=lambda x: (-candidates[x], x))
        signed = items["yooasset/Foundation/" + best]
        if file.stat().st_size == signed["size"] and digest(bounded(file, 128 * MIB)) == signed["sha256"]:
            continue
        groups[(base / signed["path"], signed["sha256"])].append(file)
    return groups


# source 为旧文件 Path，sha 为签名清单摘要，files 为候选 Path 列表，dest 为临时目录。
# 返回旧包拆分所得结果及实际复用字节。每次只驻留一个旧文件，多个目标共用原始索引。
def convert(source, sha, files, dest):
    data = bounded(source, 320 * MIB)
    if digest(data) != sha:
        raise ValueError("Reference file hash mismatch")
    prepared = anchors(data)
    for path in files:
        native = bounded(path, 128 * MIB)
        packed, kept = realign(data, native, prepared)
        if kept < 32768 or native == packed:
            continue
        # 第二次全量复验后才输出路径。签名步骤还会再次校验 YooAsset 的最终散列值。
        raw_crc = zlib.crc32(parse(packed)[0])
        output = dest / path.name
        with output.open("xb") as target:
            target.write(packed)
        yield dict(name=path.name, nativeHash=digest(native), packedHash=digest(packed), size=len(packed),
                   crc=raw_crc, reused=kept, source=source.name)


# job_file 是当前构建的工作清单 Path，写入独立临时目录，无返回值。原生缓存、旧版本均只读。
def run(job_file):
    groups = select(job_file)
    dest = job_file.parent / "BlockStore"
    dest.mkdir(exist_ok=False)
    results = []
    for (source, sha), files in groups.items():
        results.extend(convert(source, sha, files, dest))
    (dest / "Results.json").write_text(json.dumps(dict(bundles=results), separators=(",", ":")), encoding="utf-8")
    print(f"Verified {len(results)} repacked bundles, reused {sum(x['reused'] for x in results)} compressed bytes")


if __name__ == "__main__":
    run(Path(sys.argv[1]))
