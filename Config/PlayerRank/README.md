# 账号等级与竞技场经验

`arena.json` 是服务端计算账号 Rank 的配置入口。数组按等级排列，下标 0 表示进入 Rank 1 的累计经验。新账号从 0 经验开始，达到 900 升到 Rank 2，达到 70,500,000 封顶 Rank 70。编队头顶的两位数表示英雄等级，和账号 Rank 分开计算。

阈值取自本机原版资源 `db/acc_rank.db` 的 `accum_exp`，源文件 SHA-256 为 `76b5bcb6b8bd340ba151634e9f7c62ed7333093b71a6de4bf5113f5eb5945734`。项目将首级门槛定为 0，采用表中 Rank 2 至 70 的累计值。原版 4 月更新说明记载了高等级经验调整和后续灵魂等级。项目本阶段只开放普通账号等级。[原更新公告镜像](https://epic7db.com/news/42-thu-update-content)

每次竞技场胜利获得 `victoryBase + stage × victoryPerStage`，首通追加 `firstClearBase + stage² × firstClearStageSquared`。这是本项目为百关设计的奖励曲线。按当前配置，第 1 关首胜给 1,100，重打胜利给 400。失败给 0，经验与首通、连胜、奖励在同一数据库事务结算。
