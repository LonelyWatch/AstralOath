# Windows 装备试玩 R30

本次源码为 `fc3aefd5`。单槽配戴页和已穿装备详情按国服实录 01:34 校准中文字重与笔画边缘。装备卡左上角的物品等级使用十个独立烘焙的数字，背包、单槽候选与装备管理复用同一份预制。[视觉依据和量测](../Development/EquipmentUiReference.md#配戴页文字与物品等级的清晰度)

## 图形回归

旧预制分别复现配戴页使用默认文字材质、物品等级使用 Liberation Sans 的问题。修订后在 Direct3D 11 上运行 17 项 EditMode 和 5 项训练服 PlayMode，覆盖装备网格、物品详情、比较、转移、管理预览和穿脱。普通卡的资源依赖检查同时覆盖数字字体，完整中文字库的业务回退依赖不进入卡片。

本机对照图在 `.artifacts/equipment-reference/r30/`。同分辨率原帧与项目图见 `text-source-native.png`，修改前后对照见 `after-compare.png`，相同等级见 `level-original-before-after.png`。三种游戏区为 1478×720、1040×960 和 2464×1200。

## 启动与热更

启动 `.artifacts/equipment-r30/Play-Equipment-QA.cmd`。它连接装备训练服 `127.0.0.2:7728` 和签名内容源 `127.0.0.1:5301`，客户端为同目录的 `client/AstralOath.exe`。R30 沿用 0.1.23 Windows x64 母包，并以独立测试缓存激活。清单 SHA-256 为 `9bb226d78cd83d00dc20515527892d8418148f31aaaab77164c28e63f4e4f376`。

从 R29 缓存升级实测下载 7 个变更文件，共 28,350,204 字节，复用 91 个。再次启动新增业务下载为 0 字节。两次原生 Direct3D 11 回归均读取七件装备，背包与单槽里的头盔说明和 0 分相同。实测拉斯配戴前、配戴后和解除后的生命为 263、343、263。进程退出码均为 0。验收回执为 `.artifacts/equipment-r30/first-activation.json`、`cached-reopen.json` 和 `transfer-receipt.json`。

连续运行普通试玩入口实测可同时启动两个独立的 Direct3D 11 客户端。双开回执为同目录的 `multi-launch.json`。
