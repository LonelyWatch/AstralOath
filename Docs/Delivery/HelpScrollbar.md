# 帮助目录滚动提示来源与验收

12月2日逐帧复核本轮 Original.mp4：132.800 秒右列圆头提示可见，136.600 与140.800 秒同位置已经消失。原帧2608×1200，左144像素黑边；版本和可见倍速未确认。原始裁片及数字采样在 `.artifacts/help-review/Scrollbar`。因此应实现滚动短显、静止淡出，不能按第一张静帧做常驻滚条。

`help_base.csb` 右目录 `Layer/n_base/n_categories/scrollview` 为原生 ScrollView，位置916/24、尺寸252×607，无图片资源引用。解包中的 `renew_scroll_bar.png` 是8×26、实际可见窄白方头图，已经实际打开；它不符合录像12源单位宽的圆头提示，未使用。

采用的图片来自 [Cocos2d-x 官方 UIScrollViewBar.cpp v3 分支](https://github.com/cocos2d/cocos2d-x/blob/v3/cocos/ui/UIScrollViewBar.cpp)：引擎内嵌12×6圆头与12×1直身。两张原PNG已解码、实际查看；导入器仅把原像素上下拼成12×13切片，底部为相同圆头的纵向镜像，无新画图案。原PNG哈希分别为 `f88ff51ef58ae96708c0e886fb137a3ab3faf44d0da19dc7608d5392784f59e6`、`67882cc326e0604893406b69a9e7750b008f907c13618c5282ecb23e7486414c`。像素级拼接回归核RGBA SHA，不能用白矩形近似代替。

原引擎默认色52/65/87、透明度102、宽12、边距20及0.2秒淡退来自同一官方文件。132.8秒39个中心样本以邻侧背景插值估计，默认色合成与实帧通道平均绝对差2.45、最大5.44；这是JPEG/实际下层背景条件下的近似核对，不是录像能直接读取原顶点色。后两帧没有条，不能把它们混入颜色拟合。

安装游戏所用引擎提交号和运行时是否修改个别默认参数没有直接证据；不能把官方v3分支称为已确认的D7二进制版本。0.2秒是结合官方行为的实施依据，录像当前采样只证明数秒内消失。当前源catalog有18个all大类，提示长度由实际内容/视口比例决定，不为匹配另版本条长补造目录。

实现范围为帮助右列UGUI Scrollbar：原图切片、原边距，直身的handle按视口/内容比例，圆头各延长6源单位。提示图不截获点击/拖动，仍由现有ScrollRect接收目录滚动。Binder仅在独立scope内监听滚动/拖动并按unscaled时间淡出，关闭时取消、解绑、清零；不新增全局基础设施，也不改邮件、技能或其它窗口样式。

原上游资产由Neo Kim、Xiamen Yaji Software等Cocos2d-x贡献者提供，按 [Cocos2d-x MIT许可](https://github.com/cocos2d/cocos2d-x/blob/v3/LICENSE) 使用。项目导入器保留来源链接及两PNG片段哈希。

## 当前验证

新增导入像素合同先失败（缺`scroll_thumb_png`），再通过；完整导入器11/11实际通过，主目录定向导入及`--check`退出0，505张原帮助图保持一致。日志为`Scrollbar/ImportRed.log`、`ImportGreen.log`、`ImporterAllGreen.log`、`ImportActualCheck.log`。

协调者已取得两项真实Unity红灯，分别因右列缺Scrollbar失败，保存在`Scrollbar/Red/EditMode.xml`和`PlayMode.xml`。之后才实施局部builder/Binder；不增加Common/AOT类型或接口。行为用例另外输出2464×1200的`After/Scrolling.png`、`After/Idle.png`，以真实目录/原帮助图片显示夹具验证滚动状态与暂停时间下淡退，不写真实服务数据，不冒充原生Player。后续绿灯和新图尚待协调者执行，不能把字段、原图导入或普通ScrollRect存在写成最终视觉通过。
