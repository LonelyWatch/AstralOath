# 梅露铃签到领奖动效

11 月 29 日原片《Screenrecorder-2026-11-29-11-20-15-386.mp4》约 6.6 秒淡入签到面板，当日方格先发光，再出现大范围的金白闪光、放射线和星粒。约 8 秒可看到已领取的勾。原片未显示客户端发布日期和录制倍速。[领取连续帧](../../.artifacts/attendance-visual/burst.jpg)

`ImportClaimEffect.py` 仅读取外部原包中 `effect/ui_calendar_eff.cfx` 引用的 Spine、页面纹理和粒子文件。原片中光效的原点落在当天奖励图标中心。格框原始宽度由 `icon_g3` 附件的 120 像素和 2.24 倍缩放确定，Unity 按奖励格实际宽度同比缩放各层。

- Spine 通过工程已有的 2.1 运行时按 30 FPS 取样，原始八层使用加法混合。
- CFX 中粒子延迟 467 毫秒，共有两组半径模式爆发和一组受重力影响的持续发射，使用原包 `particle/zodiac_star1.sct`。采样采用固定随机种子，原录屏每一颗星的随机位置不保证相同。
- 输出 `ui_calendar_eff.png` 打包原始纹理，`ui_calendar_eff.bytes` 保存每帧四边形、纹理区及颜色。CanvasRenderer 使用通用 SourceAdditive 着色器，独立材质 `MerurinClaimLight` 按日历纸张在显示空间中的亮度换算加色增量。原片 00:07.03 的领奖中心接近白色，边缘保留金色。同一 Unity 渲染帧开关动效可验证当日奖励格的像素亮度差。

安装工程已有的角色资源 Python 环境后，在仓库根目录执行：

```powershell
. .\Tools\ProjectEnvironment.ps1
Initialize-AstralProjectEnvironment -RepositoryRoot (Get-Location).Path
& .\.tools\character-assets\Scripts\python.exe Tools/Attendance/ImportClaimEffect.py
```

然后执行 Unity 编辑器生成入口 `AstralOath.Editor.ArenaUiBuilder.GenerateMerurinAttendancePresentation`。领取、跨日、库存和审计由服务端处理。[配置表](../../Config/Attendance/README.md)

英雄养成结果光的离线导入器 `Tools/Arena/ImportPromotionTitle.py` 复用这里的 `encode_quads` 二进制格式，可显式提供多种粒子纹理、前后层次和轨迹采样函数。原签到调用的默认参数保持原顺序与轨迹；R58 在内存重新编码，现有 PNG 与动画数据均逐字节一致。结果光按原 Spine 3.8 运行库取样，Unity 端仍由同一 Canvas 播放器处理；日历使用默认白色，结果光使用独立实例色，不改共享材质。
