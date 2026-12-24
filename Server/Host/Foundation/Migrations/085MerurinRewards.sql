-- 仅更新 030 的梅露铃日历。匹配原始格子，避免重跑翻倍或覆盖运营另行调整的内容。
-- 已领取数量由 merurin_attendance_claim 保存，不改写历史，也不影响萌新签到。
UPDATE merurin_attendance_reward_config
SET quantity = CASE item_id
    WHEN 'ma_moragora1' THEN 3
    WHEN 'gold' THEN 400000
    ELSE quantity * 2
END
WHERE (day_index IN (1,8,15,22) AND item_id='leif' AND quantity=2)
   OR (day_index IN (2,9,16,23) AND item_id='gold' AND quantity=100000)
   OR (day_index IN (3,10,17,24) AND item_id='ma_est4e' AND quantity=3)
   OR (day_index IN (4,18) AND item_id='bookmarks' AND quantity=10)
   OR (day_index IN (5,12,19,26) AND item_id='ma_moragora1' AND quantity=1)
   OR (day_index IN (6,13,20,27) AND item_id='skystones' AND quantity=100)
   OR (day_index=7 AND item_id='ma_elemental_2' AND quantity=4)
   OR (day_index IN (11,25) AND item_id='mysticMedals' AND quantity=50)
   OR (day_index=14 AND item_id='sp_artibox_3' AND quantity=1)
   OR (day_index=21 AND item_id='sp_herobox_3' AND quantity=1)
   OR (day_index=28 AND item_id='galaxyBookmarks' AND quantity=5);
