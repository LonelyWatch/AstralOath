# Unity 资产作者

`DungeonCollect.Synchronize()`在`CommonFormation`保留共用队伍预制与图集的原公开地址；图集显式使用`UiAtlasPackRule`和对应图集bundle。自动`UiAtlasDependencies`遇到唯一且配置正确的显式图集owner时只补同包成员，不再次登记图集；迁移后已空的旧图集保留GUID并跳过。真实Foundation构建图回归同时验证完整地址、同步幂等、唯一归属及消费者依赖。

`DungeonStageAuthor.Build()` 从正式Damed来源输出创建独立世界预制、PMA材质和 `DungeonStageCatalog`，只写BattleScene/Res/DungeonStages/Damed；不修改Scene、既有WaveArt或其他模块。源配置、选择性导入和Native校准边界见Tools/BattleScene/README.md。原资源路径和atlas内部身份保持，已有资产/meta GUID不重建。
