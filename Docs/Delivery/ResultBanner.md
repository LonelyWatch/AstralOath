# 共用结果横板复核

2026-12-02重新实际查看用户附件efd85840、Original.mp4的21.520秒友情点数横板、177.4秒邮件结果及本轮reward-notice截图。原片发布日期/客户端版本/可见倍速未确认；有效画幅2464×1200，21.520原帧左144像素录屏黑边未改。原帧、CSB解析与像素统计在 `.artifacts/entry-filter-review/RewardPop`。

## 最后字体复核：外描边保留白色字芯

原片177.4与MailBagAfter/07的实际同坐标近照仍显示数量偏细、关闭提示白字芯发空，见`.artifacts/entry-filter-review/MailFontReview/Counts.png`及`Close.png`。重新读取msgbox_rewards.csb确认数量和关闭均为daum.ttf常规体、白face、RGB26的1px外描边且无阴影；关闭vertex alpha102正确。导入EpicSeven.ttf与外部daum.ttf字节SHA相同，但旧国服中文字体与当前FoundationFont回退字形尚未证明相同。

12:58:50Z MailInkRed/EditMode.xml实际四例全红、无跳过，读取真实MailWindow的20个数量及关闭提示、RewardNotice单项/模板数量及关闭提示。之后才修改Mail/Pop局部：新RewardCount材质用于数量，关闭保留既有MailClose GUID，FaceDilate与OutlineWidth同为.18、白face、RGB26线，保持255/102的源vertex alpha，不改共享RoundCaption、body或title。TMP_SDF-Mobile白face阈值中OutlineWidth与FaceDilate相减；相等使描边向外扩展且不侵蚀原白色字芯，不以假加粗或提高透明度修外观。.18保留既有TMP材质空间宽度，未声称它在每种缩放/中文回退字体都精确等于Cocos的1px；最后生成、绿灯与近照复核仍由协调者执行，结构合同不替代Native图验。

## 实际差异与依据

原 `img/renew_popup_bg_2_alpha.png` 与Common RewardBanner.png字节完全相同，SHA256为5a6f560c1e9ca90bc466fa88b11ae1e4fc140e3da678e31fb2aef481186e8c20。其主体是RGB深蓝纵向渐变、alpha230；上边分别有白色alpha17和58像素带。原片的场景、心形及光影来自实际主界面透出，不是该PNG自带心形纹理，不能另绘或合成进公共背景。

修前Pop没有给PNG使用源合成材质，Linear直接混合把白58提升到约131。相同画幅顶边126–130行，原片中位约RGB101/98/118（含实际Home透出），旧Pop为131/131/131；131行旧148，原约67/63/81。原场景透出使中下部原图中位RGB21/37/62，而旧空Canvas夹具为11/31/55。统计在BackdropPixels.json。原本UiReviewTests只创建清空色Canvas，未加载HomeWindow，旧纯色底截图已单独保留BeforePureCanvas.png；它不能证明产品缺失场景贴图。

FriendCalculate.json记录外框1280×580、中心y359，边线切片capInsets对应0/30/0/30。Mail msgbox_rewards为1280×474；Growth dlg_promote_levelup为1280×491。高度不是统一常数，应由三个业务实例分别保留。三处绘制的是同一原PNG，可以共用背景渲染函数和相同资源GUID；这不等于三处已经嵌套同一个完整业务预制。

升级源另有 `content/clipping_deco/_g2`：同1280×491 PNG、白色alpha242，受y9..482的473高区域裁切，故内层更不透明但白边不叠加。旧Growth的实心Midnight underlay和上下rim黑矩形不是这份源结构，应恢复原图分层，不能为追求一个函数删除源内层。完整原始字段在dlg_promote_levelup.json，D:/sevenepic只读。

FriendFonts.jsonl实际读取TextOptions：标题fontSize50×.62=31，正文24×.83=19.92，关闭24×.84=20.16；当前三个实例字号已按这些值设置。原关闭文字与箭头均白色alpha102，旧Pop改成了蓝灰150/162/180且不透明；应恢复原色及普通白控件合成，不套深色背景函数。标题业务文案/头像角色/友情点数来自不同业务，不能拿字数或账号不同宣布内容相同，也不能为截图伪造友情点数。

## 验证方法与当前边界

ResultBannerTests检查三个实际预制使用同一Common图片GUID、原切片、共用源材质，以及升级内层裁剪和文字原字段。ResultBannerPixels独立实际GPU渲染Pop正在用的材质，在原PNG原生256×410大小测17/58白带相对于黑底的gamma参考，允许2LSB采样误差；它不把任意背景近似说成像素全同。修前/修后RT和指标按legacy/source分开保存，最终仍须在真实Home下层观看，并检查Mail/Growth实际页面。

UiReviewTests仅reward分支已加入真实HomeWindow/HomeWindowBinder，使用当前主界面美术和中文文案、内存显示数据，无HTTP或奖励写入；Help分支保持。最初四项背景合同真实4/4红。首次GPU尝试因新测试meta的GUID误写33位而未导入，明确不计GPU红；协调者仅纠正该从未有效导入的新GUID，不重建已有资源。ResultBannerActualRed现取得六项合同6/6失败及该GPU用例真实1/1失败，maxRuleError73，之后才实施。

已落盘 `Assets/Game/Editor/ResultBannerArt.cs`：三入口的实际背景统一引用Common/Res/RewardNotice/RewardBanner.png（GUID282efd8e4ee040d0ba513d0fed5bb3f3），原切片0/30/0/30，设计比例1.5。原先共同使用SourceOverlay.mat，后续分数缩放复核改为专用ResultBanner.mat保留原gamma过滤；协调者16:32生成GUID为b9433358902c2d84591c9359aa49fe97，已实际核RewardNotice/Mail各一处及HeroInventory两层均引用此GUID，keyword及flag1存在。这是生成结构证据，未当作Native视觉通过。普通深色图与规则线仍用SourceOverlay.mat（GUID9b78526e42b944eeb5aa7c2106e59474）。Pop/Mail分隔规则通过同一绘制函数保留原alpha。Mail外框按CSB恢复top119/720、height474/720，不再使用.17/.65手调；Growth外框491高，内层按原242alpha与473裁剪，向下偏1源单位；Pop关闭白102，原字号不改。没有新增普通业务View/运行时全局状态，也没有把原背景复制成三个新资源。

尚待协调者重新生成、GPU绿灯及三入口同版照片逐项自检。单一黑底GPU只证明线条合成，不能替代真实Home纹理透出、邮件结果和升级结果各自的实际图验；原生包/签名/分发状态另以本轮交付回执为准。

## 首轮生成后的再次自检

ResultBannerVisualRound1中相关Edit合同已包含在30/30绿内，真实PlayMode总11项9过2失败：一项GPU白带残差73降至4，另一项成长真实流程因隔离账号材料库存0、企鹅按钮不可用而失败。后者不能写成成长结果已验收；可由协调者通过既有Development GM事务给隔离账号设置ma_m8011和ma_moragora1后重新执行，本次没有客户端造数或自行发奖。

已实际查看新真实Home底层reward-notice，场景纹理现在透出。原21.520标题白墨y172..221高49像素，新图y173..221高48，不能因文字内容不同比较整段宽度。逐行边线/标题原始值在VisualRound1Pixels.json，当前仍有131行1像素交界亮缝（新中位RGB113/109/117，原67/63/81）；下层角色和姿势不同，也不能把整图色差当背景shader本身误差。修前纯色底保留BeforePureCanvas.png；首张真实Home预乘图保留HomePremulRound1.png。此前BeforePremulHome.png命名有误：复制时源已更新为15:43预乘图，哈希与该图相同，明确不能当修前证据；ImageFacts.json记录这一校正，不删除误名文件掩盖事实。

GPU残差4实际仅出现在原alpha17上下四行，共1024像素：17变13，alpha58变59，主体对独立gamma乘alpha参考基本相符。对应低alpha直通输出再乘SrcAlpha时UNorm8混合因子量化：GammaToLinear(17/255)约0.005605落到1/255后显示gamma13。协调者授权最小改为预乘能量输出与Blend One/OneMinusSrcAlpha，Gamma分支同样乘coverage；Alpha、Stencil、RectMask与原像素阈值不变。直通版本shader、RT和metrics已保存SourceStraight.shader、pop-source-straight.png及rule-source-straight.json；这次修改仍须重跑该GPU与原五项GPU，不能用合同绿代替。

ResultBannerGpuGreen/PlayMode.xml实际7/7通过，其中原5类GPU覆盖继续通过；白带实测17→17、58→58、maxRuleError0/mean0。这个原生尺寸结果没有证明分数缩放的过滤方式相同，新增FractionalScaleMatchesGammaPremultipliedSourceFiltering以原580高、30cap、5/3屏幕缩放与CPU原图gamma预乘后双线性模型单独验证。UiReview会在同一帧保留dismiss、暂隐banner并恢复，连拍reward-underlay供同底图预测；尚待该新回执，不混入前7项绿灯。

新分数缩放用例在HomeExtraAndFractionalRed真实失败max74；同底图实拍banner外差0、当前采样模型拟合mean0.261/max2.336，已确证亮尖峰无需由不同角色背景解释。已按协调者授权落专用ResultBanner材质/本地keyword四texel gamma预乘插值，默认SourceOverlay不启用，PNG/import不改。完整原依据、可重现计算、未确认原客户端上传实现、成本与仿射合成边界在 `.artifacts/entry-filter-review/RewardPop/OriginalSourceFilter.md`，不冒称任意背景像素全同。SVC新增四case在BannerVariantRed真实4/4失败后才补原8+默认4+专用4，总3shader/16variants；同Yoo shader包的收集地址保持，最终Native仍另验。

17时最终镜像 `FinalGeneratedEdit` 实际36/36，`FinalBannerGpu` 实际20/20（包含原5项GPU、点尺寸与分数缩放两项、实际Home显示及相邻装备/技能）。分数缩放最大误差2、平均0.3491026，原生尺寸白带17/58无误差；原阈值未放宽。已实际打开同版reward-notice及三技能图，Home纹理透出、淡线和币图可见。上述20项不是20个独立弹板或Native用例；邮件/Growth最终同版拍摄、连续听验及最终签名包仍另验，不继承旧图通过。

## 最后一次实图自检：等级艺术字

20:33隔离7868真实账号再次执行养成用例，`GrowthBannerFinal/PlayMode.xml`实际1/1通过；截图`04-level-success.png`为14→17，与早先1→14分开保留。协调者逐张打开该图、原片`full-source-136.png`及当前邮件六奖励图后，发现结果等级仍是普通比例字体，整体偏左；因此这张图不能继承「画面相符」。同轮没有修改主7852账号或伪造等级。

原`dlg_promote_levelup.csb`的`n_bonus_stat0`位于(0,33)，两个`up_lv`分别(650,252)/(746,252)、scale .8，前缀为43×30的`hero_lv_artiskill`，数值来自`hero_lv`艺术数字。新结果分组复用既有`HeroLevelDigits`，前后等级各一个GameText，保留原前缀图和原箭头；不逐位生成Image。普通升星/灵药结果继续使用其原有级别行与增量语义，升级时才显示等级艺术字组。`LevelArtRed/EditMode.xml`先实际1/1失败（缺少等级数值绑定），随后修改生成器与Binder；修后生成、合同、实图与Native状态按后续回执记录，不把这段实施说明当绿灯。
