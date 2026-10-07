# Clash Pet

Windows 像素风桌面宠物：Clash Verge 的紫色猫耳元素，结合小方块机器人轮廓。原创矢量像素绘制，带浮动、眨眼动画，无需下载素材或安装第三方依赖。

## 使用

双击 `ClashPet.exe`。Windows 10/11 自带的 .NET Framework 4.8 即可运行。

- 显示内核在线状态、节点名称、上下行速率，以及 **全局 / 规则 / 直连** 模式高亮。
- 每秒读取状态，离线清空速率与模式，恢复后自动重连。速度使用 1024 进制，统计范围为 Mihomo 内核流量。
- 自动读取 `%APPDATA%/io.github.clash-verge-rev.clash-verge-rev/clash-verge.yaml`，其次读取 `config.yaml`；兼容旧 Clash Verge 配置目录。优先连接命名管道，也支持本地 HTTP API。
- 服务模式下若配置中的 `sidecar-release` 管道不存在，会识别相同安装标识的 `production` 运行管道，不连接其他实例。
- 拖动宠物移动；双击宠物收起 / 展开信息卡；右键设置置顶或退出；Esc 退出。
- 点击 `···` 或 Ctrl+, 打开连接与策略组设置。自动检测不适用时输入 Clash Verge 中的本地 API 地址和密钥。地址留空恢复自动检测。
- 规则模式可以同时使用不同出口，显示的是设置中所选策略组的当前节点。未选择时观察第一个非 GLOBAL 策略组；组名显示在状态行，完整名称可悬停查看。嵌套策略组自动解析，负载均衡单独标注。
- 三种模式仅作显示；本程序不会切换代理、改写 Clash 配置或设置开机启动。内核在线不等于系统代理或 TUN 已开启。

设置和窗口位置保存在 `%LOCALAPPDATA%/ClashPet/settings.json`。手动填写的密钥使用 Windows DPAPI 按当前用户加密，不写入项目文件或诊断结果。

## 编译和验证

```powershell
./build.ps1
& ./ClashPet.exe --self-test | Out-Null
Get-Content ./self-test-result.txt
& ./ClashPet.exe --preview | Out-Null
& ./ClashPet.exe --probe | Out-Null
```

`--self-test` 包含数值格式、配置字段、策略组递归/循环和 HTTP 分块解析检查，并启动临时本机 HTTP / 命名管道服务，验证三个读取接口及认证。无需运行 Clash Verge。

`--preview` 输出使用示例数据的 `preview.png`；`--probe` 检查真实 Clash Verge 连接，成功写入 `probe-result.txt`，失败写入 `diagnostic-result.txt` 并返回非零退出码。尚未配置或启动 Clash Verge 时，连接失败属于正常情况。

源代码：`Pet.cs`（窗口、设置、像素绘制）、`Pet.xaml`（信息卡）、`Core.cs`（只读 API 和自检）。使用 Windows 自带 C# 编译器，无需 .NET SDK、npm 或 NuGet。

参考：[Clash Verge Logo](https://www.clashverge.dev/assets/logo.png)、[Mihomo API 文档](https://wiki.metacubex.one/api/)。本项目为独立桌面伴侣，非官方产品。
