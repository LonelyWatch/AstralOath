# 多段受击音效

2026-12-17，战斗、回放和技能预览。

## 对照依据

本机试听片段按原片、修改前、修改后排列，相邻片段留 400 毫秒静音。打开 [拉斯 S1](../../.artifacts/ImpactAudio/RasS1Compare.wav)、[梅赛德丝 S3](../../.artifacts/ImpactAudio/MercS3Compare.wav) 或 [海边的维尔萝娜 S3](../../.artifacts/ImpactAudio/BellonaCompare.wav)。原片身份和标记见 [VerifiedTags](../../.artifacts/SkillPolish/References/VerifiedTags.json)。原片发布日期和各段游戏速度未核实，未将剪辑时长当成原始演出时长。

| 原片 | 观察 | 声音证据 |
|---|---|---|
| V17 拉斯 S1，36.90 至 39.40 秒 | [38.63 秒显示两击](../../.artifacts/ImpactAudio/Ras.jpg) | 38.313、38.527 秒出现两次斩击匹配峰。 |
| V18 梅赛德丝 S3，22.50 至 28.60 秒 | [27.54 秒三靶合计 24 击](../../.artifacts/ImpactAudio/Merc.jpg) | 连击钝击波形在 26.629、26.907、27.163 秒有显著匹配峰。普通轮 31.40 至 37.65 秒也有同类音色。 |
| V16 海边的维尔萝娜 S3，585.69 至 594.03 秒 | 后半段水浪中能听清连续敲击。 | 从 591.91 秒起有多次连击钝击匹配峰。 |
| V16 查尔斯 S3，1053.02 至 1062.05 秒 | 连击轨随技能自身播放。 | 源图没有单独指定命中声。原技能事件已包含三种连击钝击样本。 |

V17、V18 视频流为有限范围、SMPTE 170M 矩阵、BT.709 传递、BT.470BG 原色。解码帧为有限范围、BT.470BG 矩阵、SMPTE 170M 传递、BT.470BG 原色，核对击数的图以 BT.601 系数从有限范围转为全范围。V16 为有限范围，矩阵、传递和原色均为 BT.709。音轨均为 AAC 44.1 kHz。以 48 kHz 采样，比较原片和现有 FMOD 库多次抽样的 200 毫秒窗口，见[相关性输出](../../.artifacts/ImpactAudio/Proof.txt)。音轨中有其他声音、压缩及随机变体，峰数不能直接充当命中段数。

## 修改与验证

旧逻辑只给史莱姆追加钝击，英雄每名目标只播首段的受击语音。新逻辑沿用技能图的 HIT 时间和 effect，同一时点多名目标共享一声，受击语音保留首段。生命损失和护盾吸收都可触发，持续扣血走原有独立反馈。已知斩击、钝击、连续钝击、穿刺直接使用现有 gerneal.bank 事件。没有独立映射的命中保留原技能音轨，不给治疗或内置音效统一叠钝击。音效沿用战斗音量和播放所有者，回放重定位会停止播放并清空段序号。

以实际 BattleVoice 和 FmodCharacterAudioService 加载项目声库，按 Unity 采样的命中时点驱动，录制 FMOD 2.03.15 主混音 DSP。对照[修改前](../../.artifacts/ImpactAudio/Before.jsonl)及[修改后](../../.artifacts/ImpactAudio/After.jsonl)，拉斯 S1、S2、S3 各新增 2、3、5 声，梅赛德丝 S3 新增 8 声，海边的维尔萝娜 S3 新增 10 声，残影的菲奥雷托 S3 后三段新增 3 声，查尔斯 S3 未重复追加。靶子未配置受击台词。片段为离线 DSP 实录，保留原有随机台词和音色，未对齐每条随机分支。没有录制设备扬声器，也未对所有角色逐段试听。

Unity PlayMode 的两条拉斯用例在旧版首击均少一声，见 [TowerAudioRed](../../.artifacts/ReplayDec17/Runs/TowerAudioRed/Tests.xml)。修复后，拉斯两击、全体五段、同段去重与回放停止清理、史莱姆护盾完全吸收这四项均通过，见 [FocusRed 中对应的四条用例](../../.artifacts/ReplayDec17/Runs/FocusRed/Tests.xml)。其余用例单独判定。技能预览器未单独录制整场输出。
