# RapidDesk

Windows 托盘截图、**完全离线的本地 OCR 文字识别**与可选 AI 翻译工具。

**OCR 使用 RapidOCR + ONNX Runtime，在本机 CPU 上完成。识别不需要网络、API Key、GPU 或本地大语言模型，也不会把截图发到云端。** 只有主动使用 AI 翻译时，才会把待翻译文字发送给你配置的服务。

## 支持的功能

- **本地 OCR**：快捷键框选屏幕、识别中英文，完成后自动复制；也支持打开图片、粘贴图片和拖入图片。
- **独立截图**：虚线选框、轻遮罩、多显示器截图，截图后自动复制图片。
- **安静驻留托盘**：识别和翻译不打开设置页，不弹系统通知、不播放提示音；需要设置时从托盘打开。识别时显示代码绘制的小猫动画。
- **可配置全局快捷键**：分别设置 OCR、截图、外语译中文、中文译外语。
- **选中文字直接翻译**：在浏览器等应用选中文字后按快捷键，自动取词；没有新选区时读取剪贴板。
- **立即显示译文浮窗**：按键时先在鼠标附近显示窗口，等待期间显示取词或服务正在思考的状态；完成后替换为译文并复制。
- **可拖动、缩放、置顶**：译文返回后不会重新移动窗口，便于与原文对照。
- **钉住多个译文窗口**：点击右上角红色图钉后窗口独立保留，继续按翻译快捷键会打开新窗口。可连续固定多个窗口，各自通过右上角 × 关闭；固定窗口不响应快捷键、Esc 或 Alt+F4 关闭。取词结束后即可固定，包括正在等待服务返回的窗口。
- **避免重复翻译**：相同原文与服务配置复用成功结果；相同的进行中请求共用一次 API 调用。缓存只存内存，最近 128 条、最多 200 万字符，退出后清空。
- **独立处理窗口结果**：等待中的多个窗口各自更新；较旧请求完成时不会覆盖较新操作的剪贴板。
- **DeepSeek / OpenAI / 兼容接口**：可配置服务地址、模型、API Key。中文端固定简体中文，另一端可从英语切换为日语、韩语、德语等语言。
- **可选开机自启动**：默认勾选，当前用户登录后启动；可在设置中关闭，无需管理员权限。

普通、未固定的译文窗口可再次按翻译快捷键关闭。关闭等待中的窗口会撤销它的请求订阅；其他窗口仍需要同一结果时，该请求会继续。退出程序会关闭所有窗口。

## 便携运行

便携版采用“小 EXE 启动器 + 同目录依赖和模型”的方式，不把整个环境塞进单个 EXE。**客户端无需安装或填写 Python 路径**。

1. 解压整个便携目录，双击 `RapidDesk.exe`，不要只复制 EXE。
2. 程序驻留右下角托盘，双击托盘图标打开设置。
3. OCR 和截图可直接离线使用；翻译需单独配置 API。
4. 如需关闭自动启动，取消“开机自动启动”并保存。移动目录后手动启动一次，以更新启动项路径。

本仓库发布源码与构建脚本，不包含个人 API Key、运行时、模型二进制或已构建安装包。下方说明如何生成便携目录。

### 默认快捷键

| 功能 | 新安装默认值 |
| --- | --- |
| 截图并 OCR | `Ctrl+Alt+A` |
| 仅截图 | `Ctrl+Alt+S` |
| 外语 → 简体中文 | `Ctrl+Alt+C` |
| 简体中文 → 配对外语 | `Ctrl+Alt+E` |

全部可修改，例如改为 `Alt+C` / `Alt+V`。升级保留已有配置。如组合键被其他程序占用，请在设置查看注册状态并更换。

## DeepSeek API 申请与配置

**OCR 不需要申请 API。以下步骤仅用于联网翻译。**

- [DeepSeek 官方：首次调用 API（申请与调用说明）](https://api-docs.deepseek.com/zh-cn/)
- [DeepSeek 平台：创建 / 管理 API Key](https://platform.deepseek.com/api_keys)
- [DeepSeek 官方价格与模型说明](https://api-docs.deepseek.com/zh-cn/quick_start/pricing/)

1. 登录 DeepSeek 开放平台，在 API Keys 页面创建密钥，并按平台要求开通计费 / 充值。
2. 从 RapidDesk 托盘打开“快捷键与 AI 设置”，选择 `DeepSeek`。
3. 服务地址填写 `https://api.deepseek.com`，粘贴自己的 API Key。
4. 模型填写账号当前可用的聊天模型名称。程序预填 `deepseek-chat`；平台模型可能变更，请以官方文档和账号权限为准。目前官方文档也列出 `deepseek-flash` 等模型，可在设置中替换。
5. 保存后选中文字，按外语译中文或中文译外语快捷键。

DeepSeek 网页聊天账号或聊天额度不等于 API 调用额度，费用由你配置的 API 服务收取。窗口中的“DeepSeek 正在思考”表示正在等待接口返回，不代表程序开启了特定推理模式。

OpenAI 和其他兼容服务使用相同设置流程：填写对应 API Key、模型和 HTTPS 服务地址。接口须兼容 `/chat/completions` 及 `choices[0].message.content` 响应。无需为 OCR 配置这些服务。

## Windows 兼容性

| 环境 | 状态 |
| --- | --- |
| Windows 11 x64 | 本机验证过识别、截图、快捷键和翻译；固定多窗口已完成无界面逻辑回归，仍欢迎实机反馈 |
| Windows 10 x64 | 目标支持，尚未实机验证 |
| Windows 8.1 x64 | 目标支持，尚未实机验证 |
| Windows 7 SP1 x64 | 目标支持，尚未实机验证；需相应系统更新 |
| 32 位 Windows | 不支持 |

- 界面使用 .NET Framework 4.0 API，需系统安装 .NET Framework 4.x，建议 4.8；Windows 7 不一定自带。
- OCR 使用嵌入式 CPython 3.8.10、ONNX Runtime 1.10.0 及固定版本依赖；便携包随附必要的 VC2019 / UCRT DLL，减少客户端额外安装。
- Windows 7 可能需要 SP1、DLL 加载和其他系统补丁。在线翻译还依赖系统 TLS 1.2 与有效根证书；附带 DLL 无法替代系统更新。
- 普通桌面应用可使用置顶浮窗；系统安全桌面、管理员权限隔离等场景受 Windows 限制。

旧系统兼容性是构建目标，不能把“使用旧版运行时”当作已通过所有旧系统实测。

## 从源码构建

构建机建议使用 Windows 10/11 x64，准备 .NET Framework 4.x（含 `csc.exe`）、Python 3.8+ 与 pip、7-Zip，以及 Windows SDK 的 UCRT 重分发文件和许可。**这些开发依赖不要求最终用户另装 Python。**

在仓库根目录执行 PowerShell：

```powershell
# 下载固定依赖，提取并校验 OCR 模型，准备应用目录内的微软运行库。
# 参数中的 SDK 版本路径应替换成构建机实际安装的位置。
.\tools\Prepare-Runtime.ps1 -SdkLicense 'C:\Program Files (x86)\Windows Kits\10\Licenses\10.0.26100.0\sdk_license.rtf'

# 不打开窗口、不调用外部翻译服务的回归检查。
.\tests\Run-Headless.ps1

# 编译正常应用，不启用界面自动测试入口。
.\Build.ps1 -OutputDirectory .package-build

# 生成新的便携目录，输出目录必须不存在。
.\runtime\python.exe -I -B .\tools\package_minimal.py --output .\dist\RapidDesk-Portable-x64
```

`Prepare-Runtime.ps1` 还接受 `-SevenZip`、`-UcrtDir`、`-SdkLicense`、`-IndexUrl` 参数。模型提取脚本从 RapidOCR 1.2.3 / 1.4.4 官方 PyPI wheel 提取三个实际使用的模型，并核对 wheel 与模型 SHA-256；不会替换成不同检测模型。首次准备依赖需要联网，准备完后 OCR 可以断网运行。

构建完成后启动 `dist\RapidDesk-Portable-x64\RapidDesk.exe`。不要给正常构建添加 `-IncludeUiTests`；正常启动不会执行自动弹窗或界面测试。

### 源码布局

- `src/`：WinForms 界面、快捷键、浮窗、翻译和本地 OCR 进程。
- `tools/`：依赖准备、模型校验、精简便携目录生成。
- `tests/`：无界面回归检查；HTTP 传输测试仅使用本机回环地址与虚构密钥。
- `requirements-win7.txt`：面向旧系统的固定 Python 依赖。

## 数据与隐私

OCR 的图片与识别在本机处理；可选在线翻译会发送待翻译文字到所配置的 API 服务。选区翻译会模拟复制，识别 / 翻译成功后自动写入剪贴板。

设置保存在 `%LOCALAPPDATA%\RapidDeskTrial\settings.json`，API Key 使用 Windows 当前用户 DPAPI 加密，换电脑或用户后需重填。译文缓存不写磁盘。运行阶段日志仅保留最近 80 条，不记录原文、译文、API Key 或接口地址。

## 源码与第三方组件

本项目目前**仅公开源码，暂不提供项目许可证**；公开可见不等于授予任意再分发或商业使用许可。第三方依赖仍按其原有许可证使用，详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。界面与应用代码独立实现，未使用天若 OCR 的程序集或资源。
