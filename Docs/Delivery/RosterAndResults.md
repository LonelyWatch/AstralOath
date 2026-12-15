# 英雄栏滚动与召唤结果详情

## 英雄栏

打开英雄页，选择列表中部的英雄，向上、向下缓慢拖动，再快速滑动并放手。焦点上方最多两张卡，搜索区下方不露第三张卡的数字和星级。滚动中，仍留在屏内的同一实例保持头像和卡片。停稳时只选中一个实例。同名英雄按持有实例区分。

从背包打开排在末位的装备穿戴者，往回滚动，然后展开四列并跨行滚动。展开后所有卡片恢复不透明和可点击。切回侧栏时保留选中实例。

原先每次首行变化都会把其后的英雄依次分配到别的卡片上。头像按角色异步读取，换绑时会先清掉上一张图。现在 [HeroInventoryBinder](../../Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.cs) 按绝对位置循环使用卡片，预留一屏和缓冲行，滚动不重复绑定重叠实例。刷新数据时仍重绘名称、战力和选中状态。

## 召唤结果

从主页或“更多”进入召唤。单抽、十连和找回记录都使用同一结果卡。点英雄检查姓名、立绘与技能，点神器检查名称、卡面与效果。关闭后检查原卡顺序、消耗货币和价格，再点“再召唤一次”核对报价。

[召唤窗口](../../Assets/Game/Modules/Summon/Scripts/SummonWindowBinder.cs) 把奖励类型与模板 ID 传给 [启动导航](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.cs) 的通用信息窗。结果卡已移除重复翻牌分支。正常入手演出和月光池放大镜仍可用。首次读取卡池失败时，隐藏活动倒计时，禁止在无有效卡池时抽取。

## 复验

- 在 Unity PlayMode 运行 [RosterScrollTests](../../Assets/Game/Tests/PlayMode/RosterScrollTests.cs)。在 Canvas 绘制前比较重叠的实例、行对象和头像，避免只看最终帧漏掉短暂空图。测试包括 34 个实例的往返、惯性和 68 个实例的末位回滚、展开跨行。
- 运行 [SummonClarityTests](../../Assets/Game/Tests/PlayMode/SummonClarityTests.cs) 的混合十连和首读失败用例。前者使用固定回执，检查仆人克萝爱、星辰之歌、拉斯的通用信息窗和月光十连的 500 神秘书签报价。
- [SummonOnlineTests](../../Assets/Game/Tests/PlayMode/SummonOnlineTests.cs) 需要独立的本地 Development 服务与测试库，应用当前迁移并允许测试访客。将 `ASTRAL_SUMMON_TEST_URL` 指向该回环地址，使用 Editor 模拟资源。测试会实际消耗测试访客的书签。不要把日常账号服务或其编辑器配置指向临时服务。

本次 37 项播放模式回归与 3 项独立联机回归均通过。两组滚动合计 165 个采样点、759 次重叠卡片比对，换卡和丢图均为 0。固定十连的 1920×1080 结果页打开详情前和关闭后截图一致。另以 2608×1200 补拍选中和两类信息窗。参考录像与本工程的账号、人物及动画相位存在差异，只核对层级和操作。未构建或分发玩家包。
