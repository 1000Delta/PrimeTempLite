# PrimeTempLite

面向 ASUS Prime LC II 360 ARGB LCD 的轻量 Windows 温度后台。当前版本 **0.5.3**，在水冷屏及桌面窗口显示实时温度和最近五分钟的变化曲线。

## 下载与安装

从 [Releases](https://github.com/1000Delta/PrimeTempLite/releases/latest) 下载 win-x64.zip，核对 SHA-256 并解压到可信、其他普通用户不可写的固定目录。启动前退出 InfoHub，双击 PrimeTempLite.exe。该版本未签名，需要 Windows x64、.NET Framework 4.8、可用的 PawnIO 和 NVIDIA 驱动。程序会申请管理员权限，并在所在目录保存设置与日志。

登录自启使用最高权限计划任务，默认不创建。0.5.2 仅处理标准 Program Files 目录中名为 ASUS_InfoHub 的官方启动项，包括系统级启动项。自定义安装路径请自行检查冲突。若 Windows 阻止已下载的脚本，请先核实来源和校验值，再在 ZIP 属性中解除锁定并重新解压。升级前退出旧版并保留 settings.json 与 InfoHub-startup-backup.json。

## 重置水冷屏

画面卡住或消失时，在窗口或托盘点击“重置水冷屏”，也可以运行 PrimeTempLite.exe --reset-screen 通知已运行的实例。程序清空送图缓存、发送黑帧并释放 USB，重新绘制后等待约两秒再连接。保留采样历史和设置。息屏或 InfoHub 占用时暂停重置。日志中的 fresh frame sent 仅表示 USB 写入完成。此功能不重启设备固件。

## 功能

- 黑底 720×720 画面，CPU 青色、GPU 绿色，默认每秒更新一次。
- 桌面窗口启用 .NET Framework 4.8 的 PerMonitorV2 DPI 支持；按当前显示器分辨率直接绘制文字和曲线，字体、图例、悬停提示及命中坐标随 DPI 缩放，避免桌面整体位图拉伸。
- 桌面窗口在同一张 CPU 图上同时显示封装（青色）和 CCD1（橙色）曲线，带图例，并共用动态纵轴，方便直接对比；GPU 使用独立图表。
- 保留传感器原名和来源，并记忆所选温度项。当前机器两路分别为 `Core (Tctl/Tdie)` 和 `CCD1 (Tdie)`，后者明确显示为“CPU 芯片（CCD1）”。只枚举 CPU 内部温度；已删除主板温度枚举及 CPU 插座温度回退。
- 窗口图表支持鼠标悬停：在 CPU 或 GPU 图内移动鼠标，两图显示同一时间的竖向参考线，提示实际采样时间及 CPU 封装、CCD1、GPU 三路温度；缺失值显示 `--`，长缺口不补值。
- 采样与渲染间隔可独立选择 **1 / 2 / 5 / 10 秒**，立即生效并自动保存。采样决定历史记录密度；渲染决定窗口、托盘及水冷屏内容更新频率。悬停交互即时响应。
- 保留最近 300 秒的内存记录，历史不足五分钟时从右侧逐渐填充。
- 每路 CPU 温度独立保留历史。下拉框仅选择水冷屏显示的 CPU 来源并记忆选择，窗口中的 CPU 双曲线始终同时显示。
- 两端曲线的纵轴都根据当前五分钟有效读数自动调整，并预留余量；恒温时保持非零跨度，无数据时等待采集。
- 无效读数和睡眠造成的缺口不连线；重启程序后重新积累历史。
- 响应 Windows 显示器电源和睡眠通知，息屏时暂停采集、发送黑屏并关闭 USB，恢复后重新连接。
- 窗口和托盘内置“登录时自动启动”开关，共用实际计划任务状态；打开窗口/托盘菜单时读取，修改后再次验证。任务不存在、被停用或指向旧目录时能正确反馈；读取失败显示未确认状态，不假装已关闭。
- 启用自启时备份并停用 InfoHub 自启，避免争用水冷屏；关闭开关只移除本程序自启，当前采集和送图继续运行。取消授权或操作失败会显示反馈。
- 托盘菜单、单实例、退出息屏，以及可备份恢复的登录自启脚本。

## 适用范围

目前只匹配 USB **VID 0B05 / PID 1D5F** 的 Prime LC II LCD。已在 Ryzen 7 9800X3D 和 NVIDIA RTX 5090 D 上验证。

CPU 内部温度使用 LibreHardwareMonitor 0.9.6，只启用 CPU 模块，显式关闭主板模块；需要管理员权限和兼容的已安装 PawnIO 驱动；GPU 直接使用本机 NVIDIA NVAPI 核心温度接口。不同来源不代表同一测量点，窗口保留原名以便区分。仓库不安装驱动，也不要求 InfoHub 常驻。

USB 只发送临时 JPEG 显示帧，不含固件更新、进入 Boot、闪存写入或风扇/水泵控制代码。Windows 启动前的默认开机动画尚不能安全替换。

## 构建

使用 Windows 自带 .NET Framework 4.8 和 x64 C# 编译器，不需要安装 .NET SDK。

```powershell
.\FetchDependencies.ps1
.\build.ps1
```

依赖从 LibreHardwareMonitor 官方 v0.9.6 发行包获取，并校验固定 SHA-256。第三方二进制和运行数据不提交到 Git。

## 运行

1. 从托盘彻底退出 ASUS InfoHub。
2. 运行 `启动.cmd`，允许 Windows 管理员权限提示。
3. 托盘可查看状态和日志，`停止.cmd` 可退出并息屏。

双击托盘图标可打开监控窗口，关闭窗口会继续在后台运行。登录自启使用 `--run`，默认静默驻留；`启动.cmd` 或 `--show` 会打开现有实例的窗口。

`settings.json` 中 `SampleMs` 和 `RenderMs` 分别对应采样和渲染间隔，仅支持 1000 / 2000 / 5000 / 10000 毫秒；窗口修改后立即生效并保存。旧配置只有 `RefreshMs` 时自动迁移为相同的两种间隔，默认都是 1000 毫秒。`Brightness`（1 至 100）和 `Rotation`（0 至 3）手动修改后重启。

水冷屏由独立 USB 线程按 500 毫秒周期复用已编码画面，采集或 JPEG 渲染停顿不再阻塞保活；按发送开始时间排期，不累计发送耗时，任意两帧（含退出黑帧）之间至少留 30 毫秒。渲染产生的新帧覆盖缓存，不排队、不突发送图；这不会额外采样或重复记录温度。息屏时清空旧缓存、发送黑帧并关闭 USB，恢复后等待新画面。USB 故障保留缓存并于 3 秒后重连，传感器或渲染异常不再关闭正常送图连接。切换采样间隔不清空历史，每个历史点保留自己的采样节奏，正常慢采样段仍可连线。
`CpuSensorId` 由窗口中的温度选择自动保存。默认空值表示自动选择封装/控制温度；显式选择的传感器暂不可用时显示 `--`。

## 登录自启与恢复

- `启用自启.cmd`：创建当前用户登录时以最高权限运行的计划任务；备份并停用 HKLM/HKCU 的 InfoHub 自启项。
- 窗口或托盘的“登录时自动启动”：勾选即登记登录任务（静默托盘运行），取消只移除自启。需要权限时由 Windows 确认；已以管理员运行的主程序通常无需再次确认。
- `停用自启.cmd`：移除本程序计划任务，保持当前后台运行；需退出时使用 `停止.cmd`。
- `Startup.ps1 -Action DisableApp`：仅移除自启，供内置开关调用；原 `-Action Disable` 仍兼容旧的“移除并退出”行为。
- `恢复InfoHub.cmd`：移除本程序自启、退出后台，并恢复备份的 InfoHub 自启项。

关闭本程序自启不会自动恢复 InfoHub 自启；如需切回官方，使用 `恢复InfoHub.cmd`。自启状态不作为 `settings.json` 中的布尔值保存，Windows 实际任务是唯一来源。

备份写入本机 `InfoHub-startup-backup.json`，执行结果写入 `startup-status.json`，二者均被 Git 忽略。启用后请保持程序目录路径稳定，移动目录后需重新运行启用脚本。

## 验证

```powershell
$p = Start-Process .\PrimeTempLite.exe -ArgumentList '--self-test' -PassThru -Wait
Get-Content .\self-test.json
```

桌面测试检查实际 HWND 的 PerMonitorV2 状态和本机 144 DPI（150%）布局，并生成 96/120/144/192 DPI 的卡片、曲线和悬停渲染。自启测试使用模拟后端实际触发窗口和托盘事件，覆盖任务验证、取消、错误、忙碌、外部状态变化和不退出当前 worker；PowerShell 任务命令全部使用模拟实现。真实创建/移除最高权限任务仍待批准验证。多显示器之间真实跨屏拖动仍需在对应显示器环境中观察。

自检覆盖 CRC、JPEG 报文、五分钟窗口淘汰、不同采样间隔、缺失数据断线、独立传感器历史、动态纵轴和坐标映射，并生成示例布局 `preview.png`、`dashboard-preview.png`。

运行 `Test.ps1` 会先在未调用 `Computer.Open()` 的情况下核对实际库配置，确认只启用 CPU 模块；再验证封装/CCD1 来源选择不会回退到主板传感器，并在 `work/tests` 编译隔离的窗口选择测试，实际触发下拉框事件，验证工作线程来源切换和配置保存/重载，以及全部 16 种独立采样/渲染组合、真实鼠标事件、同一时刻的三路悬停读数、缺口/缺失数据和切换采样间隔后的历史连线。测试不读取硬件、不写屏幕，不修改正式目录的选择设置。

只读自启状态可使用 `--startup-status --output=完整路径.json`，该入口不提升权限、不采集硬件。

只读传感器诊断可使用 `--diagnose`；增加 `--screen-test` 会短暂显示读数后息屏。`--run --exercise-power` 只向本程序窗口发送模拟电源通知，不会使整机睡眠。

0.5 已在本机持续采集并送图。0.5.1 针对慢渲染时偶发退回设备内置动画，拆分了 USB 保活线程并增加时间统计；原有日志没有记录到对应 USB 错误，固件待机超时阈值仍未知，因此此改动针对已确认的调度隐患，不能据此断定物理故障唯一原因。离线测试让渲染生产者停顿完整 10 秒，确认保活持续运行，并覆盖缓存合并、息屏/恢复、InfoHub 交接、发送失败重试和退出帧间隔。真实屏幕是否不再退回动画仍需观察。

`status.json` 的 `usb` 字段记录目标保活周期、上次/最大内容发送间隔、最近发送耗时、距成功发送的时间、连接次数和错误数；最大间隔不跨越主动息屏或重连。`lastSampleDurationMs` / `lastRenderDurationMs` 记录最近采集/编码耗时。内容发送间隔超过 1500 毫秒时写日志，这些统计只证明主机传输完成，不代表面板已经显示。

## 文件

- `PrimeTempLite.cs`：采集、历史曲线、画面、USB 与电源通知。
- `Dashboard.cs`：桌面监控窗口、数值卡片、温度选择、DPI 绘制与曲线。
- `app.manifest` / `PrimeTempLite.exe.config`：Windows 兼容性声明及 PerMonitorV2 配置，构建和分发时均需保留；参见 [微软高 DPI 文档](https://learn.microsoft.com/en-us/dotnet/desktop/winforms/high-dpi-support-in-windows-forms)。
- `Test.ps1` / `tests/UiSelectionTest.cs`：窗口选择及配置持久化测试。
- `Startup.cs`：任务状态读取、异步自启控制及托盘开关。
- `Startup.ps1`：自启切换、原设置备份和恢复。
- `tests/ScreenSenderTests.cs`：使用模拟传输验证独立保活及 USB 生命周期，不打开硬件。
- `tests/StartupUiTests.cs` / `tests/StartupScriptTest.ps1`：自启 UI、错误处理及任务操作模拟测试。
- `FetchDependencies.ps1` / `build.ps1`：依赖获取和构建。
- `ThirdPartyNotices.txt` / `licenses/`：第三方来源及许可证。

未修改的 LibreHardwareMonitor 与相关库采用其原许可证，详见依赖声明。仓库不包含 ASUS 固件、HWiNFO SDK、NVIDIA DLL 或 PawnIO 驱动。
