# 内存守护 · MemoryGuard

一款 Windows x64 托盘工具，用来查看内存占用、找出占用较高的进程，并在内存紧张时分批回收后台应用的工作集。这个项目最初为个人自用而写，使用 AI 辅助开发。本次以 **v6.0.8.1** 为基础整理开源。

<p>
  <img src="docs/light.png" width="340" alt="浅色首页，显示内存占用、趋势和进程排行">
  <img src="docs/dark.png" width="340" alt="深色详情页，显示进程分组和清理跟踪">
</p>

上图使用模拟数据。想先试界面，可在解压目录打开 PowerShell，运行 `.\内存守护.exe --preview`。预览不申请管理员权限、不执行清理，也不会结束进程。

## 正式使用

解压 Windows x64 发行包，双击 `内存守护.exe`。目标环境为安装了 .NET Framework 4.8 或更高版本的 Windows 10 / 11 x64。无需安装服务，也不会主动设置开机启动。

- **正式启动**时会请求管理员权限，取消后仍可运行，部分内核操作不可用。正常启动默认执行一次深度清理，检测到游戏或全屏时跳过。已有实例时会尝试唤起原窗口。
- **日常守护**默认选择均衡回收，内存占用达到 74% 时开始分批处理，每批最多 8 个进程。可切换轻量、均衡或积极策略。手动深清后，详情页会跟踪 90 秒内的可用内存变化。
- **托盘运行**时，关闭窗口只会将程序收起。托盘自动深清默认开启，持续高占用且分批回收后仍满足条件时才会尝试。游戏或全屏下会提高触发门槛并检查空闲时间，游戏识别可能遗漏，手柄操作也可能被判为空闲。可右键托盘关闭自动深清、暂停守护或完全退出。
- **进程管理**支持右键选择单个进程或同一路径下的一组进程。选中结束命令后立即强制结束，没有二次确认，未保存的工作可能丢失。自动守护不会结束进程。

深清可能造成短暂卡顿，应用再次访问内存页时可能需要重新加载。Windows 已把备用缓存计入可用内存，缓存下降量不能直接当作可用内存增量。实际效果因负载而异。详见[使用说明](使用说明.txt)。

## 校验下载

本版 EXE 未进行 Authenticode 数字签名。请从可信来源取得校验值，先核对发行包，再核对解压后的 EXE。包内 `SHA256.txt` 记录了 EXE 的哈希。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\内存守护.exe
Get-Content -LiteralPath .\SHA256.txt
```

哈希可验证文件是否与给定版本一致，无法单独证明发布者身份。

## 从源码构建

在 Windows x64 上使用 PowerShell 7，进入源码根目录。脚本调用系统 .NET Framework 目录中的 64 位 `csc.exe`，无需下载 NuGet 包或安装 Visual Studio。

```powershell
pwsh -NoProfile -File .\build.ps1
```

正式构建输出到 `dist\`，包含 EXE、使用说明、校验文件和两份许可文件。要用 GDI+ 重新生成图标并构建正式版，可加 `-Icons`。不同时间或环境下编译的 EXE 哈希可能不同。

### 开发和测试

```powershell
pwsh -NoProfile -File .\build.ps1 -Tests
.\bin\GuardTests.exe --selftest bin\selftest.json
.\bin\PressureCheck.exe Tests\pressure.csv
.\bin\ProcessActionCheck.exe
```

测试程序单独输出到 `bin\`。自检会读取系统计数器并启动专用测试子进程，检查工作集下降后数据是否完整。压力测试使用合成数据，进程测试会创建并结束自己的测试子进程。请在交互式桌面运行，测试期间避免切换前台窗口，否则前台保护可能跳过测试目标。每项成功时退出码为 0。自检结果包含本机内存统计，请勿随源码发布。

正式版不编译 `Tests\` 目录。开发版可用 `.\bin\GuardTests.exe --render-preview bin\preview.png darkdetailsmanual 100` 离线生成模拟预览。正式版仅保留面向用户的 `--preview` 预览入口，传入测试参数会退出。

## 许可

项目使用 [MIT 许可](LICENSE)。图标的叠层线条与 Feather 的 `layers` 图形一致，分发时请同时保留 [Feather 许可和署名](NOTICE.md)。[代码及素材来源审查](docs/PROVENANCE.md)列出了本次比对的范围与局限。
