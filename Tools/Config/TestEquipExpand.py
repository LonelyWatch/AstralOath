"""Read-only regressions for the equipment expansion's generated numeric boundary."""
import csv
import copy
import hashlib
import json
import unittest
from pathlib import Path
import EquipEnhance

ROOT = Path(__file__).resolve().parents[2]
TABLES = ROOT / "Config/Tables"
LEVELS = (30, 44, 58, 70, 75, 78, 85)
GRADES = ("normal", "good", "rare", "heroic", "epic")
FAMILIES = ("attack", "health", "defense", "speed", "percent", "crit_chance_percent", "crit_damage_percent")


def read(name):
    with (TABLES / name).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


class EquipmentExpansionTests(unittest.TestCase):
    def test_arena_profiles_use_only_their_fixed_grade_and_require_complete_sources(self):
        source=json.loads((ROOT/"Config/Equipment/EnhanceRules.json").read_text("utf-8"))
        level=next(row for row in source["levels"] if row["itemLevel"]==88)
        self.assertEqual("epic",level["fixedGrade"])
        rows=[r for r in read("EquiEnhancProfil5ED7.csv") if r["itemLevel"]=="88"]
        self.assertEqual(6*16,len(rows))
        self.assertEqual({"epic"},{r["grade"] for r in rows})
        self.assertEqual(set(EquipEnhance.SLOTS),{r["slot"] for r in rows})
        weights=[r for r in read("EquipEnhanceRollC21C.csv") if r["itemLevel"]=="88"]
        self.assertEqual({"epic"},{r["grade"] for r in weights})
        self.assertEqual(set(FAMILIES),{r["family"] for r in weights})
        for key,update in (("missing source",lambda r:r["sourceItems"].pop("boots")),
                           ("extra main",lambda r:r["mains"]["boots"].update(attack=100)),
                           ("missing weights",lambda r:r.update(rollBand=None))):
            invalid=copy.deepcopy(source)
            update(next(row for row in invalid["levels"] if row["itemLevel"]==88))
            with self.subTest(key=key),self.assertRaises(ValueError): EquipEnhance.build(invalid)

    def test_invalid_slot_main_and_missing_official_quality_are_rejected(self):
        source=json.loads((ROOT/"Config/Equipment/EnhanceRules.json").read_text("utf-8"))
        invalid_main=copy.deepcopy(source)
        invalid_main["levels"][0]["mains"]["weapon"]={"defense":100}
        missing_quality=copy.deepcopy(source)
        del missing_quality["rollBands"]["72-85"]["rare"]
        for name,invalid in [("invalid weapon main",invalid_main),("missing official quality",missing_quality)]:
            with self.subTest(name=name),self.assertRaises(ValueError): EquipEnhance.build(invalid)

    def test_author_values_change_generated_curves_without_editing_server_code(self):
        source=json.loads((ROOT/"Config/Equipment/EnhanceRules.json").read_text("utf-8"))
        before=EquipEnhance.build(source)
        source["levels"][0]["baseExperience"]+=1
        source["levels"][0]["mains"]["weapon"]["attack"]+=1
        source["grades"][0]["addMilestones"]=[3,6,9,12]
        after=EquipEnhance.build(source)
        self.assertNotEqual(before["Config/Tables/EquiEnhancProfil5ED7.csv"],after["Config/Tables/EquiEnhancProfil5ED7.csv"])
        self.assertNotEqual(before["Server/Host/Inventory/EquipmentEnhancementSource.g.cs"],after["Server/Host/Inventory/EquipmentEnhancementSource.g.cs"])
        self.assertEqual(before["Config/Tables/EquiEnhanMateriaCEA4.csv"],after["Config/Tables/EquiEnhanMateriaCEA4.csv"])

    def test_every_level_quality_has_all_six_slots_and_sixteen_steps(self):
        rows = read("EquiEnhancProfil5ED7.csv")
        for level in LEVELS:
            for grade in GRADES:
                with self.subTest(level=level, grade=grade):
                    selected = [r for r in rows if int(r["itemLevel"]) == level and r["grade"] == grade]
                    self.assertEqual({"weapon", "helmet", "armor", "boots", "necklace", "ring"}, {r["slot"] for r in selected})
                    groups = {}
                    for row in selected:
                        groups.setdefault((row["slot"], row["mainKind"]), []).append(row)
                    for group in groups.values():
                        group.sort(key=lambda row: int(row["enhance"]))
                        self.assertEqual(list(range(16)), [int(row["enhance"]) for row in group])
                        xp = [int(row["xpThreshold"]) for row in group]
                        self.assertEqual(0, xp[0])
                        self.assertTrue(all(a < b for a, b in zip(xp, xp[1:])))

    def test_all_cells_have_positive_roll_distributions_for_all_families(self):
        rows = read("EquipEnhanceRollC21C.csv")
        for level in LEVELS:
            for grade in GRADES:
                for family in FAMILIES:
                    with self.subTest(level=level, grade=grade, family=family):
                        selected = [r for r in rows if int(r["itemLevel"]) == level and r["grade"] == grade and r["family"] == family]
                        self.assertTrue(selected, "Missing enhancement roll distribution")
                        self.assertTrue(all(int(r["weight"]) > 0 and int(r["value"]) > 0 for r in selected))

    def test_original_six_cells_materials_and_ninety_reference_are_unchanged(self):
        # Captured before expansion; independent of local research/build artifacts.
        expected = dict(profilesSha256="4a5a9ccee8beaf762291fc7dbf781e240fe2810ec0db742d2cb2ad988b17ff69",
                        rollsSha256="4b32f6cdb0418d8aa9ad13d6d5fc062231e884415fc2eb73887e2d08a2d23a18",
                        materialsSha256="0a4113cdca3772cc347a377212f6bfc136ff146368e5d5d3d92ca56122dfd2b8")
        profiles = read("EquiEnhancProfil5ED7.csv")
        profiles = [r for r in profiles if r["itemLevel"] in ("70", "85", "90")]
        rolls = [r for r in read("EquipEnhanceRollC21C.csv") if r["itemLevel"] in ("70", "85") and r["grade"] in ("rare", "heroic", "epic")]
        canonical = lambda rows: json.dumps(sorted(rows, key=lambda row: json.dumps(row, sort_keys=True)), sort_keys=True, separators=(",", ":")).encode()
        self.assertEqual(expected["profilesSha256"], hashlib.sha256(canonical(profiles)).hexdigest())
        self.assertEqual(expected["rollsSha256"], hashlib.sha256(canonical(rolls)).hexdigest())
        self.assertEqual(expected["materialsSha256"], hashlib.sha256((TABLES / "EquiEnhanMateriaCEA4.csv").read_bytes()).hexdigest())


if __name__ == "__main__":
    unittest.main()
