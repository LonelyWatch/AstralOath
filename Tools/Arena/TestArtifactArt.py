"""离线核对神器模板、Unity 引用、本地化与原始图片来源，不依赖原包目录。"""
import csv
import hashlib
import json
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HOME = ROOT / "Assets/Game/Modules/Home"
ART = HOME / "Res/Textures/Artifacts"


# 读取 path (Path) 指向的 JSON 文件。返回 dict，解码错误直接令测试失败。
def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


class ArtifactArtTests(unittest.TestCase):
    # self 为测试实例。返回 None，核对三组素材与客户端实际载入顺序、哈希及命名身份。
    def test_all_artifact_links(self):
        with (ROOT / "Config/Tables/artifact_templates.csv").open(encoding="utf-8-sig", newline="") as stream:
            rows = list(csv.DictReader(stream))
        ids = [row["id"] for row in rows]
        self.assertEqual(len(set(ids)), len(ids))
        catalog = load(HOME / "Configs/ArtifactCatalog.json")
        self.assertEqual(ids, [item["id"] for item in catalog["templates"]])
        source = load(ART / "SourceManifest.json")["assets"]
        self.assertEqual(len(source), len(rows) * 3)
        files = {item["asset"]: item for item in source}
        names = {item["Name"]: item["Source"] for item in load(ROOT / "Assets/Game/Common/Resources/SourceKeys.json")["Entries"]}
        data = (HOME / "Configs/ArtifactArtCatalog.asset").read_text(encoding="utf-8")
        for key, folder, ext, pattern in (("portraits", "Thumbnails", ".jpg", "{}_l.jpg"),
                                          ("cards", "Full", ".png", "{}_fu.png"),
                                          ("combatIcons", "Combat", ".png", "icon_{}.png")):
            section = re.search(
                r"^  " + key + r":\n((?:  - [^\n]+\n)+)", data, re.M)[1]
            guids = re.findall(r"fileID: 21300000, guid: ([0-9a-f]{32})", section)
            self.assertEqual(len(guids), len(rows))
            for row, guid in zip(rows, guids):
                path = ART / folder / (row["id"].capitalize() + ext)
                self.assertEqual(names[path.stem], row["id"])
                self.assertIn("guid: " + guid, path.with_name(path.name + ".meta").read_text(encoding="utf-8"))
                item = files[path.relative_to(ROOT).as_posix()]
                self.assertEqual(item["source"], "item_arti/" + pattern.format(row["icon"]))
                self.assertEqual(item["sourceSha256"], item["outputSha256"])
                self.assertEqual(hashlib.sha256(path.read_bytes()).hexdigest(), item["outputSha256"])

    # self 为测试实例。返回 None，核对低星、强化页及全部神器背景文案完整且唯一。
    def test_all_artifact_text(self):
        labels = load(ROOT / "Assets/Game/Modules/Arena/Configs/ArenaZhHans.json")["rows"]
        for field in ("rarity", "materialRarity"):
            for stars, name in enumerate(("一般", "高级", "稀有", "英雄", "传说"), 1):
                key = "home.artifacts." + field + str(stars)
                self.assertEqual([row["text"] for row in labels if row["key"] == key], [name + "神器级别"])
        answers = [row for row in labels if row["key"].startswith("home.artifacts.story.")]
        with (ROOT / "Config/Tables/artifact_templates.csv").open(encoding="utf-8-sig", newline="") as stream:
            for item in csv.DictReader(stream):
                key = "home.artifacts.story." + item["id"]
                stories = [row["text"] for row in answers if row["key"] == key]
                self.assertEqual(len(stories), 1, key)
                self.assertTrue(stories[0].strip(), key)
                self.assertNotIn("\\n", stories[0], key)


if __name__ == "__main__":
    unittest.main()
