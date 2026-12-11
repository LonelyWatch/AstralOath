# Unity 资产作者

`DungeonStageAuthor.Build()` 从正式Damed来源输出创建独立世界预制、PMA材质和 `DungeonStageCatalog`，只写BattleScene/Res/DungeonStages/Damed；不修改Scene、既有WaveArt或其他模块。源配置、选择性导入和Native校准边界见Tools/BattleScene/README.md。原资源路径和atlas内部身份保持，已有资产/meta GUID不重建。
