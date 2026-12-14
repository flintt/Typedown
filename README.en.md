<p align="center"><img src="./logo.png" width="100" alt="Typedown"></p>

# Typedown

[简体中文](README.md) · **English**

Typedown is a WYSIWYG Markdown editor for Windows. Write directly on the formatted page or switch to the Markdown source at any time. Your documents are saved as ordinary `.md` files.

**[Typedown for Windows](https://github.com/flintt/Typedown/releases/latest)** · **[Typeleaf on the Microsoft Store](https://apps.microsoft.com/detail/9nxbvhm4k005)** · **[Typedown-Uno for Linux / macOS](https://github.com/flintt/Typedown-Uno/releases/latest)**

[English user guide](docs/user-guide.en.md) · [中文使用指南](docs/user-guide.md) · [Release notes](https://github.com/flintt/Typedown/releases)

## Download and install

Typedown runs on Windows 10 version 1903 or later and Windows 11. Choose **x64** for most Intel and AMD PCs, or **ARM64** for a Windows PC with an ARM processor such as Snapdragon. Pick one of the following packages for your architecture from the [latest release](https://github.com/flintt/Typedown/releases/latest).

| To… | Choose… |
| --- | --- |
| Install or upgrade Typedown | `Typedown-windows-*.exe` and follow the installer |
| Try the portable build | `Typedown-portable-*.zip`, then extract it and run `Typedown.exe` |
| Sideload an MSIX | The `.msix` for your architecture and `Typedown-signing-certificate.cer` from the same release. Follow the certificate instructions in the release notes before installing. |

**Typeleaf** is the Microsoft Store edition of this Typedown fork and shares its Markdown editor core.

<a href="https://apps.microsoft.com/detail/9nxbvhm4k005?referrer=appbadge&amp;mode=direct"><img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Get Typeleaf from the Microsoft Store"></a>

## Get started

- **Write a document.** Drag a Markdown file into the window to edit it. Use the outline to jump to a heading or switch to reading mode to review the finished page. [User guide](docs/user-guide.en.md)
- **Work with a folder of notes.** Choose **File → Open Folder** and press `Ctrl+Shift+F` to search file names and contents. Add frequently used files or folders to your favorites.
- **Export or read on your phone.** Choose PDF or HTML under **File → Export**. To read a document with its formulas and diagrams on your phone, pair it under **Phone reading…** and choose **Send to phone**. [Phone reading guide](docs/user-guide.phone.en.md)
- **Customize the editor.** Choose a color scheme under **View → Theme** or import your own CSS. [Theme guide (Chinese)](docs/custom-theme.md) · [Online theme designer](https://flintt.github.io/Typedown/)
- **Edit with a script or an AI assistant.** Enable **Allow local automation** under **Settings → General**, then use the bundled `typedownctl` command or its MCP server. [CLI guide (Chinese)](docs/automation.md) · [PowerShell and Python examples](docs/automation-examples/README.md) · [MCP setup (Chinese)](docs/automation-mcp.md)

## Screenshots

| Formatted editing | Source mode |
| :---: | :---: |
| ![A Markdown document in the formatted editor](docs/media/visual.png) | ![Markdown in the source editor](docs/media/source.png) |
| **Document outline** | **Dark theme** |
| ![Browsing document headings in the sidebar](docs/media/outline.png) | ![The editor with a dark theme](docs/media/dark.png) |

## Development and feedback

The Windows app uses WinUI 3 and .NET 10. WebView2 hosts the editor. [Build from source](Dev/Typedown.Editor/README.md) · [Packaging and releases (Chinese)](PACKAGING.md) · [Documentation index (Chinese)](docs/README.md)

When reporting a problem, include the version shown under **Settings → About**, steps to reproduce it, and a small Markdown sample. To attach a log, select **Open Log Folder** on the same page. Claude Code helps handle reports, and the maintainer verifies the changes. For a larger contribution, please discuss it in an issue first. [Report a bug or request a feature](https://github.com/flintt/Typedown/issues/new/choose)

Typedown uses the MIT license from the [upstream project](https://github.com/byxiaozhi/Typedown). The formatted editor is based on MarkText’s Muya. [License](LICENSE) · [Third-party notices](ThirdPartyNotices.txt) · [Upstream Store listing](https://apps.microsoft.com/detail/9p8tcw4h2hb4)
