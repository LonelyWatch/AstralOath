# 2026-12-10 养成、GM、随机语音与立绘清晰度

本轮在 `main`、修前基线 `802bf1ae3ad2775f569b504c86811eed9bea4f59` 上修订源码。按用户要求不打包、不关机；R70 的已分发内容没有被替换。未使用另一个聊天的工程或协作窗口。下方截图和运行记录对应本轮文件 SHA，完整文件清单随最终收据保存在 `.artifacts/Dec10UiReview/`。

## 立绘清晰度与渲染方案

依据是用户提供的执行官维德瑞 `c2007` 截图，以及当前 `HeroRosterPortrait` 的真实骨骼、图集和取样路径。播放器先画骨骼网格，再由独立相机画入 RenderTexture，UGUI RawImage 显示结果；没有额外导出或保存一套动画。RenderTexture 有显存和绘制成本，当前项目保留该方案以沿用既有 UI 层级、裁切和场景所有权，不另做一套 Canvas 骨骼适配。

修前 `c2007` 的 888×1032 源图在实际 D3D11 导入为 DXT5。435,398 个可见像素中，234,969 个 RGBA 与原图不同，40,719 个 alpha 受损；同一图改为 RGBA32 后，可见 RGBA 与 alpha 均零差异。不是提高 RenderTexture 分辨率或锐化得到的结果。[原始测量](../../.artifacts/PortraitClarity/VisiblePixels.json)

通用导入规则覆盖所有角色立绘的原路径与 PascalCase 路径；150 张中只有 30 张保存设置需要变更。仅修改 Standalone 的格式与压缩字段，全部 GUID、其他平台、骨骼、atlas、原 PNG 及其他字节保持。若这 30 张同时驻留，理论未压缩纹理开销合计约增加 86.29 MiB；页面仍按原资源作用域加载和释放，不新增全员预载。[逐项收据](../../.artifacts/PortraitClarity/MetadataReceipt.json) · [独立审查](../../.artifacts/PortraitClarity/IndependentReview.json)

实际使用生产 `HeroRosterPortrait`、同一原骨骼、同一 1173×760 离屏视口、idle +0.75 秒对照，已查看两张图。它是隔离人物夹具，不是完整养成页面截图；首次脚本程序集位置错误和第二次误用 skeleton 描述文件的设置失败日志均保留，没有算成产品失败。

![修改前人物](../../.artifacts/PortraitClarity/Rendered/Before/Portrait.png)

![修改后人物](../../.artifacts/PortraitClarity/Rendered/After/Portrait.png)

源图仍为 888×1032，无法凭导入设置产生源图没有的细节。Android 及 Native Player 效果本轮未验。

## 养成数字与提示暗底

实际查看已归档原片 02:04 企鹅页、02:16 升等结果、02:42.600 升星预览、02:45.500 升星结果，并核源 `unit_level_up` 与 `dlg_promote_levelup` 字段。录像发布日期、可见倍速未确认；原片 50→60 与测试输入 40→50 不同，只比较样式和布局，不称逐像素还原。[原片与前后图录](../../.artifacts/GrowthNumbers/Report.html)

等级／上限／增量复用已有艺术数字，`Lv.` 复用原图。预览战力使用原白色细描边，普通属性按源黑色细描边；成功页的新数值保留源无描边。新增 `TrainingShade` 使用原 `SourceShadows/Grow`，位于人物之后、材料与提示之前。宽屏和窄屏局部字号适配避免结果战力省略。

实际最终 10/10 通过，包含产品断言、三个比例的保存预制 GPU 夹具与作者重复生成幂等。6,756 个旧对象 ID、全部旧矩形和 meta 保留；未修改用户字体资产。图中没有注入角色／材料图片及服务器，窄训练夹具仍有修前已有布局重叠，不能称完整养成页面通过。[保存字段保全](../../.artifacts/GrowthNumbers/PrefabPreservationFinal.json)

## GM 通用下拉与加减

按用户的 GM 截图和明确交互需求实现；GM 是项目调试界面，不声称有原游戏 GM 参考。12 个选择入口、13 个数值入口真实嵌套两份 Common 预制 GUID，不是复制出 25 套控件。

选项可直接选择并滚动，外侧点击关闭且 raycast 不穿透。数值保留手输、失焦限值、左右减加与请求锁定；依赖选择保留仍合法的输入和滚动位置。90 级强化固定 +15，副属性排重。原 787 个序列化文档、139 个布局矩形、旧 ID 与 meta 保全。[采用收据](../../.artifacts/GmControls/PrefabAdoption.json)

已实际取得并修复三类失败：非整除 step 端点空转、父 scope 取消后仍提交、恢复焦点导致 Dispose 重入。控件回调检查取消和关闭状态，恢复焦点前先清自己的焦点引用。独立审查的两项发现及修复证据均保留。[取消／焦点回执](../../.artifacts/GmControls/CancelReceipt.json)

最终资源的 1920×1080 和 1440×1080 四张图已查看。旧布局／邮件 Edit 12/12，控件最终取消／焦点专测 4/4。最后同步最终源码的组合 Play 14/14（GM 11、语音 3），Edit 20/20（成长数字 8、旧 GM 布局／邮件 12），另三例真实立绘导入 3/3；均零跳过。没有调用真实锻造 POST 或发道具。

![GM 下拉](../../.artifacts/GmControls/AfterReviewed/1440x1080GradeDropdown.png)

![GM 数值](../../.artifacts/GmControls/AfterReviewed/1920x1080ForgeSteppers.png)

## 萝菲 S3 随机台词

原事件有两套各含两段的日文台词。修前每轮新建原生音频系统，默认种子使其反复选中第一套；同一系统连续播能选择两套。修订为每个新预览生成局部非零种子，让原事件选完整台词组，保留原先后时刻；不随机拼接句子，不消耗 Unity 全局 Random。暂停／继续保持同轮选择，普通战斗和回放仍用默认零种子。

生产服务原生探针真实 2 fail→4/4，默认 0/0 与受控 1/5 均核完整回调、DSP、暂停和释放。永久 Unity 三例也实际通过。凯隆三组的扩展测量证明选择通用，但其旧事件在 15 秒未自动结束的记录保留，不称该角色完整生命周期通过。[生产服务回执](../../.artifacts/SummonVoice/ProductProbe/Completion.json)

[实际生产预览录音](../../.artifacts/SummonVoice/ProductProbe/Listening/PreviewTake2.wav) 是源音效加完整第二组日文台词，未剪辑拼接。当前工具未完成主观试听，不把 NOSOUND、回调或波形作为听感验收。Bootstrap 新初始化重载属于 AOT 输入，未来分发必须匹配新母包；本轮未打包。

## 成长动画与音效核对

现有音效 GUID／文件 SHA 与原事件清单一致，未发现替换原音效或重写动画的依据。花升星沿用原 intro／金托／亮环，+1.230 秒压暗、+1.270 秒进入结果；企鹅升级为独立短结果路径。

真实生产 Binder 的冷／暖两类共四个呈现样本已运行，无 API／DB 消费。实际 AudioListener 48k 双声道录音与原音 PCM 相关系数 0.999999889；冷／暖首个正 sample 约 27.58–39.53 ms，未复现稳定的冷首播错位。[实际运行收据](../../.artifacts/GrowthMotion/Completion.json)

[花升星观察视频](../../.artifacts/GrowthMotion/Run2/promoteCold/Observed.mp4) · [企鹅升级观察视频](../../.artifacts/GrowthMotion/Run2/levelWarm/Observed.mp4)。视频由 12 张真实帧按原采样间距合成、同起点配真实录音，不是连续 60 fps 录屏；使用夹具状态和文案占位，不能验收完整养成提交流程。当前人物、法阵、金托和结果截图已查看；主观音色／音量试听、整页连续动画及 Native 仍未验收。相关原片与历史差异保留，不以本次静态截图抹去。

## 文件与发布边界

新增 Common 两控件的 View／Binder／预制、两个窄预制作者及成长数字测试；修改 GM 消费、养成数字显示、音频预览所有权、纹理导入规则与 30 份 meta，以及对应模块 README。没有修改协议、配置字段、战斗结算、原音效、原动画或用户六份资源 WIP。准确路径与源 SHA 见 `.artifacts/Dec10UiReview/Files.json`，测试命令／XML、提交身份及发布边界见同目录 `Completion.json`。

本轮仅源码和隔离 Editor／原生音频验证，未构建或分发 Player。文档中所有“通过”均限定上述入口与版本；真实账号扣材、完整养成页面、人工听感及最终 Native 需要在后续用户要求打包时分开验收。

隔离图形工程按当时工作区的必要资源引用闭包准备；六份已有字体／材质／导入 WIP 保留在工作区，未混入本次提交。它不是全量干净提交树的 Player 验收，后续打包必须从提交对象重新冻结资源输入。最终 XML 为 `.artifacts/Dec10Play.xml`、`.artifacts/Dec10Edit.xml` 和 `.artifacts/PortraitClarity/ImportGreen.xml`。
