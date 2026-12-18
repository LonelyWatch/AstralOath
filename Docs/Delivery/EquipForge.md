# 普通装备强化界面对照与复测

2026-12-18 · Unity 2022.3.62f3

本轮调整普通装备强化的数量登记、预览、消耗和结果展示。[七组原片、改前改后、叠图及差分](../../.artifacts/ForgeDec18/Equip/Compare.html)保留了整张画面。[逐区数值与截图哈希](../../.artifacts/ForgeDec18/Equip/Metrics.json)可复核每组对照。

## 用户录屏与色彩

核对[11 月 25 日录屏](../../.artifacts/equipment-enhancement-research/Screenrecorder-2026-11-25-19-54-45-217.mp4)中 85 级传说鞋从 +0 到 +3 的普通强化。日期来自文件名，画面未标明客户端版本和播放倍速。视频为 2608 × 1200，平均 24.31 fps。按帧时间戳定位，未假设固定 30 fps。

[流级标记](../../.artifacts/ForgeDec18/Equip/Metadata.json)为有限范围、SMPTE 170M 矩阵、BT.709 传递函数和 BT.470BG 原色。[解码帧](../../.artifacts/ForgeDec18/Equip/FramePts.json)为有限范围、BT.470BG 矩阵、SMPTE 170M 传递函数和 BT.470BG 原色。按 BT.601 系数将电视范围转换为全范围 RGB，保留 SDR 编码值，无额外提亮。完整原帧另存，对照时仅移除左侧 144 像素手机边栏，得到与 Unity 截图相同的 2464 × 1200。

## 界面与动作

- 左栏套装图标沿用同件装备的卡图标记。副属性值、强化次数和橙色增量分开排列，评分与新变化的词条各自扫光。将扫光置于文字后方并降低峰值亮度，避免盖住属性增量。静态展示的装备卡保持正常亮度。
- 中间的石环与发光符文同向旋转，每圈 16 秒。内圈反向，每圈 32 秒。登记经验增量短暂显示后淡出，预览等级复用通用角标，材料栏按库存显示预扣数量。
- 右栏补齐经验图标与数量分隔线，调整图标占比、列间距和溢出说明。登记弹板保留通用数量条，并压暗底图，补齐底部关闭提示。
- 收到服务端成功回执后立即刷新余额。已选材料在约 0.38 秒后依次消隐，各格间隔约 0.10 秒。圆盘充能，约 2.25 秒后展示新属性和公共成功提示。动画仅管理显示，不结算或重新发请求。拒绝、状态待确认和重试仍走原有流程。

## 实拍对照

下表为完整画面的 RGB 平均绝对差，单位为每通道 0 至 255 的灰阶。所有像素参与计算，数值越小越接近。每张差分图均核对过逐通道绝对值。

| 原片帧时间（秒） | 状态 | 修改前 | 修改后 |
| ---: | --- | ---: | ---: |
| 10.530 | 初始页 | 21.64 | 12.56 |
| 12.501 | 登记材料 | 15.19 | 7.21 |
| 74.000 | 自动登记菜单 | 15.11 | 13.12 |
| 76.428 | +3 预览 | 15.91 | 13.14 |
| 78.321 | 消耗材料 | 17.39 | 13.76 |
| 79.021 | 符文发光 | 18.92 | 13.61 |
| 80.132 | 结果扫光 | 18.40 | 14.25 |

原片为邪念靴子、回击套装，测试为受控的另一件装备、暴击套装。角色账号加成、材料库存、顶部货币、装备名称与图案不同。原片打开自动登记时已有材料，测试从空栏打开。初始页改前截图还在淡入，改后额外等待 0.3 秒，因此初始页的数值变化同时包含取帧时机的影响。充能及结果按真实时间播放，蓝色粒子和光效曲线是参照原片的近似实现，未逐帧锁相。魔控强化保留不可操作状态，本轮没有新增特殊强化、分享、锁定、出售和萃取入口。

## 来源与复测

- 对照只读来源 `SevenEpicRaw/effect/itemupgrade_main_v2.scsp` 和 `itemupgrade_main_v2_circle.scsp`。经验图标来自 `SevenEpicRaw/img/icon_menu_exp.png`，与项目 `Assets/Game/Modules/Home/Res/Textures/Inventory/EquipmentEnhancement/IconMenuExp.png` 的 SHA-256 相同，均为 `0f475375809e1fdce7765cef1bfc01b4f653c89bc64c4ac5f29c91bba5b8f49c`。强化特效用页面专属 `ForgeGlow` 材质叠加直通透明度贴图。
- 预制通过 `AstralOath.Editor.ArenaUiBuilder.SyncEquipmentForge` 原位更新。保留原 GUID 及 21 个页面内锚点。数量、滑条和轨道已在之前迁入公共 `QuantitySelect`，测试改为验证这三个实际实例的来源、布局和绑定，删除对早已不存在的三个旧本地 ID 的依赖。
- [修改前测试](../../.artifacts/ForgeDec18/Runs/Ured/Tests.xml)命中材料未消隐、额度尚未更新。随后 [EditMode 复测](../../.artifacts/ForgeDec18/Runs/SweepGreen/Tests.xml) 23 项通过。[PlayMode 复测](../../.artifacts/ForgeDec18/Runs/CompletePlay/Tests.xml) 12 项通过，含独立账号的真实强化和重新打开。普通装备受控回包覆盖成功、明确拒绝、HTTP 408 和跨窗口重试。复测另存[消耗画面](../../.artifacts/ForgeDec18/Equip/Final/ForgeConsumed.png)及[结果画面](../../.artifacts/ForgeDec18/Equip/Final/ForgeResult.png)。
- 需要复现取图时，将 `ASTRAL_ENHANCEMENT_CAPTURE_DIR` 指向空的本地证据目录，以带图形设备的 Unity 执行 `EquipmentEnhancementPresentationTests.OrdinaryForgeShowsConfirmedMaterialsBeforeTheNewAttributes`。本轮截图由真实页面和受控 HTTP 回包生成，未用录像帧替换界面，未在这一组截图中验证正式服、打包客户端或实际音频听感。
- 新增扫光层级断言先在 [旧顺序](../../.artifacts/ForgeDec18/Runs/SweepRed/Tests.xml) 失败。调整预制后复测通过。独立账号的 [实际回包](../../.artifacts/ForgeDec18/Equip/Final/actual-server-result.png) 与 [重开](../../.artifacts/ForgeDec18/Equip/Final/actual-server-reopened.png) 验证持久化，测试结束已清理临时库和凭据。
- 试听录屏 77.25–81.35 秒与项目原有 SlotIn、SlotOut、Start、Finish 文件。启动机械声与收尾冲击声可辨，录屏还带背景声。[实测触发](../../.artifacts/ForgeDec18/Equip/Final/actual-audio-cues.txt)中启动、收尾分别在约 0.51 秒与 2.23 秒。未更换音频，未测设备混音。
