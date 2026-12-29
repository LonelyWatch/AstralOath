-- Only owners below the new baseline need a new inventory revision.
ALTER TABLE inventory_equipment_capacity ALTER COLUMN capacity SET DEFAULT 2000;

UPDATE inventory_equipment_capacity
SET capacity = 2000, revision = revision + 1
WHERE capacity < 2000;
