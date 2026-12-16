<p align="center"><img src="./logo.png" width="100" alt="Typedown"></p>

# Typedown

**简体中文** · [English](README.en.md)

Typedown 是 Windows 上的所见即所得 Markdown 编辑器。可以直接在排好版的页面上写作，也可以随时切换到源码。保存的是普通的 `.md` 文件。

**[Typedown · Windows 下载](https://github.com/flintt/Typedown/releases/latest)** · **[Typeleaf · 微软商店](https://apps.microsoft.com/detail/9nxbvhm4k005)** · **[Typedown-Uno · Linux / macOS 下载](https://github.com/flintt/Typedown-Uno/releases/latest)**

[中文使用指南](docs/user-guide.md) · [English user guide](docs/user-guide.en.md) · [版本记录](https://github.com/flintt/Typedown/releases)

## 下载与安装

支持 Windows 10 1903 及以上版本和 Windows 11。大多数 Intel、AMD 电脑选 **x64**，搭载 Snapdragon 等 ARM 处理器的 Windows 电脑选 **ARM64**。每种架构都有以下三种包。[下载页](https://github.com/flintt/Typedown/releases/latest)

| 适合的场景 | 在发布附件中选哪个文件 |
| --- | --- |
| 日常安装和升级 | `Typedown-windows-*.exe`，按安装向导操作 |
| 想先试用便携版 | `Typedown-portable-*.zip`，解压后运行 `Typedown.exe` |
| 需要 MSIX 旁加载 | 对应架构的 `.msix` 和同一版本的 `Typedown-signing-certificate.cer`，按发布说明导入证书后安装 |

**Typeleaf** 是本仓库 Typedown 的微软商店版，两者共享 Markdown 编辑器核心。

<a href="https://apps.microsoft.com/detail/9nxbvhm4k005?referrer=appbadge&amp;mode=direct"><img src="https://get.microsoft.com/images/zh-cn%20dark.svg" width="200" alt="从 Microsoft Store 获取 Typeleaf"></a>

## 开始使用

- **写一篇文档。** 把 Markdown 文件拖进窗口，直接编辑正文。用大纲跳到标题，切到阅读模式看成稿。[中文使用指南](docs/user-guide.md)
- **管理一组笔记。** 用「文件 → 打开文件夹」打开笔记目录，按 `Ctrl+Shift+F` 搜索文件名和正文。常用文件和文件夹可以加入收藏。
- **导出或在手机上接着读。** 在「文件 → 导出」选择 PDF 或 HTML。要在手机上读带公式和图表的文档，先用「手机阅读…」配对，再点「发送到手机」。[手机阅读指南](docs/user-guide.phone.md)
- **调整外观。** 在「视图 → 主题」里切换配色，也可以导入自己的 CSS。[自定义主题](docs/custom-theme.md) · [在线配色工具](https://flintt.github.io/Typedown/)
- **让脚本或 AI 助手编辑文档。** 在「设置 → 常规」启用「允许本机自动化」，然后使用随应用提供的 `typedownctl` 命令行工具或 MCP 服务。[命令行](docs/automation.md) · [PowerShell 和 Python 示例](docs/automation-examples/README.md) · [MCP 配置](docs/automation-mcp.md)

## 界面截图

| 可视编辑 | 源码模式 |
| :---: | :---: |
| ![可视编辑中的 Markdown 文档](docs/media/visual.png) | ![同一文档的 Markdown 源码](docs/media/source.png) |
| **文档大纲** | **深色主题** |
| ![在侧栏中浏览文档大纲](docs/media/outline.png) | ![深色主题下的编辑窗口](docs/media/dark.png) |

## 开发与反馈

Windows 宿主使用 WinUI 3 和 .NET 10，编辑区通过 WebView2 加载。首次编译可从编辑器构建说明开始。[Build from source](Dev/Typedown.Editor/README.md) · [打包与发布](PACKAGING.md) · [文档索引](docs/README.md)

反馈问题时请附「设置 → 关于」里的版本号、复现步骤和一小段能触发问题的 Markdown。需要附日志时，在同一页点「打开日志文件夹」即可。本仓库由 Claude Code 协助处理反馈，维护者负责验收。提交较大的改动前，欢迎先在 issue 里讨论。[反馈问题或建议](https://github.com/flintt/Typedown/issues/new/choose)

本项目沿用[上游 Typedown](https://github.com/byxiaozhi/Typedown) 的 MIT 许可证，所见即所得编辑内核来自 MarkText 的 Muya。[许可证](LICENSE) · [第三方声明](ThirdPartyNotices.txt) · [上游原版商店页面](https://apps.microsoft.com/detail/9p8tcw4h2hb4)
