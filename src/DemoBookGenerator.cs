using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BunkoShelf
{
    /// <summary>
    /// Generates genuine, standards-compliant EPUB 3 light novel demo files of visibly varying lengths
    /// so the user immediately sees proportional spine thickness, shelf volume, cover art, illustrations,
    /// and smooth reading transitions right out of the box.
    /// </summary>
    public static class DemoBookGenerator
    {
        private class DemoSpec
        {
            public string FileName;
            public string Title;
            public string Subtitle;
            public string Author;
            public string Publisher;
            public string Description;
            public int TargetChars;
            public int ChapterCount;
            public Color BgTop;
            public Color BgBottom;
            public Color Accent;
            public Color TextCol;
            public int MotifType; // 0=starry night, 1=rainy cafe, 2=silver forest, 3=sakura breeze, 4=crimson train, 5=grand sky chronicle
            public string[] OpeningScenes;
        }

        public static List<string> EnsureDemoBooks(string demoDir)
        {
            Directory.CreateDirectory(demoDir);
            DemoSpec[] specs = BuildSpecs();
            List<string> paths = new List<string>();

            foreach (DemoSpec spec in specs)
            {
                string path = Path.Combine(demoDir, spec.FileName);
                if (!File.Exists(path))
                {
                    GenerateEpub(spec, path);
                }
                paths.Add(path);
            }

            return paths;
        }

        private static DemoSpec[] BuildSpecs()
        {
            return new[]
            {
                new DemoSpec
                {
                    FileName = "01_rainy_cafe_stories.epub",
                    Title = "雨夜咖啡馆的短篇集",
                    Subtitle = "R A I N Y   N I G H T   S T O R I E S",
                    Author = "白石 悠",
                    Publisher = "角川文库",
                    Description = "梅雨季的巷尾有一家只在雨夜亮灯的旧咖啡馆，推门而入的旅人会用一段未曾说出口的往事换取一杯热手冲。",
                    TargetChars = 44000,   // ~108 pages -> slim spine
                    ChapterCount = 4,
                    BgTop = Color.FromArgb(62, 74, 92),      // Mineral Slate Indigo
                    BgBottom = Color.FromArgb(49, 59, 75),
                    Accent = Color.FromArgb(196, 166, 118),
                    TextCol = Color.FromArgb(247, 244, 236),
                    MotifType = 1,
                    OpeningScenes = new[]
                    {
                        "六月的雨总是在电车驶过铁桥之后才真正落下。挂在木门上的铜铃轻轻晃动，发出一声有些迟钝的叮当，把潮湿的街景关在了门外。",
                        "吧台后的老式虹吸壶正冒着细密的水汽，琥珀色的液体在玻璃球里缓缓攀升。店主连头也没有抬，只是顺手把一只温热的白瓷杯推到了柜台边缘。",
                        "「伞放在门边的铁桶里就好。」他的声音像老唱片里极轻的沙沙声，「今晚想喝点苦的，还是稍微带一点柑橘香的？」",
                        "少女抖落风衣肩头的雨珠，指尖还残留着自动贩卖机罐装玉米汤的余温。她环顾这间不过十张榻榻米大小的小店，墙上的挂钟停在十一点四十二分，已经不知多少年没有走动过。"
                    }
                },
                new DemoSpec
                {
                    FileName = "02_stardust_librarian.epub",
                    Title = "星屑图书馆的管理员",
                    Subtitle = "L I B R A R I A N   O F   S T A R D U S T",
                    Author = "苍井 朔夜",
                    Publisher = "电击文库",
                    Description = "漂浮在云海尽头的星屑图书馆收藏着世间所有被遗忘的梦境，见习管理员千寻必须在黎明前找回失踪的第十三卷星图。",
                    TargetChars = 112000,  // ~261 pages -> classic bunko
                    ChapterCount = 7,
                    BgTop = Color.FromArgb(46, 64, 90),      // Prussian Mineral Blue
                    BgBottom = Color.FromArgb(35, 50, 72),
                    Accent = Color.FromArgb(212, 182, 122),
                    TextCol = Color.FromArgb(248, 245, 238),
                    MotifType = 0,
                    OpeningScenes = new[]
                    {
                        "凌晨两点，穹顶的玻璃幕墙外正有成群的流光掠过。高达七层的胡桃木书架沿着回廊盘旋向上，数以万计的精装书脊在星辉下泛着柔和的暗金光泽。",
                        "千寻踩着可移动的黄铜梯子滑过第三阅览室，怀里抱着三本刚刚修补好封皮的旧典籍。每当梯轮压过轨道接缝，沉睡在书页里的微尘便像萤火一样浮起来，绕着她的袖口旋转半圈后又悄然落下。",
                        "「喂，新来的，又把《冬季航海志》放回天文区了吗？」上方传来带着笑意的声音。首席管理员雾岛正斜靠在栏杆边，手里转着一枚刻有星座纹样的银质书签。",
                        "「那是因为书脊褪色得太厉害了嘛！」千寻仰起头小声辩解，怀里最上面那本书却忽然自己翻开了一页，淡蓝色的星屑从中洒落，在空气中勾勒出一座未曾记载在馆藏目录上的钟楼。"
                    }
                },
                new DemoSpec
                {
                    FileName = "03_last_train_station_8.epub",
                    Title = "终末列车的第八站",
                    Subtitle = "S T A T I O N   N O . 8",
                    Author = "赤羽 景",
                    Publisher = "富士见文库",
                    Description = "午夜零点零五分，只有心怀遗憾之人才能看见的红色旧式列车会缓缓停靠在无人月台。下一站，是尚未分岔的夏天。",
                    TargetChars = 72000,   // ~170 pages -> slim-medium
                    ChapterCount = 5,
                    BgTop = Color.FromArgb(136, 62, 58),     // Smoked Vermilion Mineral
                    BgBottom = Color.FromArgb(112, 48, 46),
                    Accent = Color.FromArgb(222, 194, 144),
                    TextCol = Color.FromArgb(250, 246, 239),
                    MotifType = 4,
                    OpeningScenes = new[]
                    {
                        "锈迹斑斑的站牌在海风里发出吱呀轻响，漆面剥落的地方隐约还能辨认出「第八站」三个旧体字。橘黄色的钠灯把空荡荡的铁轨拉得很长，尽头没入一片白茫茫的夜雾。",
                        "远方传来低沉而悠长的汽笛。车头那盏孤零零的暖黄车灯劈开雾气，两节涂着深红与象牙白条纹的旧式车厢缓缓滑进月台，刹车片摩擦出清脆的金属回音。",
                        "「请出示车票。」站在车门阶梯上的检票员压了压藏青色制帽，胸前的黄铜铭牌映着月台灯光，「没有目的地也没有关系，只要您还记得上车前想要取回的东西。」",
                        "凛摸了摸制服口袋，指尖触到了一张硬质纸片——那是三年前夏祭烟火大会的半张入场券，边缘早已被折叠得发白。"
                    }
                },
                new DemoSpec
                {
                    FileName = "04_silver_forest_clockwork.epub",
                    Title = "白银之森与发条少女",
                    Subtitle = "C L O C K W O R K   W O O D S",
                    Author = "森见 律",
                    Publisher = "MF文库J",
                    Description = "被永恒白霜覆盖的边境森林深处，修表匠少年偶然唤醒了一名胸口嵌着苍蓝发条的古代人偶少女，失落百年的齿轮再次开始转动。",
                    TargetChars = 165000,  // ~380 pages -> noticeably thick
                    ChapterCount = 9,
                    BgTop = Color.FromArgb(48, 86, 74),      // Botanical Cedar Mineral
                    BgBottom = Color.FromArgb(37, 68, 59),
                    Accent = Color.FromArgb(212, 192, 140),
                    TextCol = Color.FromArgb(245, 247, 243),
                    MotifType = 2,
                    OpeningScenes = new[]
                    {
                        "霜叶落满白桦林的清晨，连风都带着冰雪与松脂的清冽气息。修表匠学徒莱恩背着装满精密镊子与黄铜齿轮的皮箱，深一脚浅一脚地穿过覆盖着薄雪的林间小径。",
                        "传闻中白银之森的尽头埋葬着旧纪元的观星温室。当他拨开结满冰凌的常春藤推开半塌的铁艺大门时，一束斜斜的冬日阳光正好穿透破碎的穹顶，落在长椅上沉睡的少女发梢。",
                        "她有着如雪般细软的银发，锁骨下方镶嵌着一枚精致得令人屏息的苍蓝水晶发条孔。莱恩鬼使神差地从工具盒里取出那把祖父留下的镀金钥匙，轻轻试探着旋转了半圈。",
                        "清脆的「咔哒」一声在寂静的温室里回荡。仿佛整座森林都在此刻屏住了呼吸，少女长长的睫毛微微颤动，缓缓睁开了宛若初春湖水般澄澈的双眸。"
                    }
                },
                new DemoSpec
                {
                    FileName = "05_seven_days_before_sakura.epub",
                    Title = "樱花飘落之前的七日",
                    Subtitle = "S E V E N   D A Y S   O F   S A K U R A",
                    Author = "浅仓 诗织",
                    Publisher = "GA文库",
                    Description = "转学前的最后一周，文艺部那间面朝操场的旧教室里，两人约定在樱花彻底散落之前写完那本属于他们的接龙小说。",
                    TargetChars = 128000,  // ~296 pages -> standard thick bunko
                    ChapterCount = 7,
                    BgTop = Color.FromArgb(238, 224, 218),   // Washi Pale Sakura
                    BgBottom = Color.FromArgb(228, 208, 202),
                    Accent = Color.FromArgb(166, 86, 84),
                    TextCol = Color.FromArgb(44, 38, 36),
                    MotifType = 3,
                    OpeningScenes = new[]
                    {
                        "四月午后的风穿过半开的旧木窗，把讲台上的白粉笔灰吹散在金色的阳光里。窗外那排高大的染井吉野樱正开到最盛，稍一摇曳便扬起细碎的淡粉色雪花。",
                        "文艺部教室向来安静，只有铅笔尖划过原稿纸的沙沙声与远处棒球队隐约的吆喝。水濑把刚泡好的麦茶放到桌角，看着对面正咬着笔杆皱眉的少年，忍不住轻笑出声。",
                        "「距离你坐上新干线，只剩下七天了哦。」她将一张全新的四百字稿纸推过去，「如果在最后一片花瓣落进护城河之前没能写完结局，我可是会追到东京去催稿的。」",
                        "「那就把结局写得长一点好了。」少年叹了口气，却悄悄扬起嘴角，在标题栏郑重地落下了第一笔。"
                    }
                },
                new DemoSpec
                {
                    FileName = "06_sky_chronicle_omnibus.epub",
                    Title = "苍穹编年史 完全合集",
                    Subtitle = "C H R O N I C L E S   O F   A Z U R E",
                    Author = "久远 凌",
                    Publisher = "典藏文库",
                    Description = "收录《云端舰队》《风之航路》《星海回响》全三卷及外传短篇的厚重典藏合订本，描绘浮空大陆跨越百年的宏大冒险物语。",
                    TargetChars = 298000,  // ~677 pages -> super chunky omnibus!
                    ChapterCount = 14,
                    BgTop = Color.FromArgb(40, 46, 58),      // Deep Ink Mineral
                    BgBottom = Color.FromArgb(29, 34, 44),
                    Accent = Color.FromArgb(204, 172, 114),
                    TextCol = Color.FromArgb(246, 241, 230),
                    MotifType = 5,
                    OpeningScenes = new[]
                    {
                        "在陆地沉入云海的三百年后，人类学会了用风帆与浮空矿石丈量天空。每一座漂浮在平流层边缘的岛屿，都是孤悬于蔚蓝海洋之上的灯塔。",
                        "艾尔登港的清晨总是从蒸汽鸣笛与海鸥的啼鸣开始。巨大的三桅浮空巡洋舰「苍穹号」停泊在七号栈桥，帆布在猎猎高空风中鼓胀如雪白的巨翼，船舷上新涂的金色纹章在朝阳下熠熠生辉。",
                        "年轻的航海士卡洛斯扶着船首栏杆，展开那幅泛黄的羊皮空域图。传说在风暴带以西的尽头，存在着一座从未被帝国舰队抵达过的古代浮岛「阿卡迪亚」。",
                        "「起锚——全帆升起！」舰长洪亮的号令传遍甲板。随着浮力炉发出低沉浑厚的共鸣，缆绳松脱，苍穹号缓缓驶离港湾，迎着无垠云海展开了漫长而壮丽的航程。"
                    }
                }
            };
        }

        private static void GenerateEpub(DemoSpec spec, string outPath)
        {
            byte[] coverPng = RenderCoverArt(spec, 600, 860);
            byte[] illusPng = RenderChapterIllustration(spec, 760, 520);
            string tmpPath = outPath + ".tmp";
            if (File.Exists(tmpPath)) File.Delete(tmpPath);

            using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                // 1. mimetype (stored uncompressed per EPUB spec)
                ZipArchiveEntry mime = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
                using (Stream s = mime.Open())
                {
                    byte[] b = Encoding.ASCII.GetBytes("application/epub+zip");
                    s.Write(b, 0, b.Length);
                }

                // 2. META-INF/container.xml
                WriteUtf8Entry(zip, "META-INF/container.xml",
@"<?xml version=""1.0"" encoding=""UTF-8""?>
<container version=""1.0"" xmlns=""urn:oasis:names:tc:opendocument:xmlns:container"">
  <rootfiles>
    <rootfile full-path=""OEBPS/content.opf"" media-type=""application/oebps-package+xml""/>
  </rootfiles>
</container>");

                // 3. Images
                WriteBytesEntry(zip, "OEBPS/images/cover.png", coverPng);
                WriteBytesEntry(zip, "OEBPS/images/illus1.png", illusPng);

                // 4. Chapters
                int charsPerChapter = Math.Max(3000, spec.TargetChars / spec.ChapterCount);
                List<string> chapterFiles = new List<string>();
                List<string> chapterTitles = new List<string>();

                string[] chapterNames = new[]
                {
                    "序章 · 初遇之风",
                    "第一章 · 晨光中的回响",
                    "第二章 · 遗落的书签",
                    "第三章 · 午后微雨与约定",
                    "第四章 · 穿越云海的微光",
                    "第五章 · 沉默的时钟塔",
                    "第六章 · 遥远彼岸的来信",
                    "第七章 · 仲夏夜的星轨",
                    "第八章 · 未完的乐章",
                    "第九章 · 破晓前的旅人",
                    "第十章 · 重逢于花开之时",
                    "第十一章 · 苍穹彼端",
                    "第十二章 · 归途之歌",
                    "终章 · 写给明天的序言"
                };

                for (int i = 0; i < spec.ChapterCount; i++)
                {
                    string chFile = string.Format("text/ch{0:D2}.xhtml", i + 1);
                    string chTitle = i < chapterNames.Length ? chapterNames[i] : string.Format("第 {0} 章", i + 1);
                    chapterFiles.Add(chFile);
                    chapterTitles.Add(chTitle);

                    bool includeIllus = (i == 0 || i == spec.ChapterCount / 2);
                    string xhtml = BuildChapterXhtml(spec, i, chTitle, charsPerChapter, includeIllus);
                    WriteUtf8Entry(zip, "OEBPS/" + chFile, xhtml);
                }

                // 5. nav.xhtml
                StringBuilder navItems = new StringBuilder();
                for (int i = 0; i < chapterFiles.Count; i++)
                {
                    navItems.AppendFormat("      <li><a href=\"{0}\">{1}</a></li>\n", chapterFiles[i], XmlEscape(chapterTitles[i]));
                }
                string navXhtml = string.Format(
@"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE html>
<html xmlns=""http://www.w3.org/1999/xhtml"" xmlns:epub=""http://www.idpf.org/2007/ops"" lang=""zh-CN"">
<head><title>目录</title></head>
<body>
  <nav epub:type=""toc"" id=""toc"">
    <h1>目录</h1>
    <ol>
{0}    </ol>
  </nav>
</body>
</html>", navItems.ToString());
                WriteUtf8Entry(zip, "OEBPS/nav.xhtml", navXhtml);

                // 6. content.opf
                StringBuilder manifest = new StringBuilder();
                manifest.AppendLine("    <item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>");
                manifest.AppendLine("    <item id=\"cover-img\" href=\"images/cover.png\" media-type=\"image/png\" properties=\"cover-image\"/>");
                manifest.AppendLine("    <item id=\"illus1\" href=\"images/illus1.png\" media-type=\"image/png\"/>");

                StringBuilder spine = new StringBuilder();
                for (int i = 0; i < chapterFiles.Count; i++)
                {
                    string cid = string.Format("ch{0:D2}", i + 1);
                    manifest.AppendFormat("    <item id=\"{0}\" href=\"{1}\" media-type=\"application/xhtml+xml\"/>\n", cid, chapterFiles[i]);
                    spine.AppendFormat("    <itemref idref=\"{0}\"/>\n", cid);
                }

                string opf = string.Format(
@"<?xml version=""1.0"" encoding=""UTF-8""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"" unique-identifier=""bookid"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"">
    <dc:identifier id=""bookid"">urn:uuid:{0}</dc:identifier>
    <dc:title>{1}</dc:title>
    <dc:creator>{2}</dc:creator>
    <dc:publisher>{3}</dc:publisher>
    <dc:language>zh-CN</dc:language>
    <dc:description>{4}</dc:description>
    <meta name=""cover"" content=""cover-img""/>
  </metadata>
  <manifest>
{5}  </manifest>
  <spine>
{6}  </spine>
</package>",
                    Guid.NewGuid().ToString(),
                    XmlEscape(spec.Title),
                    XmlEscape(spec.Author),
                    XmlEscape(spec.Publisher),
                    XmlEscape(spec.Description),
                    manifest.ToString(),
                    spine.ToString());

                WriteUtf8Entry(zip, "OEBPS/content.opf", opf);
            }

            if (File.Exists(outPath)) File.Delete(outPath);
            File.Move(tmpPath, outPath);
        }

        private static string BuildChapterXhtml(DemoSpec spec, int chapterIdx, string chapterTitle, int targetChars, bool includeIllus)
        {
            StringBuilder body = new StringBuilder();
            body.AppendFormat("  <h1>{0}</h1>\n", XmlEscape(chapterTitle));

            if (chapterIdx == 0)
            {
                foreach (string s in spec.OpeningScenes)
                {
                    body.AppendFormat("  <p>{0}</p>\n", XmlEscape(s));
                }
            }

            if (includeIllus)
            {
                body.AppendLine("  <p><img src=\"../images/illus1.png\" alt=\"插画\"/></p>");
            }

            string[] atmosphericParagraphs = new[]
            {
                "风从廊檐下轻轻拂过，远处的钟声像是被柔软的云层包裹着，余韵久久不散。纸页在指腹间微微发暖，仿佛每一行铅字都保留着落笔那刻的呼吸与温度。",
                "「你觉得，故事的结局是早已写好的，还是由翻开它的人决定的？」他转过身，逆光里的轮廓显得有些柔和，连平时总皱着的眉头也舒展开来。",
                "没有人立刻回答。窗外的天色正从澄澈的群青缓缓过渡到淡紫，几缕晚霞斜斜地映在木地板上，把两人并排坐着的影子拉得很长很长。",
                "桌上那盏黄铜小台灯亮了起来，温暖的橘色光晕将方寸之间的世界仔细圈住。空气中弥漫着淡淡的红茶香气与旧书特有的木质芬芳，令人莫名感到安心。",
                "「大概两者都有吧。」她微微侧头，指尖轻点着笔记本边缘，「不过至少在翻到最后一页之前，我们都还可以自己决定下一段旅程要往哪里走。」",
                "夜色渐深，街灯次第点亮，宛如一条沿着河岸流淌的星河。行人的脚步声渐渐稀疏，只剩下风吹过树梢的沙沙轻响，陪伴着尚未合上的书卷。",
                "翻过一页又一页，那些原本散落在记忆角落的细碎片段仿佛被一根看不见的银线串联起来。从最初略显生涩的问候，到如今无需言语便能读懂的默契，时光悄然改变了许多事，却也温柔地留下了最珍贵的部分。",
                "「走吧，趁天还没完全黑下来。」拎起放在椅背上的帆布包，他们推开吱呀作响的木门，迎面而来的晚风清爽得恰到好处，远方的地平线上正升起一颗格外明亮的星。",
                "记忆中的那个季节总是带着透明的色彩。无论是被雨水打湿的石板路，还是放学后洒满金辉的坡道，都在回望的瞬间被镀上了一层难以言喻的怀念光泽。",
                "「其实我一直想告诉你一件事。」话到嘴边却又化作一声轻笑，「算了，等下一次再见面的时候，再慢慢说给你听吧。」"
            };

            int currentChars = chapterIdx == 0 ? 420 : 0;
            int paraIdx = chapterIdx * 3;
            int paraCount = 0;

            while (currentChars < targetChars)
            {
                if (paraCount > 0 && paraCount % 14 == 0)
                {
                    body.AppendLine("  <hr/>");
                }
                string p = atmosphericParagraphs[paraIdx % atmosphericParagraphs.Length];
                // Slight natural variation so chapters feel organic
                if (paraIdx % 5 == 0)
                {
                    p = spec.OpeningScenes[paraIdx % spec.OpeningScenes.Length] + p;
                }
                body.AppendFormat("  <p>{0}</p>\n", XmlEscape(p));
                currentChars += p.Length;
                paraIdx++;
                paraCount++;
            }

            return string.Format(
@"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE html>
<html xmlns=""http://www.w3.org/1999/xhtml"" lang=""zh-CN"">
<head>
  <title>{0}</title>
</head>
<body>
{1}</body>
</html>", XmlEscape(chapterTitle), body.ToString());
        }

        private static byte[] RenderCoverArt(DemoSpec spec, int width, int height)
        {
            using (Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                // 1. Matte mineral washi paper stock (restrained subtle tone, never flashy gradient)
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new Rectangle(0, 0, width, height), spec.BgTop, spec.BgBottom, 90f))
                {
                    g.FillRectangle(bg, 0, 0, width, height);
                }

                // Subtle organic washi paper flecks
                Random grainRnd = new Random(spec.MotifType * 131 + 17);
                for (int i = 0; i < 650; i++)
                {
                    int gx = grainRnd.Next(width);
                    int gy = grainRnd.Next(height);
                    int v = grainRnd.Next(2) == 0 ? 255 : 0;
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(grainRnd.Next(4, 12), v, v, v)))
                    {
                        g.FillRectangle(sb, gx, gy, 2, 2);
                    }
                }

                // 2. Shinchosha Bunko / Penguin Classics golden-ratio editorial hairline frame
                int obiHeight = (int)(height * 0.22);
                int obiTop = height - obiHeight;
                using (Pen outerFrame = new Pen(Color.FromArgb(72, spec.Accent), 1.2f))
                {
                    g.DrawRectangle(outerFrame, 34, 34, width - 68, obiTop - 54);
                }
                using (Pen innerFrame = new Pen(Color.FromArgb(34, spec.TextCol), 0.9f))
                {
                    g.DrawRectangle(innerFrame, 42, 42, width - 84, obiTop - 70);
                }

                // 3. Minimalist fine-line motif illustration in upper center
                DrawMotifArtwork(g, spec, width, (int)(obiTop * 0.86));

                // 4. Wide-tracked serif English subtitle & centered Noto Serif SC main title
                using (Font subFont = new Font("Georgia", 9.5f, FontStyle.Regular))
                using (SolidBrush subBrush = new SolidBrush(Color.FromArgb(168, spec.Accent)))
                {
                    StringFormat sfSub = new StringFormat { Alignment = StringAlignment.Center };
                    g.DrawString(spec.Subtitle, subFont, subBrush, new RectangleF(54, 62, width - 108, 24), sfSub);
                }

                // Hairline divider between motif and title block
                using (Pen rulePen = new Pen(Color.FromArgb(72, spec.Accent), 1f))
                {
                    g.DrawLine(rulePen, width * 0.38f, obiTop - 178, width * 0.62f, obiTop - 178);
                }

                float coverTitleSize = spec.Title.Length >= 9 ? 26f : 30f;
                using (Font titleFont = new Font("Noto Serif SC", coverTitleSize, FontStyle.Bold))
                using (SolidBrush titleBrush = new SolidBrush(spec.TextCol))
                {
                    StringFormat sfTitle = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    };
                    g.DrawString(spec.Title, titleFont, titleBrush, new RectangleF(54, obiTop - 166, width - 108, 86), sfTitle);
                }

                using (Font authorFont = new Font("Noto Serif SC", 13.5f, FontStyle.Regular))
                using (SolidBrush authorBrush = new SolidBrush(Color.FromArgb(205, spec.TextCol)))
                {
                    StringFormat sfAuth = new StringFormat { Alignment = StringAlignment.Center };
                    g.DrawString(spec.Author + "  著", authorFont, authorBrush, new RectangleF(54, obiTop - 74, width - 108, 30), sfAuth);
                }

                // 5. Authentic physical Japanese Bunko Paper Obi Band (实体书腰) covering bottom 22%
                // Physical 1px paper shadow cast above top seam of Obi band
                using (LinearGradientBrush obiShadow = new LinearGradientBrush(
                    new Rectangle(0, obiTop - 6, width, 6),
                    Color.FromArgb(0, 0, 0, 0),
                    Color.FromArgb(46, 0, 0, 0), 90f))
                {
                    g.FillRectangle(obiShadow, 0, obiTop - 6, width, 6);
                }
                using (SolidBrush obiPaper = new SolidBrush(Color.FromArgb(247, 244, 236)))
                {
                    g.FillRectangle(obiPaper, 0, obiTop, width, obiHeight);
                }
                using (Pen obiTopRule = new Pen(Color.FromArgb(90, spec.Accent), 1.5f))
                {
                    g.DrawLine(obiTopRule, 0, obiTop + 1, width, obiTop + 1);
                }

                // Editorial copy & imprint inside the Obi band
                string obiExcerpt = spec.Description.Length > 34
                    ? spec.Description.Substring(0, 33) + "……"
                    : spec.Description;
                using (Font obiCopyFont = new Font("Noto Serif SC", 12.2f, FontStyle.Regular))
                using (SolidBrush obiInk = new SolidBrush(Color.FromArgb(52, 48, 44)))
                {
                    StringFormat sfObi = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(obiExcerpt, obiCopyFont, obiInk, new RectangleF(58, obiTop + 26, width - 116, 68), sfObi);
                }

                using (Font pubFont = new Font("Noto Serif SC", 11f, FontStyle.Regular))
                using (SolidBrush pubBrush = new SolidBrush(Color.FromArgb(148, 92, 62)))
                {
                    StringFormat sfPub = new StringFormat { Alignment = StringAlignment.Center };
                    g.DrawString("—  " + spec.Publisher + "  —", pubFont, pubBrush, new RectangleF(60, height - 48, width - 120, 24), sfPub);
                }

                // 6. Subtle paperboard French Groove crease near left spine edge
                using (Pen creaseDark = new Pen(Color.FromArgb(26, 0, 0, 0), 1.5f))
                using (Pen creaseLight = new Pen(Color.FromArgb(22, 255, 255, 255), 1.2f))
                {
                    g.DrawLine(creaseDark, 18, 0, 18, height);
                    g.DrawLine(creaseLight, 20, 0, 20, height);
                }

                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        private static byte[] RenderChapterIllustration(DemoSpec spec, int width, int height)
        {
            using (Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new Rectangle(0, 0, width, height), spec.BgTop, spec.BgBottom, 65f))
                {
                    g.FillRectangle(bg, 0, 0, width, height);
                }

                DrawMotifArtwork(g, spec, width, height);

                using (Pen border = new Pen(Color.FromArgb(130, spec.Accent), 2f))
                {
                    g.DrawRectangle(border, 16, 16, width - 32, height - 32);
                }
                using (Font capFont = new Font("Noto Serif SC", 12f, FontStyle.Regular))
                using (SolidBrush capBrush = new SolidBrush(Color.FromArgb(215, spec.TextCol)))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Far };
                    g.DrawString("— " + spec.Title + " —", capFont, capBrush, new RectangleF(24, height - 46, width - 48, 26), sf);
                }

                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        private static void DrawMotifArtwork(Graphics g, DemoSpec spec, int width, int height)
        {
            Random rnd = new Random(spec.MotifType * 7919 + 42);
            float cx = width * 0.52f;
            float cy = height * 0.37f;

            // Soft atmospheric radial glow
            using (GraphicsPath gp = new GraphicsPath())
            {
                float r = Math.Min(width, height) * 0.42f;
                gp.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(85, spec.Accent);
                    pgb.SurroundColors = new[] { Color.FromArgb(0, spec.Accent) };
                    g.FillEllipse(pgb, cx - r, cy - r, r * 2, r * 2);
                }
            }

            if (spec.MotifType == 0 || spec.MotifType == 5)
            {
                // Starry celestial rings & constellations
                using (Pen ringPen = new Pen(Color.FromArgb(90, spec.Accent), 1.6f))
                {
                    g.DrawEllipse(ringPen, cx - 150, cy - 150, 300, 300);
                    g.DrawEllipse(ringPen, cx - 108, cy - 108, 216, 216);
                }
                using (SolidBrush moon = new SolidBrush(Color.FromArgb(230, spec.Accent)))
                {
                    g.FillEllipse(moon, cx - 44, cy - 44, 88, 88);
                }
                using (SolidBrush mask = new SolidBrush(spec.BgTop))
                {
                    g.FillEllipse(mask, cx - 22, cy - 52, 82, 82);
                }
                for (int i = 0; i < 42; i++)
                {
                    float sx = (float)(rnd.NextDouble() * (width - 80) + 40);
                    float sy = (float)(rnd.NextDouble() * (height * 0.62) + 50);
                    float sr = (float)(rnd.NextDouble() * 3.5 + 1.2);
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(rnd.Next(90, 230), 255, 250, 235)))
                    {
                        g.FillEllipse(sb, sx, sy, sr, sr);
                    }
                }
            }
            else if (spec.MotifType == 1)
            {
                // Rainy cafe window & warm lantern glow
                using (Pen rainPen = new Pen(Color.FromArgb(55, 210, 228, 255), 1.3f))
                {
                    for (int i = 0; i < 48; i++)
                    {
                        float rx = (float)(rnd.NextDouble() * width);
                        float ry = (float)(rnd.NextDouble() * height * 0.65);
                        g.DrawLine(rainPen, rx, ry, rx - 14, ry + 48);
                    }
                }
                using (Pen winPen = new Pen(Color.FromArgb(140, spec.Accent), 3f))
                {
                    g.DrawArc(winPen, cx - 110, cy - 110, 220, 220, 180, 180);
                    g.DrawLine(winPen, cx - 110, cy, cx - 110, cy + 120);
                    g.DrawLine(winPen, cx + 110, cy, cx + 110, cy + 120);
                    g.DrawLine(winPen, cx - 110, cy + 120, cx + 110, cy + 120);
                    g.DrawLine(winPen, cx, cy - 110, cx, cy + 120);
                }
                using (SolidBrush lamp = new SolidBrush(Color.FromArgb(210, spec.Accent)))
                {
                    g.FillEllipse(lamp, cx - 22, cy - 14, 44, 44);
                }
            }
            else if (spec.MotifType == 2)
            {
                // Silver forest clockwork gears & frost crystals
                DrawGear(g, cx - 32, cy - 10, 82, 12, Color.FromArgb(165, spec.Accent));
                DrawGear(g, cx + 68, cy + 56, 48, 8, Color.FromArgb(130, 235, 248, 244));
                DrawGear(g, cx + 56, cy - 72, 34, 8, Color.FromArgb(115, spec.Accent));
            }
            else if (spec.MotifType == 3)
            {
                // Sakura petals drifting across soft spring sunlight
                using (SolidBrush sun = new SolidBrush(Color.FromArgb(120, 255, 252, 248)))
                {
                    g.FillEllipse(sun, cx - 105, cy - 105, 210, 210);
                }
                using (Pen branch = new Pen(Color.FromArgb(125, 118, 76, 84), 4f))
                {
                    g.DrawBezier(branch, 28, cy - 120, width * 0.35f, cy - 45, width * 0.55f, cy - 85, width - 48, cy - 10);
                }
                for (int i = 0; i < 34; i++)
                {
                    float px = (float)(rnd.NextDouble() * (width - 90) + 45);
                    float py = (float)(rnd.NextDouble() * (height * 0.62) + 60);
                    float ang = (float)(rnd.NextDouble() * 360.0);
                    GraphicsState st = g.Save();
                    g.TranslateTransform(px, py);
                    g.RotateTransform(ang);
                    using (SolidBrush petal = new SolidBrush(Color.FromArgb(rnd.Next(130, 225), 226, 112, 134)))
                    {
                        g.FillEllipse(petal, -11, -6, 22, 12);
                    }
                    g.Restore(st);
                }
            }
            else
            {
                // Crimson train horizon & glowing rails
                using (SolidBrush sun = new SolidBrush(Color.FromArgb(200, spec.Accent)))
                {
                    g.FillEllipse(sun, cx - 72, cy - 72, 144, 144);
                }
                using (Pen rail = new Pen(Color.FromArgb(180, 252, 235, 200), 2.5f))
                {
                    g.DrawLine(rail, cx - 8, cy + 28, 60, height - 300);
                    g.DrawLine(rail, cx + 8, cy + 28, width - 60, height - 300);
                    for (int k = 1; k <= 8; k++)
                    {
                        float t = k / 9.0f;
                        float y = cy + 28 + t * (height - 328 - cy);
                        float halfW = 12 + t * (width * 0.42f);
                        g.DrawLine(rail, cx - halfW, y, cx + halfW, y);
                    }
                }
            }
        }

        private static void DrawGear(Graphics g, float cx, float cy, float radius, int teeth, Color color)
        {
            using (Pen p = new Pen(color, 3f))
            {
                g.DrawEllipse(p, cx - radius * 0.72f, cy - radius * 0.72f, radius * 1.44f, radius * 1.44f);
                g.DrawEllipse(p, cx - radius * 0.25f, cy - radius * 0.25f, radius * 0.5f, radius * 0.5f);
                for (int i = 0; i < teeth; i++)
                {
                    double a = i * Math.PI * 2.0 / teeth;
                    float x1 = cx + (float)(Math.Cos(a) * radius * 0.72);
                    float y1 = cy + (float)(Math.Sin(a) * radius * 0.72);
                    float x2 = cx + (float)(Math.Cos(a) * radius);
                    float y2 = cy + (float)(Math.Sin(a) * radius);
                    g.DrawLine(p, x1, y1, x2, y2);
                }
            }
        }

        private static void WriteUtf8Entry(ZipArchive zip, string path, string text)
        {
            ZipArchiveEntry entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using (Stream s = entry.Open())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                s.Write(bytes, 0, bytes.Length);
            }
        }

        private static void WriteBytesEntry(ZipArchive zip, string path, byte[] data)
        {
            ZipArchiveEntry entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using (Stream s = entry.Open())
            {
                s.Write(data, 0, data.Length);
            }
        }

        private static string XmlEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("&", "&amp;")
                    .Replace("<", "&lt;")
                    .Replace(">", "&gt;")
                    .Replace("\"", "&quot;");
        }
    }
}
