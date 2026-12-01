# 人物亮度、等级徽章与统一命名实施计划

> 执行方式：按现有主工作区分工，先保留失败回归再修改；只有协调者生成资源、操作 Git 和构建。

目标：人物保持原色，只脚部沿原图渐暗；已有通用等级徽章统一缩放且色底对框；项目自有文件、资源、目录和场景/预制节点符合 PascalCase、无空格、20字符以内。

范围依据：12月2日用户三张截图及命名指令；用户确认不改 C#、协议、配置字段。最新源码基线 f66d6a08；上一候选 b60 已构建，但含本轮发现的问题、尚未签名/分发，不能拿它作修后证据。

## 分工与顺序

- [x] 根协调者：逐图查看用户原片/项目对照，写人物原色 Show/Tick/Zoom 失败测试；修 Home/HeroRosterPortrait 与 HeroGrowth 生成入口。
- [x] 徽章代理：只负责 HeroAvatar 生成器与独立徽章来源测试；复用现有 HeroLevelBadge/AuthoredHeightLayout，不新增重复业务控件。
- [x] 来源代理：只读核对 hero_detail_base/_grow_s_bottom 与 unit_up 独立遮罩，记录准确原图/位置/大小/层级及共享入口边界。
- [x] 审计代理：只读生成全项目文件/目录、6459节点及引用清单，不抢先更名。
- [ ] 命名工具代理：Tools/Naming/Names.mjs、Tests/Naming/Names.test.mjs 的纯函数失败测试、扫描/映射/显式应用安全入口，不自动执行迁移。
- [ ] 协调者：先生成并回归人物/徽章，重拍原片/修前/修后；再按文件类别执行有引用校验的命名映射，保留同名类型/引擎/第三方身份清单。
- [ ] 同步导入器/生成器、加载路径、层级查询与文档；核对 GUID/BindingMap/资源地址；在相同页面验证尺寸/亮度及加载与交互。
- [ ] 新候选与签名内容必须对应最终源码和资源，补截图报告、真实结果与未完成项；node Tools/check-docs.mjs --staged 后中文提交并推送 main。

## 已知事实与风险

## 12月2日实施回执

- 人物原色失败回归1项确认旧顶点约0.17；修后人物/徽章图形6/6、徽章与数字布局41/41通过。原片与新图已实际查看，法阵相位亮度仍有差异，不作整页逐像素一致结论。
- 通用提示按11月28日20.817–22.546秒原片拟合：0.25秒上浮、1秒停留、0.5秒原地淡出；原版baloon_message与已采用UiBlocked的PCM样本相同。7项动画/音效租约及取消测试通过，实际听验未完成；受控8帧和最终Player保存操作另验。
- SourceAssetKey/AssetNamePaths/NodeLabel独立桥接59/59通过；单文本Player验证3项先红后绿；运行时Resources反向标签6项先红后绿，连同资源身份共42/42通过。真实三张表先红3/3，导入后的全量数据校验待集中运行。
- 普通主工程Ctrl+P已实际经过登录、游戏资源加载到Home签到。退出时发现MerurinClaimEffect已销毁引用及EditMode Destroy；两项先红后绿。另指针缓存与15项路径边界先红16项，薄wrapper首次编译缺Scene重载，已补并重跑；不将编译失败算测试结果。
- 语义工具已在主工程应用268个C#文件、1440处节点边界；119个生产/Editor警告另逐项复核，7组身份依赖已人工适配。160项测试语义警告仍待后续实际回归和复核。
- 主工程58个场景/预制中的4808个节点已实际更名，保留GUID、fileID、BindingMap key及variant引用；60个virtual variant目标逐条追溯并保存XOR解析证据。文件/目录物理迁移尚未应用，不能称全项目命名完成。
- `Config/NameMap.json`、SourceKeys和NodeLabels已纳入主工程。当前路径表登记的是审查中的最终目标，资源物理移动前禁止重跑依赖新路径的生成器。后续须保持原身份登记，不能用迁移后空diff覆盖它。

非C#工具、README/接口、脚本引用和资源收集闭包正在同步；最终截图、签名包、普通Editor和Player启动须对应最终源版本。目前已分发仍为R59，旧b60未分发候选不可交付。新的设计边界见[ADR018](../Architecture/Adr/ResourceNaming.md)。

## 初始调查

人物 Mesh 首个顶点原色(1,1,1,1)，加法阵后实际约(.17,.17,.17,1)，其来源 ShadeGrowthActor 将低半部压至.11；原脚部是独立20×113原图，pos(640,0)、scale(90,-1.67)、alpha204。Arena/_grow_s.png逐RGBA等于原图；Home/SourceShadows版本有覆盖率改写，不混用。

等级共享徽章旧版图片随根锚点变大、文本保持固定字号；又误用战场hp_bar的.53/8，而头像mob_icon为.55/7.7、色底相对框(-.99,+1)。12项首红包含8项真实几何失败和1项假消费者失败；删去不含徽章的ArenaDirectory测试，原回执保留。

初始命名审计：11460逻辑文件中10638有至少一项词法问题，6459节点记录中4812有问题。326个C#主类型文件段超过20，与用户“不改符号”和现有文件/类型一致规则冲突，明确保留而不擅改类型。包/引擎保留、第三方和原Spine/粒子内部名也不得盲改。全量机器清单在 .artifacts/naming-audit/Inventory.json，不能用一个正则批量替换所有字符串而误改字段、文案或原身份。

## 已应用Assets文件批次

2026-12-02主工程实际移动9694资源文件及11285个meta，1591目录；MoveNames journal Stagee773b799a4ce485696250571aa8df746逐项复验SHA/GUID通过。SourceKeys保留7865个原身份，节点表3579条和精确保留名单随实际源导入；白字字体物理名WhiteDigits，原source key EquipmentEnhancementDigits保留。

原资源表与路径表完整数据52/52、运行时源标签及资源身份42/42、路径/指针/Player字体检查最终19/19通过。第一次pointer夹具未注册EventSystem，随后保留该失败、显式注册，在mirror旧条件取得pointer.Reset真实NRE，再恢复修复并19绿；不把初始夹具失败当生产证明。

镜像Prepare会保留Windows大小写旧拼写及空旧目录，已在隔离Assets内按主工程精确拼写修正；首次迁移后编译暴露包装API缺失/嵌套File阴影等10处错误，保留MigratedCompile1.log，补齐后集中重验。主工程未因此改GUID或吞掉错误。NonAssets文件/工具闭包、生成器重跑、截图与签名包仍未完成。


## 2026-12-02 收尾实测

- 字体子资源显示名已更新为 WhiteDigits / HeroLevelDigits 及对应 Mat / Atlas。原 Source key、字形、子资源 fileID 和 GUID 保留。SourceRefTests 的隔离资源表随新物理字体标签补真实 alias：迁移复验原 1 项有效字体反证失败，补夹具后 19/19；没有放宽 Player 检查。
- 新资源命名下英雄入口、三个长按提示、三个强化选中与刻印板 6/6，原始截图为 `.artifacts/hero-ui-followup/MigratedUi`。Root 实际逐图核对人物亮度、技能图与选中、长按提示中线、两入口侧栏及按板状态。账号/英雄和法阵相位不同，不作整图像素相等声明。
- 竞技场真实页面回归 5/5，普通头像与双方布阵标记已实拍于 `BadgePages`。首轮旧测试仍取已移除的 tens Image；改为单 GameText、权威关卡等级、只含一文本的断言。随后 SearchPanel 因共用淡出未完成而触发即时关闭旧断言，保留失败回执并增加 1 秒上限等待，最终关闭断言仍保留。不是删断言换绿。
- 通用提示已承担弹出音，删除 ArenaRoom / Directory / PasswordEntry / CreateRoom 六处同事件重复 Blocked 播放，正常按键音不受影响。新增父 Token 单独取消的回归，真实红态 ParentCancelRed.xml 为提示仍可见，后续需通过清理修复复验。
- 两个代表 importer 在隔离工程实际重生成并 --check：11 张背包原图与护盾完整资源闭包通过；纹理/Spine/atlas/meta GUID 字节差 0。390 装备 profile、459 概率结果重生成，服务端数值生成源码字节相等。来源 manifest 路径与转换器 SHA 随工具最终版本同步。
- 清除未运行的旧 UnityWindows/Library 可重建缓存，保留其 Assets/Bundles、报告与已分发包；清理目标严格位于主工作区，实际进程仅 UnityHub serve，D 盘可用空间恢复约 23 GB。不是删除当前 UnityProject 的验证缓存。

NonAssets 已实际应用：460文件、49 meta、17目录，journal Stageb34b44bfc9f04acbb070cb7fb94f4b0c。当前 PathMoves 同批合并自新快照，且实际计划与已审 FullNameMap 的目标逐项相同；7865 原资源身份、3579 节点映射未用空的新扫描覆盖。首次生成合并候选时 Python 默认 GBK 读 UTF-8 失败，随后执行器仍完成自有 SHA/GUID 预检的移动；Root 随即以显式 UTF-8 重建并核对全批目标，再同步表，未把前置合并失败记为通过。Package/Host 五份保留提案按 before/after SHA 检查后应用。现行 README/手册、CI 与三处 MSBuild 直接引用补齐，历史已发生命令不倒改；当前静态未解析项目源链接为 0。

提示父取消修复已实际跑出 8 通过、0 失败，另 1 可选录帧因无 env 跳过，Invoker 对总体 Skipped 严格报错，不写作整套 9/9。旧 8 帧原收据保留；后续另目录重采再确认整套。圆按钮原版 CSB 读取确认近黑描边 RGB26、1px、无 shadow；当前用了白描边材质，新增真红 CaptionRed.xml 对实际255失败，计划仅改独立 RoundCaption 材质和共用 RoundActionButton，不改消息框确认按钮原有白描边。

新母包首轮构建真实失败于YooAsset已有序列化CollectPath（demo-config.json等），此前Editor薄边界和JSON引用审计不能覆盖第三方Setting内部字符串。新增真实7416收集器原生路径/GUID对照：14项13过1失败，聚合14607路径/双向GUID差异；12个真实资产地址及Setting存在性通过。随后仅映射7378条CollectPath字段，不改GUID、规则、分组、标签及其它字节。修后运行和重构建继续记录，不以Editor UI通过掩盖包构建失败。

签名链实际第二次排错：自动路径适配的五处裸静态参数未加括号，PowerShell传入了literal方法名。五处仅补表达式括号，实产片段/mini payload签名与验签共8/8；全Tools AST 893个Resolve调用，裸静态残留0。旧母包5e81b0c7随后确实签出content60，但普通Editor停Play新发现RT解绑顺序错误，两项Unity真红后修复，故5e81候选从未分发且不能当最终版本。正式工具R60已安装至Tools/LocalPlay，26/26无外部副作用回归在真实源码位置重跑通过，真正DB/进程切换尚未开始。
