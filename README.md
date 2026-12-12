# 轻书柜 · BunkoShelf

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D6?style=flat-square)](https://github.com/lianrene/BunkoShelf/releases)
[![Framework](https://img.shields.io/badge/.NET%20Framework-4.x%20WPF-512BD4?style=flat-square)](#从源码编译)
[![Dependencies](https://img.shields.io/badge/Dependencies-Zero-2E8B57?style=flat-square)](#技术亮点)
[![License](https://img.shields.io/badge/License-MIT-A31F34?style=flat-square)](./LICENSE)

**轻书柜（BunkoShelf）** 是一款专为轻小说与文库本打造的 **Windows 原生 3D 多格式电子书架与阅读器**。  
采用纯 C#、Windows 内置 .NET Framework 4.x WPF 与原生 Direct2D PDF 引擎编写，**零第三方依赖**，编译为单文件（约 350 KB），开箱即用。

> A zero-dependency, native Windows WPF 3D multi-format bookshelf and Japanese bunkobon reader (EPUB / TXT / PDF / MOBI / AZW3 / DOCX / MD / HTML / FB2 / CBZ / ZIP) featuring tactile 3D book pull-out & curved page-turn physics, authentic vertical right-to-left typography with Ruby (furigana), smooth font/page zoom, highlights & notes, native TTS read-aloud, and a single ~350 KB executable.

![轻书柜 · 昼间素宣画廊](docs/screenshots/gallery-daylight.png)

---

## 核心特性

### 1. 「无书柜」画廊书脊墙
- **真实比例书脊**：根据每本书的实际字数与估算页数动态计算书脊厚度，从封面自动提取主色调并生成带腰封细节的文库本书脊。
- **丝滑交互体验**：采用预烘焙径向接触阴影与冻结画刷（零每册实时模糊开销），大量藏书下仍保持流畅帧率；支持**自由拖拽重排**、实时检索与 5 种排序方式（手动排序 / 最近阅读 / 书名 / 最近添加 / 阅读进度）。
- **双画廊氛围**：一键切换 **昼间 · 素宣画廊** 与 **静夜 · 墨石书斋**，支持 PerMonitorV2 高 DPI 显示。

### 2. 3D 拟真取书与曲面翻页舞台
- **无缝抽出鉴赏**：基于 WPF `Viewport3D` 与 22° 长焦透视相机，点击任意书脊即从原位抽出悬浮展示，右侧呈现无边框杂志风规格信息（页数、书脊纸厚、阅读进度与简介），支持在线编辑书目元数据、封面图片、书脊风格与配色。
- **拟真翻页物理**：还原日系文库本 **右开（右開き）** 铰链翻盖，阅读翻页使用 28 段双面曲面网格与动态投射阴影，流畅呈现纸张弯曲与正反面透显效果。

### 3. 地道文库本排版与专业级阅读器
- **日系竖排右开 & 现代横排两端对齐**：支持竖排字形映射、角标点、纵中横、长西文 90° 旋转、避头尾禁则、Ruby（振り仮名）注音，以及 **双页对开 / 单页专注** 自由切换。
- **全格式自由缩放（字号 + 高清页面缩放）**：
  - 流式书籍支持 **`12 – 36 pt`** 大跨度字号无级滑块与 **`Ctrl + 滚轮`** / `Ctrl + +/-/0` 快捷缩放、行距/栏距三档、页边距三档、字重增强、**宋体 / 黑体 / 楷体 / 仿宋 + 本机任意系统字体**，以及基于 Windows `LCMapStringEx` 的实时 **简繁一键转换**。
  - **PDF / CBZ / 扫描图像版 EPUB** 自动识别为图像版式书籍，直接启用 **`80% – 300%` 高清页面无级缩放 + 鼠标拖拽平移**，并在墨夜模式下支持 **扫描/PDF 护眼反色**（暖暗炭底 + 柔银字色）。
- **划词高亮、批注与导出**：正文支持鼠标划词复制（`Ctrl+C`）、赤陶/琥珀/苔藓三色和纸高亮划线与内联批注；三栏抽屉（**目录 + 关键词筛选 / 书签 / 笔记**）支持一键导出 Markdown 笔记。
- **完整阅读辅助**：4 款矿物和纸色卡（**宣白 / 暖米 / 青瓷护眼 / 墨夜**）、点击底栏页码直达（`Ctrl+G`）、章节快切（`[` / `]`）、跳转位置历史回退（`Alt+←/→`）、原生 Windows SAPI5 **语音听书朗读（`F5`）**、**自动翻页（`A`）**、阅读时长与剩余时间统计，以及全屏彩插灯箱（LRU 懒解码）。

### 4. 原生多格式全兼容（零外部依赖）
- **流式电子书**：完整支持 **EPUB 2/3**、**TXT**（自动识别 UTF-8 / GB18030 / GBK / Big5 / Shift-JIS / UTF-16 防乱码、智能分章、支持青空/なろう `｜漢字《かんじ》` 注音与同目录封面）、**MOBI / AZW / AZW3 / KF8 / PRC**（纯 C# PalmDB + PalmDOC LZ77 解压、KF8 `BOUNDARY`、EXTH 元数据封面、`recindex`/`kindle:embed` 插画，以及清晰的 DRM 保护提示）、**DOCX**（OpenXML 标题分章、`<w:ruby>` 振假名、按需解码内嵌插画）、**Markdown**（YAML Frontmatter 与本地插画）、**HTML / XHTML**（`<ruby>` 与 Base64/相对插画）、**FB2**（FictionBook 2 XML 与内嵌封面插画）。
- **固定版式与图集**：原生接入 Windows 10/11 内置 Direct2D `Windows.Data.Pdf` 渲染 **PDF**（真实页数映射书脊厚度、首页作封面、14 页 LRU 按需高清渲染、支持 3D 翻页与右翻/左翻切换）；智能识别 **CBZ / ZIP**（支持自然数字排序的漫画/画集卷册与文件夹目录、`.fb2.zip`、压缩 `.epub` 及多章节文本合集包）。

### 5. 单文件便携 & 容灾持久化
- **零安装绿色运行**：全部藏书、封面缓存与阅读进度以相对路径保存在程序同级目录（`Library/`、`Covers/`、`library.json`），采用原子写入与 `.bak` 自动恢复机制；即使原文件移动也能温和提示重连，不误删进度。
- **开箱示例书库**：首次启动自动生成 6 本不同厚度的标准 EPUB 3 轻小说演示文件，立刻体验书脊厚薄对比、插画灯箱与 3D 翻页。

---

## 界面预览

| 3D 书籍抽出鉴赏 | 静夜 · 墨石书斋 |
| :---: | :---: |
| ![3D 鉴赏](docs/screenshots/book-inspect-3d.png) | ![静夜画廊](docs/screenshots/gallery-obsidian.png) |

| 日系竖排文库阅读（含插画） | 28 段 3D 曲面翻页 |
| :---: | :---: |
| ![竖排阅读](docs/screenshots/reader-vertical-bunko.png) | ![3D 翻页](docs/screenshots/reader-pageflip-3d.png) |

| 现代横排与排版设置面板（Aa） |
| :---: |
| ![横排与排版面板](docs/screenshots/reader-horizontal-typography.png) |

---

## 快速开始

### 方式一：直接下载运行（推荐）
1. 前往 [**Releases**](https://github.com/lianrene/BunkoShelf/releases) 下载最新版 `BunkoShelf.exe`。
2. 放进任意文件夹双击运行即可（首次运行会自动生成 6 本演示文库本）。
3. 点击右上角 **「+ 导入藏书」**，或直接将 `.epub` / `.txt` / `.pdf` / `.mobi` / `.azw3` / `.docx` / `.md` / `.html` / `.fb2` / `.cbz` / `.zip` 文件拖入窗口（亦支持命令行传入路径直接打开）。

### 方式二：从源码编译
无需安装 Visual Studio 或 .NET SDK，仅需 Windows 自带的 PowerShell 与 .NET Framework 4.x：

```powershell
git clone https://github.com/lianrene/BunkoShelf.git
cd BunkoShelf
.\build.ps1
```

编译完成后将生成 `dist\BunkoShelf.exe`（约 350 KB），直接运行即可：

```powershell
.\dist\BunkoShelf.exe
```

> **运行环境要求**：Windows 10 / 11（64 位，系统已预装 .NET Framework 4.x）。建议安装思源宋体 / 思源黑体（Noto Serif SC / Noto Sans SC）以获得最佳文库本排版观感。

---

## 快捷键一览

| 场景 | 快捷键 | 功能 |
| :--- | :--- | :--- |
| 全局 | `F11` | 切换全屏模式 |
| 书架 | `Ctrl + F` | 聚焦书架搜索框 |
| 3D 鉴赏 | `Enter` / `Space` | 翻开阅读当前书籍 |
| 3D 鉴赏 | `Esc` | 将书籍放回书架原位 |
| 阅读器 | `Space` / `PgDn` / `↓` / 滚轮向下 | 翻至下一页（对开） |
| 阅读器 | `PgUp` / `↑` / 滚轮向上 | 翻至上一页（对开） |
| 阅读器 | `←` / `→` | 翻页（竖排右开模式自动反向适配） |
| 阅读器 | `Ctrl + 滚轮` / `Ctrl + / −` | 放大或缩小字号（PDF / 扫描书为高清页面缩放） |
| 阅读器 | `Ctrl + Shift + 滚轮` / `Ctrl + 0` | 任意书籍画幅缩放（80%–300%）/ 一键复原 |
| 阅读器 | `Ctrl + ← / →` 或 `[` / `]` | 快速切换上一章 / 下一章 |
| 阅读器 | `Alt + ← / →` | 返回跳转前原位 / 前进 |
| 阅读器 | `Ctrl + G` | 弹出页码直达输入框 |
| 阅读器 | `Ctrl + F` / `Ctrl + D` / `Ctrl + C` | 全书搜索 / 添加取消书签 / 复制划词 |
| 阅读器 | `F5` / `A` / `F1` | 语音听书朗读 / 自动翻页 / 快捷键一览 |
| 阅读器 | `Esc` | 依次关闭插画灯箱 / 浮层 / 复原缩放 / 返回书架 |

---

## 项目结构

```text
BunkoShelf/
├── build.ps1                     # 零依赖构建脚本（直接调用系统 csc.exe）
├── src/
│   ├── Program.cs                # 程序入口、命令行多格式打开、WinRT 退出保护与自动化截图钩子
│   ├── MainWindow.cs             # 主窗口、无边框顶栏、3D 鉴赏编辑面板与流程调度
│   ├── BookshelfView.cs          # 「无书柜」画廊书脊墙与拖拽排序
│   ├── Book3DStage.cs            # WPF Viewport3D 舞台、取书动画与 28 段曲面翻页
│   ├── ReaderView.cs             # 阅读器视图、缩放平移画布、划词批注、Aa 面板、听书与自动翻页
│   ├── ReaderTools.cs            # 简繁转换（LCMapStringEx）、墨夜反色滤镜、SAPI5 听书与笔记导出
│   ├── BookPaginator.cs          # 竖排右开 / 横排精排引擎、划词命中检测、高亮渲染与固定版式缩放
│   ├── BookTextureFactory.cs     # 书脊/封面/腰封纹理与矢量应用图标生成
│   ├── BookImporter.cs           # 多格式统一导入路由与文件魔数兜底识别
│   ├── EpubParser.cs             # EPUB 2/3 解析器（OPF、NCX/NAV 目录、XHTML 与插画）
│   ├── TextAndDocParsers.cs      # TXT（CJK 编码识别）、DOCX、Markdown、HTML、FB2 解析器
│   ├── MobiParser.cs             # 纯 C# Kindle MOBI / AZW / AZW3 / KF8 / PRC 解析器
│   ├── FixedPageParsers.cs       # 原生 Windows Direct2D PDF 与智能 CBZ / ZIP 归档解析器
│   ├── LibraryManager.cs         # 书库持久化（相对路径、原子写入与 .bak 恢复）
│   ├── DemoBookGenerator.cs      # 内置 6 本标准 EPUB 3 演示轻小说生成器
│   ├── Models.cs                 # 数据模型、设计 Token、Ruby 文本编码与工具类
│   └── app.manifest              # Windows 10/11 兼容性与 PerMonitorV2 DPI 声明
└── docs/
    └── screenshots/              # 界面预览截图
```

---

## 技术亮点

- **零外部依赖**：仅引用 Windows 原生 WPF、.NET Framework 4.x 系统程序集（`PresentationCore`、`PresentationFramework`、`WindowsBase`、`System.IO.Compression` 等）及 Windows 10/11 系统自带 WinMetadata（`Windows.Data.Pdf`）。
- **低内存与高性能**：3D 舞台复用阴影材质与曲面网格实现零逐帧堆分配；插画采用 LRU 缓存按需解码；书脊阴影采用冻结渐变画刷避免 WPF 软件光栅模糊卡顿。

---

## 开源协议

本项目基于 [MIT License](./LICENSE) 开源，欢迎 Star、Fork 与提交 Pull Request。
