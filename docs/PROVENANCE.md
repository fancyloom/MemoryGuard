# 代码及素材来源审查

本次整理以 v6.0.8.1 为基础。分发内容只包含这一版整理后的源码。历史版本用于核查，未放入发行包。

## 代码

代码使用 C#、Windows Forms、GDI+ 和 Windows 系统 API。构建脚本直接调用 .NET Framework 编译器。未发现需要随应用分发的第三方 NuGet 包、驱动、字体文件或预编译 DLL。程序清理内存时调用的部分 Windows 原生接口可能随系统版本变化。

本地取最新版及两个早期快照中的 C# 文件，按 SHA-256 去重后共 33 份。选取三个功能相近的开源项目的固定提交，检查其 C、C++、C#、头文件、PowerShell 与 XAML 文件，共 132 份。

| 对照项目及提交 | 文件数 | 比对结果 |
| --- | ---: | --- |
| [Mem Reduct · 80531d8](https://github.com/henrypp/memreduct/tree/80531d8d381ac45831f178fd30ac4f286cec652d) | 4 | 无匹配 |
| [WinMemoryCleaner · 7e63176](https://github.com/IgorMundstein/WinMemoryCleaner/tree/7e63176491cd673f56ae6ba91bbd0c131918c3b3) | 77 | 两处常见命名空间引用序列重合 |
| [MemPlus · f1d543e](https://github.com/CodeDead/MemPlus/tree/f1d543e1363f06341271b273dc6a8672aa49edbb) | 51 | 无匹配 |

1. 逐文件比较 SHA-256，没有发现相同文件。
2. 去除行内空白，过滤短行、注释行及预处理行后，比较连续 5 个有效行。两处重合均为 `using System...` 引用，分别来自 `Program.cs` 及 `Services/ProcessAction.cs` 与对照项目的 `ComputerService.cs`。
3. 简单剔除注释后，用正则提取单词和符号，比较连续 40 个词元。未发现完全相同的序列。

在上述范围内，没有发现直接复制这些项目实现代码的证据。早期注释提及 ISLC 的清理策略，未对其闭源实现作比对。本次未取得完整的版本控制历史。抽样和文本比对无法排除较短片段、重写、跨语言移植或未覆盖的来源，也无法单独证明版权归属。

## 图标和界面

[绘制代码](../Assets/Crystal.cs)中的叠层轮廓与 [Feather v4.29.2 的 layers.svg](https://github.com/feathericons/feather/blob/v4.29.2/icons/layers.svg) 具有相同顶点及折线坐标。按 Feather 图标改编处理，保留 Cole Bemis 的版权声明及 [MIT 许可全文](../NOTICE.md)。应用自身的 MIT 许可见 [LICENSE](../LICENSE)。

本机使用 `build.ps1 -Icons` 重建了 `app.ico` 和 `Crystal.png`，与整理前的两个文件逐一比较，SHA-256 均一致。README 的界面图由应用用模拟数据离线绘制，无真实桌面截图。压力测试输入为合成序列。
