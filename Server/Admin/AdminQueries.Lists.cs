namespace AstralOath.Admin;

internal static partial class AdminQueries
{
    private const string Outcome = "CASE x.outcome WHEN 1 THEN '我方胜' WHEN 2 THEN '敌方胜' WHEN 3 THEN '平局' ELSE '进行中' END";
    private const string Rank = "(SELECT MAX(c.`rank`) FROM player_rank_level_config c WHERE c.experience<=COALESCE(r.experience,0))";

    private static readonly Dictionary<string,Listing> Lists = new(StringComparer.Ordinal)
    {
        ["players"] = new("玩家",
            $"""
            CAST(u.uid AS CHAR) AS uid,{Rank} AS `rank`,COALESCE(r.experience,0) AS experience,
            COALESCE(m.registered,0)=1 AS registered,p.created_at AS createdAt,
            m.first_entered_at AS firstEntered,m.last_entered_at AS lastEntered
            """,
            "公开 UID|等级|累计经验|已注册入区|创建时间|首次入区|最近入区",
            """
            arena_player p
            LEFT JOIN player_public_identity u ON u.player_id=p.id
            LEFT JOIN player_realm_membership m ON m.player_id=p.id AND m.realm_id=@realm
            LEFT JOIN player_rank_progress r ON r.player_id=p.id AND r.realm_id=@realm
            ""","p.created_at DESC,p.id"),
        ["heroes"] = new("持有英雄",
            """
            x.template_id AS hero,x.level AS level,x.stars AS stars,COALESCE(g.awakenings,0) AS awakening,
            (SELECT COUNT(*) FROM inventory_equipment_loadout w WHERE w.player_id=x.player_id AND w.realm_id=x.realm_id
                AND w.hero_order=x.acquisition_order) AS gearCount,
            a.template_id AS artifact,IF(f.protected_hero,'已锁','未锁') AS lockState,x.instance_id AS instanceId
            ""","英雄|等级|星级|觉醒|装备数量|神器|锁定状态|实例编号",
            """
            inventory_hero x JOIN arena_player p ON p.id=x.player_id AND x.realm_id=@realm
            LEFT JOIN inventory_hero_growth g ON g.instance_id=x.instance_id
            LEFT JOIN inventory_hero_flags f ON f.instance_id=x.instance_id
            LEFT JOIN inventory_artifact_loadout l ON l.player_id=p.id AND l.realm_id=x.realm_id AND l.hero_id=x.instance_id
            LEFT JOIN inventory_artifact a ON a.instance_id=l.artifact_id
            ""","x.acquisition_order DESC,x.instance_id","LOCATE(@key,x.template_id)>0 OR x.instance_id=@key"),
        ["equipment"] = new("装备",
            """
            CASE x.slot WHEN 'weapon' THEN '武器' WHEN 'helmet' THEN '头盔' WHEN 'armor' THEN '铠甲'
                WHEN 'necklace' THEN '项链' WHEN 'ring' THEN '戒指' WHEN 'boots' THEN '鞋子' ELSE CONVERT(x.slot USING utf8mb4) END AS slot,
            x.set_id AS setId,x.grade AS grade,x.item_level AS itemLevel,x.enhance_level AS enhancement,
            h.template_id AS wearer,IF(k.instance_id IS NULL,'未锁','已锁') AS lockState,
            x.main_kind AS mainKind,x.main_value AS mainValue,x.template_id AS templateId,x.instance_id AS instanceId
            ""","部位|套装|品质|等级|强化|佩戴英雄|锁定状态|主属性|属性原值|模板|实例编号",
            """
            inventory_equipment x JOIN arena_player p ON p.id=x.player_id AND x.realm_id=@realm
            LEFT JOIN inventory_equipment_loadout l ON l.player_id=p.id AND l.realm_id=x.realm_id AND l.instance_id=x.instance_id
            LEFT JOIN inventory_hero h ON h.player_id=p.id AND h.realm_id=x.realm_id AND h.acquisition_order=l.hero_order
            LEFT JOIN inventory_equipment_lock k ON k.instance_id=x.instance_id
            ""","x.acquisition_order DESC,x.instance_id",
            "LOCATE(@key,x.template_id)>0 OR x.instance_id=@key OR x.set_id=@key OR x.slot=@key OR x.grade=@key OR h.template_id=@key"),
        ["artifacts"] = new("神器",
            """
            x.template_id AS artifact,x.limit_breaks AS limitBreaks,x.experience AS experience,
            IF(x.locked,'已锁','未锁') AS lockState,h.template_id AS wearer,x.instance_id AS instanceId
            ""","神器|突破|经验|锁定状态|佩戴英雄|实例编号",
            """
            inventory_artifact x JOIN arena_player p ON p.id=x.player_id AND x.realm_id=@realm
            LEFT JOIN inventory_artifact_loadout l ON l.player_id=p.id AND l.realm_id=x.realm_id AND l.artifact_id=x.instance_id
            LEFT JOIN inventory_hero h ON h.instance_id=l.hero_id
            ""","x.acquisition_order DESC,x.instance_id","LOCATE(@key,x.template_id)>0 OR x.instance_id=@key OR h.template_id=@key"),
        ["arena"] = new("竞技场进度",
            """
            COALESCE(c.points,0) AS points,COALESCE(c.highest,0) AS highest,COALESCE(x.win_streak,0) AS streak,
            COALESCE(w.balance,0) AS conquest,c.cleared AS lastClear
            ""","积分|最高通关|当前连胜|征服点数|最近首通",
            """
            arena_player p LEFT JOIN arena_tower_player x ON x.player_id=p.id AND x.realm_id=@realm
            LEFT JOIN (SELECT player_id,COUNT(*) * 10 AS points, MAX(stage) AS highest, MAX(cleared_at) AS cleared
                       FROM arena_tower_clear WHERE realm_id=@realm GROUP BY player_id) c ON c.player_id=p.id
            LEFT JOIN arena_tower_wallet w ON w.player_id=p.id AND w.realm_id=@realm AND w.currency_id='conquest_point'
            ""","COALESCE(c.points,0) DESC,c.cleared DESC,p.id"),
        ["mail"] = new("邮件投递",
            """
            CASE WHEN x.outcome='claimed' THEN '已领取' WHEN x.outcome='expired' OR x.expires_at<=UTC_TIMESTAMP(6) THEN '已过期'
                WHEN x.read_at IS NOT NULL THEN '已读' ELSE '未读' END AS status,
            x.delivered_at AS deliveredAt,x.expires_at AS expiresAt,x.read_at AS readAt,x.history_at AS archivedAt,
            x.batch_id AS batchId,x.delivery_id AS deliveryId
            ""","状态|投递时间|过期时间|阅读时间|归档时间|批次|投递编号",
            "mail_delivery x JOIN arena_player p ON p.id=x.player_id AND x.realm_id=@realm",
            "x.delivered_at DESC,x.delivery_id","x.delivery_id=@key OR x.batch_id=@key OR x.outcome=@key"),
        ["battles"] = new("竞技场战斗",
            $"""
            x.started_at AS startedAt,IF(x.mode='tower','关卡','对战') AS mode,
            CASE WHEN x.enemy_id=@id AND x.outcome=1 THEN '敌方胜'
                 WHEN x.enemy_id=@id AND x.outcome=2 THEN '我方胜' ELSE {Outcome} END AS result,
            x.turns AS turns,IF(x.enemy_id=@id,p.display_name,enemy.display_name) AS opponent,
            x.completed_at AS completedAt,CAST(x.id AS CHAR) AS recordId
            ""","开始时间|模式|我方结果|回合|对手|结算时间|记录编号",
            """
            battle_record x JOIN arena_player p ON p.id=x.ally_id AND x.realm_id=@realm
            LEFT JOIN arena_player enemy ON enemy.id=x.enemy_id
            ""","x.id DESC","x.enemy_id=@key OR LOCATE(@q,enemy.display_name)>0 OR CAST(x.id AS CHAR)=@key OR x.mode=@key",
            "x.ally_id=@id OR x.enemy_id=@id"),
        ["dungeons"] = new("副本战斗",
            $"""
            x.created_at AS startedAt,x.stage_id AS stage,IF(x.abandoned,'已放弃',{Outcome}) AS result,
            x.completed_at AS completedAt,x.id AS battleId
            ""","开始时间|关卡|结果|结算时间|战斗编号",
            "dungeon_battle x JOIN arena_player p ON p.id=x.player_id AND x.realm_id=@realm",
            "x.created_at DESC,x.id","LOCATE(@key,x.stage_id)>0 OR x.id=@key"),
        ["audit"] = new("操作审计",
            """
            x.occurred_at AS at,x.operation AS operation,x.result_json AS detail,x.actor_type AS actorType,x.subject_type AS subjectType,
            x.subject_id AS subject,CAST(x.id AS CHAR) AS auditId
            ""","操作时间|操作|操作详情|来源|对象类型|对象编号|流水号",
            """
            game_operation_audit x LEFT JOIN arena_player p ON x.actor_type IN ('arena_player','account') AND p.id=x.actor_id
            ""","x.id DESC","LOCATE(@key,x.operation)>0 OR x.subject_id=@key OR x.subject_type=@key OR x.actor_type=@key",
            "x.actor_type IN ('arena_player','account') AND x.actor_id=@id"),
        ["shop"] = new("商店订单",
            """
            x.created_at AS createdAt,x.category AS category,x.offer_id AS offerId,x.purchase_quantity AS quantity,
            x.cost_currency AS currency,x.cost_quantity AS cost,x.grant_resource AS resource,x.grant_quantity AS granted
            ""","时间|分类|商品|购买份数|消耗货币|消耗数量|获得资源|获得数量",
            """
            (SELECT player_id,category,offer_id,purchase_quantity,cost_currency,cost_quantity,grant_resource,grant_quantity,created_at,request_id
             FROM commerce_exchange WHERE realm_id=@realm
             UNION ALL
             SELECT player_id,shop_id,offer_id,1,'conquest_point',price,material_id,quantity,created_at,request_id
             FROM shop_exchange WHERE realm_id=@realm) x JOIN arena_player p ON p.id=x.player_id
            ""","x.created_at DESC,p.id,x.request_id","LOCATE(@key,x.offer_id)>0 OR x.category=@key OR x.grant_resource=@key"),
        ["summons"] = new("召唤记录",
            """
            x.receipt->>'$.bannerId' AS banner,x.receipt->>'$.count' AS draws,x.receipt->'$.results[*].templateId' AS rewards,
            x.receipt->>'$.payment' AS currency,
            x.receipt->>'$.cost' AS cost,x.receipt->>'$.misses' AS misses,CAST(x.issue_order AS CHAR) AS issueOrder
            ""","卡池|次数|召唤结果|支付方式|扣费|累计未命中|发放序号",
            "summon_receipt x JOIN arena_player p ON p.id=x.player_id AND x.realm_id=@realm",
            "x.issue_order DESC,p.id,x.request_id","LOCATE(@key,x.receipt->>'$.bannerId')>0"),
        ["wallet"] = new("召唤货币变动",
            "x.occurred_at AS at,x.currency AS currency,x.amount AS amount,x.balance_after AS balance",
            "时间|货币|变动|变动后余额",
            "summon_wallet_entry x JOIN arena_player p ON p.id=x.player_id AND x.realm_id=@realm",
            "x.occurred_at DESC,p.id,x.operation_id,x.currency","LOCATE(@key,x.currency)>0")
    };
}
