# R29 普通装备配戴与装备评分

源码提交为 `32b01bbb75ee57d3900713cf5361f31019b8e009`。窗口按相同游戏区高度比较，原版参考为 11 月 21 日录屏 01:34。七件训练装有各自的描述，两把武器按模板显示不同的剑身。品质与套装依照玩家实际持有的装备显示。[原帧、像素测量与复拍](../Development/EquipmentUiReference.md#r29-单槽装备卡和评分)

| 1478×720 的配戴页 | 国服录像 | R28 | R29 |
| --- | ---: | ---: | ---: |
| 解除配戴按钮高度 | 65 px | 59 px | 65 px |
| 解除配戴四字字面 | 80×20 px | 68×16 px | 81×19 px |
| 缩略图右下套装图标宽 | 约 34 px | 25 px | 34 px |

训练账号的佩戴者头像金框宽 44 px，原版折算约 46 px。宽窗和窄窗都检查了套装标、头像、双栏说明和金色装备分数。本机对照图为 `.artifacts/equipment-reference/r29/compare-original-client.jpg`，另有背包、管理、单件详情及窄窗截图。

装备按主副属性分别加权，总和最后向下取整。例如图中的 37.2 和 80.78 分别显示为 37、80。六个国服样本全部复算一致。两把训练武器是 4 分和 1 分，80 点生命、无副属性的训练头盔显示 0 分。[系数、工具作者数据和测试样本](../../Shared/ComAstraloathShared/README.md#单件装备分数)

15 项装备 EditMode、5 项训练服图形 PlayMode、9 项装备评分和面板测试通过。旧版缺少描述与分数的失败回执及修订后 XML 在 `.artifacts/equipment-reference/r29/`，纯 C# 回执在 `.artifacts/equipment-reference/score-check/score-tests.trx`。

## Windows 独立试玩

双击 `.artifacts/equipment-r29/Play-Equipment-QA.cmd` 启动，再次运行可开另一个客户端。游戏服为 `127.0.0.2:7728`，R29 签名内容源为 `127.0.0.1:5300`。母包仍为 Windows x64 0.1.23。R28 到 R29 的 98 个文件可复用 90 个，8 个变更文件共 33,880,220 字节。签名清单 SHA-256 为 `3b0c751537d0a9dee4e768fe466d99f8282f3fda6be3e2f45ad16d950f06b77a`。

原生客户端从 R28 缓存首次激活 R29，打开七件装备的背包，读到训练头盔 0 分，并在单槽页读到相同的分数和描述。穿脱后生命依次为 263、343、263。构建回执在 `.artifacts/equipment-r29/build/receipt.json`，本次图形进程的回执在 `.artifacts/equipment-player/c6b83ce482a343e0ac871fb5f0ddcb55/verified.json`。

测得首次升级实际传输了上述 8 个业务文件。缓存重开时新增业务下载为 0 字节，相同的描述、评分和穿脱断言再次通过。两次 Windows 进程均以 0 退出。服务端传输记录与两次激活回执位于 `.artifacts/equipment-r29/transfer-receipt.json`、`first-activation.json` 和 `cached-reopen.json`。常规 R26 内容源、两份旧试玩和两个 7728 游戏端点在测试后均可访问。
