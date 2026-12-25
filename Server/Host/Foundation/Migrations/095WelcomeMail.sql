-- 每日登录活动可限制注册后的服务日数。一次 ALTER 原子提交，重跑时保留已有活动和人工编辑。
SET @welcome_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.table_constraints WHERE table_schema=DATABASE()
      AND table_name='mail_campaign' AND constraint_name='mail_campaign_registration' AND constraint_type='CHECK'),
    'SELECT 1',
    'ALTER TABLE mail_campaign
       ADD COLUMN registration_days INT UNSIGNED NULL,
       ADD COLUMN registration_from_utc DATETIME(6) NULL,
       ADD CONSTRAINT mail_campaign_registration CHECK (
         (registration_days IS NULL AND registration_from_utc IS NULL) OR
         (trigger_kind=''periodicLogin'' AND registration_days IS NOT NULL AND registration_days>=1))');
PREPARE welcome_ddl FROM @welcome_ddl;
EXECUTE welcome_ddl;
DEALLOCATE PREPARE welcome_ddl;

-- 北京时间 2026-12-26 零点起注册，凌晨三点换日。首次日界锚点取注册下界之前的最近一次换日。
SET @welcome_body = '欢迎加入星轮誓约！请查收今日的召唤书签。';
SET @welcome_items = JSON_ARRAY(
    JSON_OBJECT('kind','currency','key','bookmarks','quantity',150),
    JSON_OBJECT('kind','currency','key','epicBookmarks','quantity',50));
SET @welcome_rewards = JSON_SET(@welcome_items,
    '$[0].name','誓约书签','$[0].icon','to_covenant','$[0].children',JSON_ARRAY(),
    '$[1].name','史诗书签','$[1].icon','to_epic','$[1].children',JSON_ARRAY());
INSERT INTO mail_campaign
    (id,realm_id,name,version,enabled,trigger_kind,start_utc,registration_days,registration_from_utc,draft,frozen,updated_utc)
VALUES
    ('8a43249b43a7404f8e289781593ac163','undying-memory','新人欢迎礼包',1,1,'periodicLogin',
     '2026-12-24 19:00:00',3,'2026-12-25 16:00:00',
     JSON_OBJECT('letterType','standard','senderId','courier','title','新人欢迎礼包','body',@welcome_body,
                 'expiresInDays',7,'attachments',CAST(@welcome_items AS JSON)),
     JSON_OBJECT('rulesVersion',1,'templateId','custom','letterType','standard','senderId','courier',
                 'senderName','送货员','senderIcon','npc1004_s','title','新人欢迎礼包','body',@welcome_body,
                 'expiresInDays',7,'bulkEligible',CAST('true' AS JSON),'attachments',CAST(@welcome_rewards AS JSON),
                 'rewards',CAST(@welcome_rewards AS JSON),'presentation','item','cover',''),
     UTC_TIMESTAMP(6))
ON DUPLICATE KEY UPDATE id=mail_campaign.id;
