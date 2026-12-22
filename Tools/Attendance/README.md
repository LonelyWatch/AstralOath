# 签到原音与奖励横板来源

物品底框由 `RookieArt.py` 的 `SHARED` 映射到已有图片。1 级保留背包的原图，2 至 5 级复用 Common 的 `Textures/ItemCard`。签到图集不再单独收集这些底框。

## 萌新签到

`RookieArt.py --video <本地录屏路径> --check` 对比已有素材和签到专属资源的字节。去掉 `--check` 只补缺失文件。用 `--paths` 指定工作区 `.artifacts` 内的 JSON 可输出映射。来源根沿用 `ASTRAL_SOURCE_ROOT`。

指定用户提供的 `2026-12-10 21-55-49.mp4`。先检查 2348 × 1320、有限范围及 BT.709 标记。第 850 秒画面中只取简体中文静态横幅字样所在的窄条，保留原背景含文字的区域对齐关系。格子、奖励说明、活动规则、盖章和按钮均由预制与绑定代码绘制。图标和装饰来自登记的本地来源。生成 Unity 资源时运行 `ArenaUiBuilder.GenerateRookie`。

所有外部来源只读，输出只在 D 盘工作区。先初始化 `Tools/ProjectEnvironment.ps1`；工具使用 `.tools/dotnet` 的 .NET 10，原生工具构建缓存统一在 `.artifacts/attendance-audio/Build`，不需要打开 Unity、播放服务端逻辑或启动数据库。

```powershell
. Tools/ProjectEnvironment.ps1
Initialize-AstralProjectEnvironment -RepositoryRoot (Get-Location).Path
.tools/character-assets/Scripts/python.exe Tools/Attendance/ImportAudio.py --capture
.tools/character-assets/Scripts/python.exe Tools/Attendance/ImportAudio.py --check
.tools/character-assets/Scripts/python.exe Tests/Attendance/ImportAudioTests.py -v
.tools/character-assets/Scripts/python.exe Tools/Attendance/ImportNotice.py --check
```

`ImportAudio.py` 的默认来源为逻辑来源 `SevenEpicRaw/sound`，通过 `Config/SourceOrigins.json` 和 `ASTRAL_SOURCE_ROOT` 解析；显式 `--source` 仍直接指 sound 根。领取事件 `event:/effect/ui_calendar_eff` 的事件级离线捕获曾输出静音，不能把这个 WAV 当作成功素材。永久 `BankSample` 小工具严格核对 FSB5 表界、UTF-8 名称、原索引734、FMOD原生 subsound 数量及返回名 `se_ui_calendar_eff`，再解码该原样本；随后只提取四个真实有效 cue 区域，保留10毫秒前沿和20毫秒尾沿。音频包含原效应，不另外响度归一化。

日语语音复用既有 `Tools/Summon/AudioProbe`，四个 `event:/voc/npc/meruring_in_1..4` 分别核对原 GUID，程序音以 `voc.event|ja/voc1.audio_ja` 原 bank 解码，将同一key的 `(zhs)` 程序节点显式指向已选日语样本。原 GUI/DLL 路径、bankSHA、GUID、样本索引、trim帧范围和实际输出SHA在产品 `SourceManifest.json` 保存；没有 bank 随产品导入。影片与这四句的相关性不足以确认当时哪一句，不能称“完全对上原片语音”。

新产品仅包含 Home/Res/Sounds/Attendance 的四个 `CalendarClaim` 和四个 `MerurinVoice` PCM WAV。`--check` 用捕获缓存重新裁切并核查原银行哈希和产品字节；不会再次捕获或改变随机原事件。重新提供 `--capture` 才生成新的原生捕获。缓存丢失时需要重新捕获，不能偷偷用其它提示音补位。

View 不发奖励。`MerurinAttendanceBinder` 只依据调用者已提交的 `newlyClaimed` 状态播放领取cue，重复打开只问候；本轮使用本地独立随机源选择候选，原片并未证明选句策略。语音语言读取 `ILocaleService.VoiceLocale`，不读取中文UI语言；当前导入目录只含 `ja`。范围关闭和父取消都通过共用 `UiAudioPlayback.OneShots` 淡退，取消的异步等待回到 Unity 上下文才操作对象。

`ImportNotice.py` 仅导入 `friend_calculate.csb` 使用的 `renew_popup_bg_2_alpha` 原横板，capInsets为0/30/256/350，对应0/30/0/30边框。21.520秒原片是友情点结果的内容，通用控件仅承载调用方传入的真实显示数据；不新增友情点后台，不默认填入原片+11。181.400秒是已有物品详情pop，继续复用 `ItemTooltipBinder`。旧FeatureNotice的不同框/高度不被这张图覆盖。

实际回执在 `.artifacts/attendance-audio`：导入器初始5项红→5项绿；原生捕获、元数据、WaveformChecks、最终 `--check` 均分别保存。Unity字段/波形/生命周期、最终界面、实际听验及发布包身份由协调者的集中回归和交付报告记录，工具通过不等于这些步骤已经通过。

## 来源根配置

所有默认来源由 `Tools/SourceOrigins.py` 读取 `Config/SourceOrigins.json` 与 `ASTRAL_SOURCE_ROOT`。`ImportClaimEffect.py --source` 直接指原始资源根，省略时解析 `SevenEpicRaw`；`ImportNotice.py` 解析该来源中的单张既有横板。来源解析在实际读源前执行，模块导入和 `--help` 不依赖外部来源；缺少配置时拒绝捕获或写出，不回退到固定本机目录。
