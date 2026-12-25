# 原怪物选择性导入

## 五系副本首领

日常调整 [SpiritBosses.json](../../Config/Monsters/SpiritBosses.json) 后，执行以下命令生成客户端规则、怪物表现与文本、服务端共用的目录，并运行检查。默认使用仓库已审核的明文来源和已导入的美术文件。

```powershell
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/SpiritBosses.py
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/SpiritBosses.py --check
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/TestImport.py
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/TestRules.py
```

基础来源重新导入后，须在 Unity 资产生成前最后执行一次 `SpiritBosses.py --source <只读来源根>`。此步骤仅补充 m9181 至 m9184 的四张原始回合头像，记录完整 SHA-256，保留现有 GUID。其余圆头像、立绘、骨骼、技能演出和待机挂点复用已导入的 `MonsterArt.json` 与明文时间轴。无骨骼名的单位相对特效挂 root，火焰待机末尾无来源帧不生成特效。四个变体的原始技能元数据另存 `sourceSkills`，当前技能详情只引用生效规则。后续执行 `MonsterAssets.Build` 和 `MonsterBattleAuthor.Generate`。

基础规则来源为 `Config/Monsters/SourceRules.json`。精灵主动技能数值取自已保存的明文每日怪物表，`SpiritBosses.json` 记录对应表的来源摘要，运行工具时只核对该摘要和已审核的原始身份。项目变体的取舍和独立预算见[配置文档](../../Config/Monsters/README.md#精灵首领与召唤)。修改技能标识或行为时同步检查中英文来源标记、实际召唤对象和中文说明。

## 基础素材与历史导入流程

`ImportMonsters.py` 读取 `Config/Monsters/Selection.json`，只转换所选原模型、图、头像、技能图和递归依赖。外部根通过 `--source` 或 `ASTRAL_SOURCE_ROOT` 传入并由 `SourceOrigins` 解析；原包只读。已有角色依赖按原来源身份、地址和 GUID 复用，新增内容归 CharacterPresentation 的独立 Monsters 目录，不写英雄白名单或场景。

```powershell
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/ImportMonsters.py --apply
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/CompileMonsters.py
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/CompileMonsters.py --check
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/CompileMonsters.py --presentation-only
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/TestImport.py
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/TestRules.py
.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Monsters/TestSourceSpine.py
```

最后一项需要显式配置原来源根，否则标记跳过。转换使用既有 CharacterAssets 工具环境，不在执行时安装依赖。SCSP 生成独立运行时描述文件与 `/json` 原骨骼数据，保留原 atlas 页名和动画；不能把原骨骼 JSON 当描述文件传入播放读取器。

原 `.atlas` 也可能只有另一文件名的一行别名。作者沿既有 `resolve_atlas` 递归解析并拒绝循环或越界，把真正页头和region写入该资产；来源身份、原别名SHA和依赖关系照常保留，已有路径、地址与meta GUID不变。不能把别名文本交给Spine解析器、跳过该技能或补造空region。`TestImport` 用原暗烛与暗魔法两组实际别名输出回归，Native预热仍需单独执行。

`CompileMonsters.py` 仅为明确可执行的源技能生成基础 `BattleMonsterCatalog.Data`。未知前置效果、被动、目标、状态或条件明确拒绝。基础素材候选只有通过项目版本的规则、文案与引用校验才能进入最终目录。旧导入时使用七档普通怪模板，当前最终目录改从独立召唤预算生成。

`AstralOath.Editor.MonsterAssets.Build` 在 Unity 将上述输出绑定为 `MonsterArtIndex`、模型、技能图、头像、原事件和用途独占的 V2 图集，供战斗及敌情详情共用；不编辑场景、预制或全局 collector。界面入口需引用实际 index 资产，不能以转换通过替代 Native 视觉和声音验收。

可出战怪物按来源表的 `face_id` 引用两种头像。速攻条和敌情使用 `face/<face_id>_s.png`，当前行动者的左下横图使用 `face/<face_id>_su.png`。导入时缺任一原图都会报错。更新战斗配置时，在 `MonsterAssets.Build` 之后执行 `AstralOath.Editor.MonsterBattleAuthor.Generate`，它按 `MonsterArt.json` 中的 `turnPortraitAddress` 将横图绑定到 `BattleMonsterAssets.asset`。同一角色外观的多种怪物共用同一张横图。

技能的 `relatedStatusIds` 来自原 `sk_eff_explain`，其状态类型、原图和出处由独立状态记录提供。中文状态文本复用已校验的本地化消息，同时保留原 JA 字段与显示来源，不在 Binder 中从数字 ID 拼图或猜文案。`--presentation-only` 只刷新 MonsterText 资产，不写根 Config 或战斗程序输出；相同文件内容不重写，避免无谓触发 Unity 导入。

普通原状态的持续回合数在作者与共享目录中统一限定为1..60，与执行器一致；61及更大值在开场消费前拒绝。召唤 rank 必须为已定义 MonsterRank，不能以可解析但未定义的枚举数字绕过目录检查。原攻击叠层的 turns 为叠层上限，不按普通状态持续时长修改。

原模型的 `model_opt` 是表现输入，不能只导SCSP就忽略原材质。当前严格支持 `dreamer_base` 的原opt双纹理合同：从源opt读shader与参数，保留opt／原fragment／纹理SHA，原mask的`.png`逻辑名解析为实际`.sct`。mask按SCT1/102无损解码、线性导入；整幅星空是Textures用途，不进入UI小图Atlas。`MonsterAssets` 生成借用模板材质，Core按player/page/blend克隆，普通无template路径不变；不能删掉原白色weapon遮罩或从颜色猜材质。

`idleAnimations` 和 `idleEffects` 来自原timeline的明确idle帧，保存原bone、offset、scale、sort及原CFX完整来源。依赖沿既有timeline闭包复用，不重复图片。运行端沿唯一ModelEffects owner消费原timeline，数组仅作声明和验源，不能再播第二次；关闭、换形态和退出idle清理。源导入与Shader GPU通过仍不等于Boss完整Native对图通过。

怪物纹理也复用 `WhitePmaRegions.json` 的原atlas区域登记及既有严格转换；当前仅新增 `spirit_dark_eff_idle.atlas/heal_glow`。原RGB565有27档而A8有214档，满足中性白PMA的RGB与alpha差≤7、通道差≤4等既有限制，按原alpha恢复白光RGB，消除Linear解预乘放大的等高环。原SCT只读、alpha与区外像素逐字节保留，旧meta/GUID不变；不扩大转换阈值、不调光圈alpha或骨架。
