# Unity 资产作者

`DungeonCollect.Synchronize()`只把共用队伍预制放入`CommonFormation`，并清除旧的重复图集条目。V2图集与成员精灵由`UiAtlasPackRule`的`UiAtlasDependencies`统一收集；迁移后已空的旧图集保留GUID、跳过运行时收集。真实Foundation构建图回归验证唯一归属与消费者依赖，不能用只检查物理路径替代。

`DungeonStageAuthor.Build()` 从正式Damed来源输出创建独立世界预制、PMA材质和 `DungeonStageCatalog`，只写BattleScene/Res/DungeonStages/Damed；不修改Scene、既有WaveArt或其他模块。源配置、选择性导入和Native校准边界见Tools/BattleScene/README.md。原资源路径和atlas内部身份保持，已有资产/meta GUID不重建。
