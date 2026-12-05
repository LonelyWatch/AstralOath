# 战斗场景表现源

`GardenStage.json` 是模拟战花园静态参考相位的生成源，记录原图集资源 SHA、选用区域及经实机画面匹配的变换。它不参与战斗规则、Luban 数值表或服务端结算。生成入口是 `Tools/BattleScene/ImportGardenStage.py`；初始化项目工具环境后运行，`--check` 重新计算并核对现有 PNG/GUID，不写文件。已有 `.meta` 必须保留。

输出 `GardenDuel.png` 为4096×2048，中间2464×1200原像素核心未再次降采样；周边由同一原素材补足入场与调整窗口所需区域。`mockBackdropFrame` 使用 Unity 实测的带 `serializedVersion: 2` 的 Rect 格式，作者导入后还核对实际字段值、Mock 引用和原 Castle 引用，不能只核对 YAML 文本。

原始来源 `D:/sevenepic` 只读；只读取配置列出的11个文件，不使用录像截图、演员或 RoomCourtyard 像素。此处是显式项目参考取景，尚未恢复原镜头公式、其余前景花、Spine idle 和两项 CFX，不能称完整原生场景动画。其它战斗模式继续使用原 Castle 分支。实际四比例、七入口及观战场景的结果见 [实施计划](../../Docs/Plans/CommerceSpectate.md)。
