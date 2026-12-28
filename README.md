# 终末地工业半自动集成系统

> 如你所见这是一个史山，里面包含了一键解包安装和管理系统目前在测试阶段，后续会更新其他功能

面向 **SCP: Secret Laboratory 本地私服** 的 Windows 服主控制台。软件通过 LabAPI 插件和本地配置文件读取服务器状态，并提供插件、管理员、封禁、日志、插件管理与手机端联动等功能。

> 本项目与 Northwood Studios、SCP: Secret Laboratory 官方无关。使用前请自行确认所在服务器的规则与第三方素材的授权。

## 主要功能

- 服务器监控：在线人数、TPS、延迟、对局时长
- 管理员操作记录与封禁管理（手动解封）
- 自动备份、服务器重启
- LabAPI 插件管理、插件导入流水线与离线兼容性测试
- 自定义玩家称号、管理员名单编辑
- 安卓手机端连接：同一局域网直连，或通过公网 HTTPS 临时隧道跨网络访问（电脑端软件必须保持运行）

## 环境要求

- Windows 10/11 x64
- .NET 8 SDK（构建）
- SCP:SL Dedicated Server + LabAPI 2.x
- 可选：Git for Windows（`ssh.exe`，手机端公网远程连接需要）

## 构建

```powershell
dotnet build EndfieldIndustry.csproj -c Release
```

生成文件位于 `bin\Release\net8.0-windows\`。也可以使用 `dotnet publish` 发布自包含版本，发布时请保留 `Assets` 与 `Docs` 目录。

运行前需要准备自己的 SCP:SL 服务器与 LabAPI，并在软件「环境设置」中确认服务器根目录、LabAPI 根目录、端口及重启计划任务。

## 数据与隐私

软件运行后产生的设置、日志、备份、离线测试沙盒、手机端配对码等全部保存在程序目录的 `Data\`，不在本仓库中：

```gitignore
bin/
obj/
Data/
*.log
*.user
*.pdb
```

请勿把 `Data\` 上传到任何公开仓库。首次启动的教程、使用警告和环境扫描确认均为本地流程。

## 说明

- 手机端公网远程连接利用本机 `ssh.exe` 建立临时 HTTPS 隧道（localhost.run 免费服务）；只在电脑端软件运行期间有效，地址可能变化。
- 本项目只包含 Windows 桌面端源码。手机端项目与服务器插件需另外部署。
- 详细使用说明见 [`Docs/使用教程.txt`](Docs/使用教程.txt) 和 [`Docs/手机端使用说明.txt`](Docs/手机端使用说明.txt)。

## 反馈

- GitHub：**[xiaoxi991](https://github.com/xiaoxi991)**
- 仓库：[**半自动集成系统**](https://github.com/xiaoxi991/banzidongjichengxitong)
- 问题反馈：[GitHub Issues](https://github.com/xiaoxi991/banzidongjichengxitong/issues)

欢迎通过 GitHub Issues 提交 Bug、使用问题和功能建议。

## 许可

[MIT](LICENSE)
