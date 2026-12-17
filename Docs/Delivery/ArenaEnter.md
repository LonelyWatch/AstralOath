# 竞技场战斗进场

## 12 月 17 日诊断

竞技场塔的编队页已知防守英雄和我方出场实例。此前 `StartupNavigation.StartTowerBattle` 收到挑战回执并取得头像后才调用 `BattleOnlineLaunch.LoadTowerAsync`，传入空预载。战斗场景和转场资源从这里开始加载，关门后还要依次读取所有出场资源包并解析骨骼。

本机 Unity 编辑器日志在这次改动前连续记录了以下四组数据。原 `ASTRAL_ARENA_LOADING` 标签由多种战斗复用，这些行无法单独证明每次战斗的模式。这里对照耗时分布，另用同阵容实验核实模型复用。单位为毫秒。

|记录|场景|开场快照请求|角色包|继续等模型解析|关门至准备开门|启动至准备开门|
|---|---:|---:|---:|---:|---:|---:|
|1|461|422|3764|5657|11331|14455|
|2|72|4|671|4811|7366|10113|
|3|73|4|2287|2890|7396|10143|
|4|71|3|602|4461|6949|9695|

四组均显示 `preloaded=False`、`warmHits=0`、`warmReady=0`。原计时起点在挑战请求之后，终点早于开门、跑动和接收操作，不能据此推算玩家从点击到可操作的总时间。

## 验收

在可编辑编队中提前加载隐藏场景和双方出场模板。选关、查看首通阵容、滚动候选英雄、单纯换位都不应额外发起加载。更换小队或上阵英雄后只保留最新出场模板。点击确认前不创建战斗、不扣入场次数。遇到服务器拒绝时保留编队，取消时卸载未接管的场景。最终以开场快照决定上阵单位。

用 PlayMode 的 `ArenaTowerPageTests` 检查编队范围、换队、拒绝和再进入。用 `ArenaBattlePlaybackTests.TowerUsesOnlyTheLatestFormationAndReusesReadyModels` 在两个独立隐藏战斗场景中对照同一份双方各四人、六种模板的开场快照。记录 `ASTRAL_TOWER_ROSTER_PROBE` 和 `ASTRAL_BATTLE_ROSTER`，核对实际复用对象与加载次数。此项只测阵容配置，排除服务器和转场。完整进场需从竞技场塔点击挑战并结合实际开场日志复测。

## 实测结果

12 月 17 日隔离 Unity PlayMode 的 `MixRed` 中，上述两例及 `FormationPreloadKeepsBattleHiddenAndDiscardsTheUnusedScene` 和 `TowerChangingTeamsReleasesRetiredPacksAndCancellingEntryReleasesTheScene` 共四例通过。混合运行中的其他测试另计。旧行为曾在换队后继续读取已撤下的模板，客户端现只应用最新待载队伍，并在下一次更新释放撤下角色的资源包。

同一开场快照首次配置耗时 4753 毫秒，其中等待角色模型解析 4569 毫秒。另一场景六个模板均已预载就绪，复用 6 个模型，配置耗时 1 毫秒。此对照使用真实 Unity 资源和本地快照，仅说明等待可前移到编队期。快速点击、换队后立即出战或权威阵容变化仍可能要求现场加载。

本次未在联网客户端测量点击到可操作的总时长。复测时选择 `ASTRAL_ARENA_LOADING` 中的 `mode=Tower`，结合 `ASTRAL_TOWER_INPUT_READY` 的挑战、头像准备和总耗时，以及 `ASTRAL_BATTLE_ROSTER` 的已就绪模型数，分别记录立即出战和在编队页停留后出战。
