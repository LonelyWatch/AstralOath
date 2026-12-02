# 背包与邮件原片复核

本轮依据用户提供的 Original.mp4，实际查看173.3秒邮件、177.4秒批领奖励、181.4秒物品提示、197.5秒装备、201.6秒推荐整理、209.66秒神器、213.7秒材料。原帧在 `.artifacts/entry-filter-review/Native`；有效画幅2464×1200，左144像素是录屏黑边。原片发布日期、客户端版本、可见倍速未确认，不由文件日期推断。

## 已确证的邮件差异

原片177.4秒六项奖励是三列两行，旧 `MailWindowBinder.PresentRewards` 用七列布局，六项实际成一行。列表附件和奖励数量应水平居中，旧附件为BottomRight。原173.3秒钱包有旗帜/行动力/金币/天空石，原客户端摘要已有flags/flagCap，旧页面漏显示旗帜。

协调者真实运行 `.artifacts/entry-filter-review/MailRedNoticeGreen.xml`，这三项均失败后才实施。修正位于 `ArenaUiBuilder.Mail.cs` 和 `MailWindowBinder.cs`：嵌套共用TopBarToken，继续消费同一实时权威摘要；数量水平居中；奖励三列布局。没有新增奖励写入。修后联合绿灯、当前实际截图和原生包由协调者执行，这份源码复核不替代它们。

## 当前背包代码已具备的行为

材料网格已为八列，数量由当前玩家growth-bag回执的正数items生成，按material/tool及分类过滤。神器页面已有ArtifactBag顶栏模式及materials.powder实时余额，不应再因旧截图认定缺失。`HeroInventoryOnlineTests.BagPotions`新增只读7868夹具抓取Equipment/Artifacts/Materials/Tools四页，并核前后装备/神器ID及材料数量未变化；空库存应拍真实空页，不补造资产。

首张名为01-equipment-current的旧捕获实际停在英雄装备配置tab，经实际观看发现后已修夹具先点击tabEquipment。该旧图不能当装备库存的最终对照。四页新抓图仍待协调者执行，再判断实际比例、长数量、文本和选中样式；不能只据布局常量宣布相符。

## 推荐整理的原始依据与边界

201.6秒原片为三张装备详情卡，每卡显示实际品级、强化、主副属性、分数和套装；下方有出售、萃取、保留，底部有省略确认、刷新、关闭。最小原布局是只读 `wnd/inventory_autosel_list_select.csb` 与 `wnd/item_detail_sub_auto.csb`。前者1280×720，原框1040×670、顶y695、两个竖分隔x485/x800，三列容器；后者310×480，明确含btn_delete/btn_extract/btn_maintain。卡片和框应复用现有装备控件/原图及通用弹板淡入，不能以角色装备管理页冒充推荐整理。

再次查看201.6原帧确认它属于装备tab的推荐整理，不是213.7材料tab的「整理」。本片材料整理未打开，不能把装备三卡接到材料整理入口。ChoicePopup仅能复用外框、遮罩和面内点击保护；每列仍需完整EquipmentItemCard、属性行、分数/套装和只读禁用动作，不能以三张缩略图代表原可见页面。当前隔离7868账号没有装备，实际只读入口应呈真实空态；三卡照片如用内存显示夹具，须与真实库存捕获分开标注。

原 `text.zhs` 明确：一次显示三个推荐整理装备；保留排除90天；锁定/配戴装备需先解除后操作；无可显示项每日重置。这些是原源文案事实。具体源文案、66行 `equip_cleanup_stat_norm`、6行 `equip_cleanup_predict_config`、CSB字段和模型元数据保存在 `.artifacts/entry-filter-review/BagSource`，D:/sevenepic全程只读，没有导入整包。

推荐本身不是随机阵列或单一装备评分阈值：原 `tflite/equip_cleanup` 有enh0..enh4、enh5_etc、enh5_sp七模型，17至22个命名输入、87至90个算子、两个输出。输入含副属性类型/值/强化次数、速度、部位、品级、攻防比例、百分比比例、Gini等。原表提供p1/p99及model_max/target_max，但尚未确认源客户端输入编码、预处理及两个输出的决策阈值。不能把自定排序声明为原规则。

本轮由协调者决定维持视觉核验边界：可按原三卡布局查看实际持有装备；未接入原推荐推理/权威出售/萃取/保留事务时，对应能力明确禁用，不客户端删除，不伪造90天状态。若当前入口尚未实现则保持禁用，不能设置一个有按压反馈却无功能的假入口。下一步需要源预处理/推理调用依据、服务端候选与retainUntil数据模型、并发/幂等/钱包和审计同事务，以及规则表/初始化/协议/测试同批完成；本轮不临时新增ML原生依赖或保留事务。

当前本文件仅记录已核依据、修复范围和未完成项，不表述推荐整理功能已交付。此调查没有新增音效；邮件既有音效/奖励粒子仍需协调者实际试听和本轮视听对照。

## 本轮新鲜回归与金币图根因

UiLayoutFinal.xml实际13/13通过，其中三种数量148,490,421、int.MaxValue、long.MaxValue的单行/全部字符/textBounds回归均通过；这是实际预制字体几何验证，不能替代原生每种数量照片。当前count实例保持居中，启用单行字号收缩，其他装备主属性实例不改。

本轮真实只读7868 GET及BagIconDiagnostics已确认金币icon就是token_gold、quantity100000，客户端新生成池只有18节点、不含TokenGold，detailSprite=null且enabled=false。根因是FindRewardIcon仍以旧token_gold物理名调用FindAssets，而文件已规范为TokenGold，导致重新生成的AttendanceArt.icons为空；不是玩家数据错误。直接lookup+五currency池断言已在MailCurrencyRed中真实失败后才修canonical LabelFor搜索与原SourceID过滤，同时让GrowthBag的五种已支持货币显式查图，不依赖另一可选SO是否填充。应先重新生成AttendanceArt，再生成HeroInventory；最终截图仍待协调者重拍，不把main旧预制曾有Gold当作这次生成正确。

12月2日13:54的新抓图已实际复看：03-materials-current左物品及右详情两处金币均恢复，数量100,000居中，真实只读回执不变。MailCurrencyGreen/EditMode.xml实际17/17通过，包含源身份lookup、五币池、三种大数量、邮件布局/余额与新横板字段；这不是服务端领取或原生包的全流程证明。

07-mail-six-rewards的新图已修正物品比例、行间留白和白条亮度，但再次与177.4秒原片自检发现关闭提示过暗，不能标整页相符。相同2464有效画幅的文字区域，原片最亮RGB176/185/202，当前104/111/128；箭头原117/138/159，当前31/59/99，原始统计在MailClosePixels.json。原CSB两者白色alpha102仍正确，额外MailClose FaceColor alpha约0.332及白箭头套深色SourceOverlay造成额外压暗；MailCloseRed/EditMode.xml两项实际失败后已恢复faceAlpha1和白箭头普通UI材质。尚未重拍验证前保留视觉差异，不把字段修正直接写成相符。
