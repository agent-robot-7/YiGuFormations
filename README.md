# 衣谷三国 · 精细编组

把 20 名枪矛步兵编为第 9 队，让马超带队、马岱随行。开战后按 **PageDown → 1 → F1 → F3** 即可单独命令这队冲锋。扩展队每 8 个队号一页，可继续建到第 17 队及以后。

**[下载 v3.1.0 安装包](https://github.com/agent-robot-7/YiGuFormations/releases/download/v3.1.0/YiGuFormations-v3.1.0.zip)** · [版本记录](https://github.com/agent-robot-7/YiGuFormations/releases) · [完整军令与快捷键](使用说明.md) · [安装包校验值](SHA256SUMS)

适用于《骑马与砍杀 II》单机版 v1.4.8、衣谷三国 v0.3.1.0 和 Bannerlord.Harmony v2.4.3。非官方扩展，无需新开战役。适用于玩家指挥全军的野战、围城和出城战。

## 安装与升级

1. 退出游戏和启动器。升级前将旧的 `Modules\YiGuFormations` 整个文件夹备份到游戏目录外。
2. 下载上方安装包，将其中的 `Modules` 合入游戏根目录。确认存在 `Modules\YiGuFormations\SubModule.xml`。GitHub 的 Source code 压缩包需要自行编译。
3. 在启动器中启用 Harmony，将 **YiGu - Advanced Formations** 放在衣谷三国之后。首次使用可选小规模野战测试。

## 部署第 9 队

1. 在战前部署时点 **扩展编队** 或按 **Ctrl + P**。没有部署阶段时可在开战后按 **Ctrl + P**。
2. 选中第 9 队，按类别、阶数、名称或文化筛选士兵。点「细选」查看具体兵种，输入普通士兵人数。队长和随队英雄单独计数。
3. 在右栏分配武将，选择开战站位，点 **确认部署**，再从原版界面开始战斗。扩展队在玩家取得指挥权后组建。
4. 要在下场战斗复用，可先将编组保存到 5 个预设位之一。下次点 **读取预设**，核对人数和武将后确认。新格式的混编预设请用 3.1 读取。

![第 9 队的兵种、人数、站位和武将设置示意](deployment-preview.png)

## 按姓名点兵

选中一支草稿队，点 **查看队员 · 增减**。可按姓名逐人挑选，也可按兵种批量增减。搭配[士兵名册](https://github.com/agent-robot-7/YiGuMuster)可读取本场已绑定的军籍号、姓名与称号。未绑定的士兵以本场编号区分。点名只对本场有效，预设只保存兵种构成和编队设置。

![在本队和可编入的士兵之间按姓名挑选](crew-names.png)

*示意图使用模拟数据。[查看四种选兵方式](selector-overview.png) · [按兵种增减](crew-kinds.png) · [战中调兵](split-preview.png)*

## 战场指挥

| 操作 | 默认按键 |
| --- | --- |
| 切换编队页，回到原版页 | **PageDown** 下一页，**PageUp** 上一页，**Home** 原版页 |
| 选择当前页的队伍 | **1 至 8** 单选，**左 Ctrl + 数字键** 多选，**0** 全选本页 |
| 向选中队伍下令 | 原版 **F 键军令** 和鼠标落点 |
| 调兵、改派武将、跨页指挥 | **Ctrl + M** 调兵，**Ctrl + P** 编辑编组，**Ctrl + N** 跨页指挥或归队 |

每页保留空号。即使第 9 队缺席，进入第 9 至 16 队页后，按 **2** 仍会选中第 10 队。扩展队需手动指挥，归回原版队后可委托 AI。援军不会自动补进扩展队。

## 兼容性与构建

v3.1.0 沿用 v3.0.1 的界面层指挥方式。使用衣谷三国 v0.3.1.0 的冲突判定程序检查，18 个接入点均未被标记。通过 802 项模拟检查、6 种分辨率的界面交互测试，并验证了士兵名册 v2.9.1 的身份读取。尚未在实际战斗中验证寻路、输入冲突、大规模编组性能与武将增益。

在 Windows 下使用 PowerShell 7 和 .NET Framework 4.x 的 64 位 C# 编译器。在仓库根目录运行以下命令。

```powershell
.\Build.ps1
.\Test.ps1
.\Verify.ps1
.\VerifyHooks.ps1
.\VerifyCompatibility.ps1
.\VerifyMovie.ps1
```

默认从 Steam 目录读取本地游戏程序集。安装在其他位置时，以上脚本均可用 `-Game` 指定游戏根目录。构建结果位于仓库的 `Modules`，不会自动安装。可选的 `VerifyRosterIdentity.ps1` 通过 `-MusterDll` 指定本地士兵名册 DLL。
