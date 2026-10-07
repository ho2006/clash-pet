# Clash Pet · Mica

一个轻巧的 Windows 桌面网络伴侣。原创紫色像素猫 **Mica**，实时观察 Clash Verge / Mihomo 状态，随手把脱敏诊断交给你的 AI agent。

![Mica，图中为示例数据](preview.png)

## 开始使用

从 [Releases](https://github.com/ho2006/clash-pet/releases) 下载 `ClashPet.exe`，双击运行。支持 Windows 10/11，使用系统自带的 .NET Framework 4.8，无需 npm、Python 或 .NET SDK。

- **开箱即连**：自动识别 Clash Verge 配置和服务模式管道；断线自动重试。
- **一眼看懂**：节点名称、上下行速度、全局 / 规则 / 直连高亮。悬停查看完整名称。
- **少打扰**：拖动宠物移动；点击 `−` 仅显示宠物，点击 `+` 展开。记住位置、收起状态和置顶偏好。托盘或宠物右键菜单可退出或调整置顶，Esc 退出。
- **需要时再配置**：右键任务栏右下角的宠物托盘图标，选择「设置」，默认自动连接。关闭自动连接才显示手动 API 地址和密钥；策略组留空自动选择。
- **复制给 AI**：从托盘右键菜单选择「复制给 AI」，把诊断摘要复制到剪贴板，再粘贴给 Codex 或其他助手。程序不会自动发送消息或调用 AI 服务。

## AI agent 状态接口

窗口和命令行共用同一份状态读取逻辑。命令行遵循已保存的连接设置，不启动窗口，可与桌面宠物同时运行。

```powershell
# 直接解析 JSON
$state = (& ./ClashPet.exe --status | Out-String) | ConvertFrom-Json
$state.online

# 或写入指定文件，等待进程完成后读取
& ./ClashPet.exe --status --output status.json | Out-Null
Get-Content ./status.json
```

返回 `schemaVersion`、UTC 采样时间、在线状态、代理模式、连接类型、TUN 开关和上下行字节速率。`groupSelected` / `nodeResolved` 只表示是否选择了策略组 / 解析出节点。节点名、策略组名、地址、管道名及密钥均不输出。

退出码：`0` 在线；`2` 无法获取状态（JSON 内提供稳定错误码）；`1` 参数或文件写入错误。离线时速率与 TUN 值为 `null`，模式为空，避免把旧数据当作实时状态。

错误码：`controller_unavailable`（接口不可达）、`authentication_failed`（认证失败）、`configuration_unavailable`（配置不可读取）；界面尚未首次采样时为 `connecting`。成功时 `error` 为空。

**统计范围**：在线表示 Mihomo 控制接口可读取，不代表互联网可达或系统代理已开启。速率仅包含内核流量，显示使用 1024 进制。规则模式可能同时使用不同出口，因此只观察所选策略组；嵌套组解析到最终节点，负载均衡单独标注。

## 数据与连接

所有请求只读，不切换模式、不修改系统代理、不修改 Clash 配置。自动读取 `%APPDATA%/io.github.clash-verge-rev.clash-verge-rev/clash-verge.yaml`，其次 `config.yaml`，兼容旧版配置目录。服务模式识别与配置具有相同安装标识的 `production` 管道。

设置保存在 `%LOCALAPPDATA%/ClashPet/settings.json`；手动密钥由 Windows DPAPI 按当前用户加密。只支持本机 HTTP 和本机命名管道。源码仓库不包含用户设置、诊断结果或真实节点名称。

## 构建和验证

```powershell
./build.ps1
& ./ClashPet.exe --self-test | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Self-test failed' }
Get-Content ./self-test-result.txt
& ./ClashPet.exe --preview | Out-Null
& ./ClashPet.exe --probe | Out-Null
```

`--self-test` 使用临时本机 HTTP / 命名管道服务验证认证、状态聚合、分块流量读取、配置解析、服务管道识别、策略组递归/循环及诊断脱敏，无需运行 Clash Verge。测试环境必须允许本机连接。

`--preview` 生成示例数据预览；`--probe` 只读验证真实自动连接，失败返回非零码。诊断结果文件由 `.gitignore` 排除。

| 文件 | 职责 |
| --- | --- |
| `Pet.cs` | Mica 绘制、窗口、交互、设置和命令入口 |
| `Pet.xaml` | 无阴影状态卡和可键盘操作的按钮 |
| `Core.cs` | 本机 API、状态快照、脱敏 JSON、自检 |
| `build.ps1` | Windows 自带 C# 编译器构建 |

## 开源

[MIT License](LICENSE)。代码与 Mica 像素形象均为本项目原创，不包含 Clash Verge 或 Codex 的图像资源。视觉灵感来自紫色猫耳和小型终端宠物。

参考：[Clash Verge](https://www.clashverge.dev/)、[Mihomo API](https://wiki.metacubex.one/api/)。独立项目，与 Clash Verge、OpenAI 无隶属关系。
