# 召唤表现资源作者

## 月光召唤美术字

在 [ImportSummoningArt.py](../Arena/ImportSummoningArt.py) 的参数中增加 `--moon-recording`，传入已授权的 `Screenrecorder-2026-11-18-19-54-29-795.mp4`。需要 Node.js 和 FFmpeg。[MoonLetters.mjs](MoonLetters.mjs) 先核验源文件，再从第 217.04 秒起取 19 帧，分离金色标题及蓝白说明的固定笔画，估计透明度和边缘阴影。月光部分只归档两张透明文字图和来源摘要，人物与星云仍使用各自的资源。录屏压缩及边缘估计会带来像素差异。若修改说明中的保底周期或语言，应同时检查动态文案回退。

## 誓约召唤页签

上述脚本还会在同一录像的 216.85 秒和 219.738 秒分别取选中和未选中画面。按页签的实际缩放对齐 `BannerGachaWish`，分离字形与星芒，生成 `CovenantMark` 和 `CovenantIdle`。背景及外围裁切由预制体负责。简中以外的语言沿用文字控件，不复用简中字图。两态的尺寸、锚点与明暗须在同一视口下复核。

## 月光召唤待机

执行 `ImpoSumPresentat4CF8.py --visual-only` 同步视觉资源并保留既有音频。加 `--check` 可以只验证。除开书演出外，读取 `portrait` 下的 `npc1026`、`npc1027` 并按从左至右的顺序生成 `moon_guides`。两人使用各自的 `idle` 循环。开场动画的枢轴旋转和缩放各有一条重复轨道，逐键确认相等后才可合并。用 `TestNativeSummon.py NativeSummonPresentation.test_requires_every_native_visual_phase_and_preserves_colors` 复核动作和开场文档。

Unity 中执行 `AstralOath.Editor.SummonPresentationBuilder.Generate` 重建引用，勿手改演出清单或序列化资产。

`ImpoSumPresentat4CF8.py` 按明确闭包导入原召唤编排、图形与 FMOD 轨道，保留原始哈希、事件身份和已有 GUID，不接入账号抽卡或发奖逻辑。

`--source` 继续接受总来源根。省略参数时，在实际读源前通过 `Tools/SourceOrigins.py` 和 `Config/SourceOrigins.json` 解析 `ASTRAL_SOURCE_ROOT` 下的 `SevenEpicRaw`。纯模块导入和 `--help` 不需要外部来源；缺少配置明确失败。使用项目已有 `.tools/character-assets/Scripts/python.exe -B`，`--probe` 指既有音频捕获工具；`--check` 只检查既有输出，`--visual-only` 仍保留已归档音频。媒体生成与实际召唤播放验收分开执行。

## 召唤英雄文案

更新 `Server/Host/Summon/SummonBanners.json` 的英雄名单后，在仓库根目录执行 `python -B Tools/Summon/TestRevealLocale.py`，检查每位英雄的召唤台词、简介、故事及日文配音署名。此检查无需 Unity 或原包。

补录文案时，设置 `ASTRAL_SOURCE_ROOT`，并准备与 `Config/BattleText/OriginalZhs.json` 指纹相同的简体中文文本表。若中文表单独保存，可用 `--text-db` 指定路径。

```powershell
.tools/character-assets/Scripts/python.exe -B Tools/Summon/ImportReveal.py --text-db .artifacts/roster-data/text.zhs.raw --check
```

`--check` 只校验。去掉该参数会把缺失字段写入 `Assets/Game/Modules/Arena/Configs/ArenaZhHans.json`。工具按英雄原表的 `gacha_get`、`2line`、`story` 和语音表的 `ja` 引用读取文本。来源指纹不同、缺少引用或已有文案不一致时，工具报错并保留现有文件。

## 从项目音库补录入手语音

`ImpoSumPresentat4CF8.py --project-voice c2049` 从已导入的日语音库解析指定英雄的入手事件。用 `--check` 复核已生成素材，核对起止位置后试听末句并检查其他角色音频未变。在 Unity 更新表现资源后，用 `SummonAudioTailTests` 复核音频时长和结尾。
