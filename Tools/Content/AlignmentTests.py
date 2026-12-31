"""验证相同数据在资源组重新排列后可以保留大部分原有 UnityFS 压缩块。"""
import importlib.util
import os
from pathlib import Path
import random
import struct
import unittest
import lz4.block


# source 为脚本路径，返回本仓的隔离模块。只从固定的同级目录加载。
def load_module(source):
    spec = importlib.util.spec_from_file_location("AlignBundles", source)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


align = load_module(Path(__file__).with_name("AlignBundles.py"))


# raw 为待压缩的 bytes，返回 Unity 2022 测试容器，模拟有效目录、未压缩块和压缩块。
def pack(raw):
    blocks = []
    for start in range(0, len(raw), 131072):
        part = raw[start:start + 131072]
        data = lz4.block.compress(part, mode="high_compression", compression=12, store_size=False)
        mode = 3 if len(data) < len(part) else 0
        blocks.append((len(part), mode, data if mode else part))
    info = bytes(16) + struct.pack(">I", len(blocks))
    info += b"".join(struct.pack(">IIH", n, len(data), flag) for n, flag, data in blocks)
    info += struct.pack(">IQQI", 1, 0, len(raw), 4) + b"CAB-example\0"
    payload = b"".join(data for n, flag, data in blocks)
    meta = lz4.block.compress(info, store_size=False)
    size = 64 + ((len(meta) + 15) // 16) * 16 + len(payload)
    header = b"UnityFS\0" + struct.pack(">I", 8) + b"5.x.x\x002022.3.62f3\x00"
    header += struct.pack(">QIII", size, len(meta), len(info), 0x243)
    return header.ljust(64, b"\0") + meta + bytes(-len(meta) % 16) + payload


class AlignmentTests(unittest.TestCase):
    # 验证重排、跨块偏移及压缩边界变化。无额外参数、无返回值。
    def test_byte_identity_and_reuse(self):
        rng = random.Random(88)
        a, b = (rng.randbytes(3 * 1024 * 1024) for _ in range(2))
        old = pack(a + b + b"End")
        data = b"Header" + b + a + bytes(655432)
        target = pack(data)
        result, reused = align.realign(old, target)
        self.assertGreater(reused, len(a + b) * 0.90)
        self.assertEqual(align.parse(result)[0], data)
        self.assertEqual(align.parse(result)[1], align.parse(target)[1])
        self.assertEqual(align.realign(old, target), (result, reused))
        self.assertEqual(align.realign(target, target)[0], target)

    # 无参数、无返回值。拒绝不支持的格式、声明越界、尾部增补或被截断的输入。
    def test_reject_invalid_container(self):
        original = pack(os.urandom(283391))
        for value in (original[:48], original[:-1], original + b"extra", original[:11] + b"\x07" + original[12:],
                      original[:42] + b"\x7f\xff\xff\xff" + original[46:]):
            with self.assertRaises(ValueError):
                align.parse(value)

    # 无参数、无返回值。无公共块时保留原生文件，无额外重新压缩。
    def test_no_reusable_range(self):
        target = pack(os.urandom(640123))
        self.assertEqual(align.realign(pack(bytes(640123)), target), (target, 0))


if __name__ == "__main__":
    unittest.main()
