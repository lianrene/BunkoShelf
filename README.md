# 轻书柜 · BunkoShelf

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D6?style=flat-square)](https://github.com/lianrene/BunkoShelf/releases)
[![Framework](https://img.shields.io/badge/.NET%20Framework-4.x%20WPF-512BD4?style=flat-square)](#从源码编译)
[![Dependencies](https://img.shields.io/badge/Dependencies-Zero-2E8B57?style=flat-square)](#技术亮点)
[![License](https://img.shields.io/badge/License-MIT-A31F34?style=flat-square)](./LICENSE)

**轻书柜（BunkoShelf）** 是一款专为 **深度精读与轻小说文库本** 打造的 **Windows 原生 3D 多格式电子书架与思辨书桌**。  
采用纯 C#、Windows 内置 .NET Framework 4.x WPF 与原生 Direct2D PDF 引擎编写，**零第三方依赖**，编译为单文件（约 415 KB），把电子书还给真实的案头仪式感。

> A zero-dependency, native Windows WPF 3D bookshelf & scholar's reading desk (EPUB / TXT / PDF / MOBI / AZW3 / DOCX / MD / HTML / FB2 / CBZ / ZIP) featuring collector's series slipcases, custom Obi bands & carved vermilion Ex Libris seals, interactive 3D dog-ear bookmarks & swaying silk ribbons, optical reading loupe (`L`), zero-spoiler term & character recall (`Ctrl+Shift+R`), full-book color insert gallery (`G`), and a cross-book Commonplace Wall with 1080×1440 Washi excerpt postcard export — all in a single ~415 KB executable.

![轻书柜 · 昼间素宣画廊与系列精装书盒](docs/screenshots/01_gallery_daylight.png)

---

## 与市面上普通阅读器不同的核心体验

### 1. 极致实体书仪式感（纸、光、声、印、腰封）
- **「无书柜」画廊与精装书盒（Series Slipcase）**：按真实页数映射书脊厚度，同系列多卷自动或手动归入定制建筑风 **精装函套**，一眼呈现套系收藏与总纸厚。
- **自定义书腰评语 & 朱砂藏书印 / 阅毕章**：可为每册书撰写印在书脊与 3D 封面上的实体 **纸质书腰（Obi）**；支持自定义 1–4 字 **个人朱砂藏书印** 落款于扉页与鉴赏卡，读完一键加盖 **「阅毕」朱砂章**。
- **交互式 3D 折页角 & 中缝物理摆动丝带**：点击书页外上角即可真实 **折起 / 展开纸角书签**（随竖排右开 / 横排左开自动镜像）；中缝垂落织纹丝带，翻页时按阻尼单摆物理自然轻晃。
- **案头光影 & 零依赖原生书斋声境**：内置 **晨窗斜光 / 黄昏暖阳 / 雨夜台灯** 三种低扰案头光影，以及纯 C# 实时 PCM 合成的 **翻页纸声 / 细雨打窗 / 深夜书斋** 声境（`M` 一键切换，无需任何外部音频文件）。

### 2. 极致减法 & 深度精读工具箱
- **三境极简 `Aa` 面板 &「一书一境」**：摒弃传统阅读器 10 行杂乱表单，默认仅呈现 **3 档阅读意境预设**（`文库竖读` / `思辨精读` / `深夜静读`；扫描书与 PDF 自动切换为 `双页全览` / `宽幅精读` / `墨夜反色`）、4 款矿物纸色与核心字号/缩放滑块，其余专业排版项收纳入 **「展开排版精调 ▾」**。每本书自动独立记忆自己的阅读配置（**一书一境**）。
- **光学放大镜透镜（`L` 键）**：为密集脚注、图表与扫描版 EPUB / PDF 打造的矢量级 `1.6× – 3.8×` 浮动透镜，滚轮即时调倍，在不破坏双页全局构图的前提下洞见微末细节。
- **绝不剧透 · 已读回溯索引（`Ctrl+Shift+R` / 划词「回溯索引」）**：读长篇轻小说或学术专著忘记前文人物与术语？仅扫描 **当前阅读进度之前** 的文本，清晰标出 **「首次登场」** 并实时告知已拦截多少处后文未读剧透，点击直达原处且支持 `Alt+←` 秒回原位。
- **全书彩插与画幅画廊（`G` 键）**：一键平铺全书所有彩色插画（或固定版式画幅抽样），支持点击跳页与高清灯箱缩放保存。

### 3. 全库案头书摘墙 & 实体和纸书摘明信片
- **跨书思想卡片墙（`书架 | 书摘墙`）**：顶栏一键切至 **书摘墙**，集中检索全库赤陶 / 琥珀 / 苔藓三色划线与批注，卡片顶部呼应原书布脊色调，支持一键 **「直达原文 →」** 与导出全库 Markdown。
- **1080×1440 和纸书摘明信片**：在书摘墙、笔记抽屉或正文划词浮条中点击 **「书摘卡 / 生成明信片」**，即刻渲染含纸纤维纹理、原书书脊配色、自定义书腰评语与朱砂藏书印的高清明信片，支持素宣 / 暗夜纸卡切换、复制到剪贴板与保存 PNG。

### 4. 原生多格式全兼容（零外部依赖）
- **流式电子书**：完整支持 **EPUB 2/3**、**TXT**（UTF-8 / GB18030 / GBK / Big5 / Shift-JIS / UTF-16 自动防乱码、智能分章、青空/なろう注音）、**MOBI / AZW / AZW3 / KF8 / PRC**（纯 C# PalmDOC LZ77 & EXTH 解析）、**DOCX**、**Markdown**、**HTML / XHTML**、**FB2**。
- **固定版式与扫描图集**：原生接入 Windows 10/11 Direct2D `Windows.Data.Pdf` 渲染 **PDF**，智能解析 **CBZ / ZIP** 漫画与画集；支持 **`80% – 300%` 高清页面缩放平移** 及 **墨夜扫描/PDF 护眼反色**。
- **完整阅读辅助**：地道日系竖排右开（角标点、纵中横、避头尾、Ruby 振假名）与现代横排两端对齐、28 段 3D 曲面翻页、本机任意系统字体、简繁一键转换（`LCMapStringEx`）、原生 Windows SAPI5 **语音听书朗读（`F5`）**、**自动翻页（`A`）**、目录关键词筛选与阅读时长统计。

---

## 界面预览

| 3D 书封书腰与朱砂藏书印鉴赏 | 静夜 · 墨石书斋与「阅毕」朱砂章 |
| :---: | :---: |
| ![3D 鉴赏与实体书腰](docs/screenshots/02_inspect_editorial.png) | ![静夜鉴赏与阅毕章](docs/screenshots/07_obsidian_seal_inspect.png) |

| 竖排文库、3D 折页角书签、丝带与晨窗斜光 | 28 段 3D 曲面翻页物理 |
| :---: | :---: |
| ![竖排与实体仪式感](docs/screenshots/03_vertical_bunko_reader.png) | ![3D 曲面翻页](docs/screenshots/04_telephoto_pageflip.png) |

| 极简三境 `Aa` 面板与「一书一境」 | 绝不剧透 · 已读回溯索引（`Ctrl+Shift+R`） |
| :---: | :---: |
| ![极简 Aa 面板](docs/screenshots/05_minimal_aa_presets.png) | ![防剧透回溯索引](docs/screenshots/10_spoiler_safe_recall.png) |

| 光学放大镜透镜（`L` 键 · 2.2× 细节端详） | 静夜 · 墨石书斋与系列精装书盒 |
| :---: | :---: |
| ![光学放大镜透镜](docs/screenshots/11_optical_loupe.png) | ![静夜书架](docs/screenshots/06_gallery_obsidian.png) |

| 全库案头书摘墙 | 实体和纸书摘明信片（1080×1440 PNG） |
| :---: | :---: |
| ![全库书摘墙](docs/screenshots/08_commonplace_wall.png) | ![和纸书摘明信片](docs/screenshots/09_excerpt_postcard.png) |

---

## 快速开始

### 方式一：直接下载运行（推荐）
1. 前往 [**Releases**](https://github.com/lianrene/BunkoShelf/releases) 下载最新版 `BunkoShelf.exe`。
2. 放进任意文件夹双击运行即可（首次运行自动生成 6 本演示文库本）。
3. 点击右上角 **「+ 导入藏书」**，或直接将 `.epub` / `.txt` / `.pdf` / `.mobi` / `.azw3` / `.docx` / `.md` / `.html` / `.fb2` / `.cbz` / `.zip` 文件拖入窗口。

### 方式二：从源码编译
无需安装 Visual Studio 或 .NET SDK，仅需 Windows 自带的 PowerShell 与 .NET Framework 4.x：

```powershell
git clone https://github.com/lianrene/BunkoShelf.git
cd BunkoShelf
.\build.ps1
.\dist\BunkoShelf.exe
```

> **运行环境要求**：Windows 10 / 11（64 位，系统预装 .NET Framework 4.x）。推荐安装思源宋体 / 思源黑体（Noto Serif SC / Noto Sans SC）以获得最佳文库本排版观感。

---

## 快捷键一览

| 场景 | 快捷键 | 功能 |
| :--- | :--- | :--- |
| 全局 | `F11` | 切换全屏沉浸模式 |
| 书架 | `Ctrl + F` | 聚焦书架搜索框 |
| 3D 鉴赏 | `Enter` / `Space` / `Esc` | 翻开阅读 / 将书放回书架原位 |
| 阅读器 | `Space` / `←` / `→` / 滚轮 | 曲面翻页（竖排右开自动适配方向） |
| 阅读器 | `L` | 开启 / 关闭 **光学放大镜透镜**（开启后滚轮调倍） |
| 阅读器 | `G` | 打开 **全书彩插与画幅画廊** |
| 阅读器 | `Ctrl + Shift + R` | 打开 **绝不剧透 · 已读回溯索引** |
| 阅读器 | `M` | 循环切换 **书斋声境**（静音 / 纸声 / 细雨 / 书斋） |
| 阅读器 | `Ctrl + 滚轮` / `Ctrl + / −` | 放大或缩小字号（PDF / 扫描书为高清页面缩放） |
| 阅读器 | `Ctrl + Shift + 滚轮` / `Ctrl + 0` | 任意书籍画幅缩放（80%–300%）/ 一键复原 |
| 阅读器 | `Ctrl + D` / 点击书页外上角 | 折起 / 展开 **3D 折页角书签** |
| 阅读器 | `Ctrl + ← / →` 或 `[` / `]` | 切换上一章 / 下一章 |
| 阅读器 | `Alt + ← / →` | 返回跳转前原位 / 前进 |
| 阅读器 | `Ctrl + G` / `Ctrl + F` | 页码直达 / 全书搜索 |
| 阅读器 | `F5` / `A` / `F1` | 语音听书朗读 / 自动翻页 / 快捷键一览 |

---

## 项目结构

```text
BunkoShelf/
├── build.ps1                     # 零依赖构建脚本（直接调用系统 csc.exe）
├── src/
│   ├── Program.cs                # 程序入口、命令行多格式打开、WinRT 退出保护与自动化截图钩子
│   ├── MainWindow.cs             # 主窗口、书架/书摘墙切换、3D 鉴赏、朱砂印与书腰编辑器
│   ├── BookshelfView.cs          # 「无书柜」画廊书脊墙、系列精装书盒与拖拽重排
│   ├── CommonplaceWallView.cs    # 全库案头书摘墙与实体和纸明信片预览导出浮层
│   ├── Book3DStage.cs            # WPF Viewport3D 舞台、取书动画与 28 段曲面翻页
│   ├── ReaderView.cs             # 阅读器视图、极简三境 Aa、一书一境、防剧透回溯、彩插画廊与听书
│   ├── TactileBookOverlays.cs    # 3D 折页角书签、阻尼物理丝带、案头光影、光学透镜与朱砂印控件
│   ├── DeskCraftEngine.cs        # 防剧透回溯引擎、1080×1440 和纸明信片渲染、PCM 书斋音频与系列识别
│   ├── ReaderTools.cs            # 简繁转换（LCMapStringEx）、墨夜反色滤镜、SAPI5 听书与笔记导出
│   ├── BookPaginator.cs          # 竖排右开 / 横排精排引擎、划词命中检测、高亮渲染与固定版式缩放
│   ├── BookTextureFactory.cs     # 书脊/封面/书腰/朱砂印扉页纹理与矢量应用图标生成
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

- **零外部依赖**：仅引用 Windows 原生 WPF、.NET Framework 4.x 系统程序集及 Windows 10/11 系统自带 WinMetadata（`Windows.Data.Pdf`）；连书斋声境与纸张音效都由纯 C# 实时合成内存 PCM WAV，无需捆绑外部资源包。
- **低内存与高性能**：3D 舞台复用阴影材质与曲面网格实现零逐帧堆分配；插画与 PDF 固定页采用 LRU 缓存按需高清解码；书脊接触阴影与光学透镜均直接走原生矢量/硬件合成。

---

## 开源协议

本项目基于 [MIT License](./LICENSE) 开源，欢迎 Star、Fork 与提交 Pull Request。
