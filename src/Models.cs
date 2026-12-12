using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BunkoShelf
{
    public enum ContentBlockType
    {
        Heading,
        Paragraph,
        Illustration,
        Separator,
        ChapterBreak   // parser-internal: TOC #anchor split point inside one XHTML file
    }

    public class ContentBlock
    {
        public ContentBlockType Type { get; set; }
        public string Text { get; set; }
        public string ImageKey { get; set; }
        public int Level { get; set; }

        public ContentBlock()
        {
            Text = string.Empty;
            ImageKey = string.Empty;
            Level = 1;
        }
    }

    public class ChapterData
    {
        public int Index { get; set; }
        public string Title { get; set; }
        public string Href { get; set; }
        public List<ContentBlock> Blocks { get; set; }
        public int CharCount { get; set; }
        public int ImageCount { get; set; }

        public ChapterData()
        {
            Title = string.Empty;
            Href = string.Empty;
            Blocks = new List<ContentBlock>();
        }
    }

    /// <summary>
    /// Position inside the book text that survives re-pagination (font size / layout / window size changes).
    /// Offset is measured in ruby-stripped plain text of the block.
    /// </summary>
    public struct ReadingAnchor
    {
        public int Chapter;
        public int Block;
        public int Offset;

        public ReadingAnchor(int chapter, int block, int offset)
        {
            Chapter = chapter;
            Block = block;
            Offset = offset;
        }

        public int CompareTo(ReadingAnchor other)
        {
            if (Chapter != other.Chapter) return Chapter.CompareTo(other.Chapter);
            if (Block != other.Block) return Block.CompareTo(other.Block);
            return Offset.CompareTo(other.Offset);
        }
    }

    public interface IFixedPageProvider : IDisposable
    {
        int PageCount { get; }
        string GetPageTitle(int pageIndex);
        BitmapSource RenderPage(int pageIndex, int targetPixelWidth);
    }

    public class ParsedEpub : IDisposable
    {
        public string FilePath { get; set; }
        public string Format { get; set; }
        public string Title { get; set; }
        public string Author { get; set; }
        public string Publisher { get; set; }
        public string Language { get; set; }
        public string Description { get; set; }
        public byte[] CoverBytes { get; set; }
        public string CoverMediaType { get; set; }
        public List<ChapterData> Chapters { get; set; }
        public Dictionary<string, byte[]> Images { get; set; }
        public int TotalChars { get; set; }
        public int TotalWords { get; set; }
        public int TotalIllustrations { get; set; }
        public int EstimatedPages { get; set; }
        public bool IsFixedPageBook { get; set; }
        public IFixedPageProvider FixedPageProvider { get; set; }
        public Func<string, byte[]> RawImageLoader { get; set; }

        /// <summary>True for PDF, CBZ, Image-ZIP, and scanned-image EPUBs where pages are primarily images.</summary>
        public bool IsImageDominantBook
        {
            get { return IsFixedPageBook || (TotalIllustrations >= 3 && TotalChars < TotalIllustrations * 25); }
        }

        // Lazily decoded illustration LRU (keyed by "imageKey|capPx" so zoomed scans re-decode cleanly!)
        private readonly Dictionary<string, BitmapSource> _bitmapCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> _bitmapLru = new LinkedList<string>();
        private const int MaxDecodedIllustrations = 14;

        public ParsedEpub()
        {
            Format = "EPUB";
            Title = "未命名轻小说";
            Author = "佚名";
            Publisher = "轻文库";
            Language = "zh-CN";
            Description = string.Empty;
            Chapters = new List<ChapterData>();
            Images = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            EstimatedPages = 120;
        }

        public byte[] GetRawIllustrationBytes(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            byte[] raw;
            if (Images.TryGetValue(key, out raw) && raw != null && raw.Length > 0)
            {
                return raw;
            }
            if (RawImageLoader != null)
            {
                try
                {
                    raw = RawImageLoader(key);
                    if (raw != null && raw.Length > 0) return raw;
                }
                catch
                {
                }
            }
            if (string.Equals(Format, "EPUB", StringComparison.OrdinalIgnoreCase))
            {
                try { return EpubParser.ReadEntryBytesFromFile(FilePath, key); } catch { }
            }
            return null;
        }

        public BitmapSource GetIllustration(string key)
        {
            return GetIllustration(key, 1800);
        }

        public BitmapSource GetIllustration(string key, int maxDim)
        {
            if (string.IsNullOrEmpty(key)) return null;
            int cap = maxDim <= 1800 ? 1800 : (maxDim <= 2600 ? 2600 : 3400);
            string cacheKey = key + "|" + cap;
            BitmapSource bmp;
            if (_bitmapCache.TryGetValue(cacheKey, out bmp))
            {
                _bitmapLru.Remove(cacheKey);
                _bitmapLru.AddFirst(cacheKey);
                return bmp;
            }

            byte[] raw = GetRawIllustrationBytes(key);
            bmp = raw != null ? BookTextureFactory.DecodeBitmapCapped(raw, cap) : null;
            _bitmapCache[cacheKey] = bmp;
            _bitmapLru.AddFirst(cacheKey);
            while (_bitmapLru.Count > MaxDecodedIllustrations)
            {
                string last = _bitmapLru.Last.Value;
                _bitmapLru.RemoveLast();
                _bitmapCache.Remove(last);
            }
            return bmp;
        }

        public void Dispose()
        {
            if (FixedPageProvider != null)
            {
                try { FixedPageProvider.Dispose(); } catch { }
                FixedPageProvider = null;
            }
        }
    }

    public class BookmarkEntry
    {
        public int ChapterIndex { get; set; }
        public int BlockIndex { get; set; }
        public int CharOffset { get; set; }
        public string ChapterTitle { get; set; }
        public string Label { get; set; }
        public string CreatedUtc { get; set; }

        public BookmarkEntry()
        {
            ChapterTitle = string.Empty;
            Label = string.Empty;
            CreatedUtc = DateTime.UtcNow.ToString("o");
        }

        public ReadingAnchor ToAnchor()
        {
            return new ReadingAnchor(ChapterIndex, BlockIndex, CharOffset);
        }
    }

    public class HighlightEntry
    {
        public string Id { get; set; }
        public int ChapterIndex { get; set; }
        public int BlockIndex { get; set; }
        public int StartOffset { get; set; }
        public int EndOffset { get; set; }
        public string Quote { get; set; }
        public string Note { get; set; }
        public int ColorIndex { get; set; } // 0 = 赤陶印泥, 1 = 暖琥珀, 2 = 苔藓青
        public string ChapterTitle { get; set; }
        public string CreatedUtc { get; set; }

        public HighlightEntry()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 10);
            Quote = string.Empty;
            Note = string.Empty;
            ChapterTitle = string.Empty;
            CreatedUtc = DateTime.UtcNow.ToString("o");
        }

        public ReadingAnchor StartAnchor()
        {
            return new ReadingAnchor(ChapterIndex, BlockIndex, StartOffset);
        }
    }

    public class BookItem
    {
        public string Id { get; set; }
        public string Format { get; set; }
        public string Title { get; set; }
        public string Author { get; set; }
        public string Publisher { get; set; }
        public string Description { get; set; }
        public string EpubPath { get; set; }
        public string CoverCachePath { get; set; }
        public string FileHash { get; set; }
        public int PageCount { get; set; }
        public int CharCount { get; set; }
        public int ChapterCount { get; set; }
        public int CurrentChapterIndex { get; set; }
        public int CurrentBlockIndex { get; set; }
        public int CurrentCharOffset { get; set; }
        public int AnchorVersion { get; set; }
        public int CurrentPageInBook { get; set; }
        public double ReadingProgress { get; set; }
        public string SpineBgHex { get; set; }
        public string SpineAccentHex { get; set; }
        public string SpineTextHex { get; set; }
        public int SpineStyle { get; set; }
        public double HeightFactor { get; set; }
        public string AddedUtc { get; set; }
        public string LastReadUtc { get; set; }
        public int TotalReadSeconds { get; set; }
        public double PreferredZoom { get; set; }

        // Differentiated Craft & Collector Fields
        public string SeriesName { get; set; }
        public string ObiQuote { get; set; }
        public bool IsFinished { get; set; }

        // "一书一境" Per-Book Independent Reading Profile
        public bool HasCustomProfile { get; set; }
        public bool PrefVertical { get; set; }
        public bool PrefSinglePage { get; set; }
        public int PrefThemeIndex { get; set; }
        public double PrefFontSize { get; set; }
        public double PrefLineHeightScale { get; set; }
        public int PrefMarginLevel { get; set; }
        public bool PrefDarkInvert { get; set; }

        public List<BookmarkEntry> Bookmarks { get; set; }
        public List<HighlightEntry> Highlights { get; set; }

        [ScriptIgnore]
        public bool IsMissing { get; set; }

        public BookItem()
        {
            Id = Guid.NewGuid().ToString("N");
            Format = "EPUB";
            Title = "未命名轻小说";
            Author = "佚名";
            Publisher = "轻文库";
            Description = string.Empty;
            EpubPath = string.Empty;
            CoverCachePath = string.Empty;
            FileHash = string.Empty;
            PageCount = 220;
            SpineBgHex = "#2E4057";
            SpineAccentHex = "#9E5A3C";
            SpineTextHex = "#F9F7F2";
            HeightFactor = 1.0;
            AddedUtc = DateTime.UtcNow.ToString("o");
            LastReadUtc = string.Empty;
            PreferredZoom = 1.0;
            SeriesName = string.Empty;
            ObiQuote = string.Empty;
            IsFinished = false;
            HasCustomProfile = false;
            PrefVertical = true;
            PrefSinglePage = false;
            PrefThemeIndex = 0;
            PrefFontSize = 17.5;
            PrefLineHeightScale = 1.85;
            PrefMarginLevel = 1;
            PrefDarkInvert = true;
            Bookmarks = new List<BookmarkEntry>();
            Highlights = new List<HighlightEntry>();
        }

        public double ComputeShelfThicknessDip()
        {
            int pages = Math.Max(48, Math.Min(1200, PageCount));
            double raw = 15.0 + Math.Pow(pages, 0.87) * 0.215;
            return Math.Max(24.0, Math.Min(90.0, Math.Round(raw, 1)));
        }

        public double ComputePhysicalThicknessMm()
        {
            int pages = Math.Max(40, PageCount);
            return Math.Round(2.4 + pages * 0.058, 1);
        }

        public double ComputeShelfHeightDip(double baseHeight)
        {
            double factor = HeightFactor;
            if (factor < 0.90 || factor > 1.06) factor = 1.0;
            return Math.Round(baseHeight * factor, 1);
        }

        public DateTime ParseUtc(string s)
        {
            DateTime dt;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out dt)) return dt;
            return DateTime.MinValue;
        }
    }

    public enum GalleryAtmosphere
    {
        DaylightGallery = 0, // 昼间 · 素宣画廊 (#F4F1EA)
        QuietObsidian = 1    // 静夜 · 墨石书斋 (#16171A)
    }

    public enum ReaderTheme
    {
        PaperWhite = 0, // 宣白 #FBF9F4
        WarmBunko = 1,  // 暖米 #F2EADF
        QuietNight = 2, // 墨夜 #1D1F24
        SageMist = 3    // 青瓷 #E5ECE4 (低饱和矿物护眼纸色)
    }

    public enum ShelfSortMode
    {
        Manual = 0,
        RecentlyRead = 1,
        Title = 2,
        RecentlyAdded = 3,
        Progress = 4
    }

    /// <summary>
    /// Warm Mineral &amp; Washi Design Tokens strictly following bunkoshelf_ui_standard.md.
    /// </summary>
    public class GalleryPalette
    {
        public bool IsDark;
        public Color Canvas;
        public Color ElevatedSurface;
        public Color ElevatedTopHighlight;
        public Color PrimaryInk;
        public Color SecondaryInk;
        public Color Hairline;
        public Color Accent;
        public Color VeilColor;

        public static GalleryPalette For(GalleryAtmosphere mode)
        {
            if (mode == GalleryAtmosphere.QuietObsidian)
            {
                return new GalleryPalette
                {
                    IsDark = true,
                    Canvas = Color.FromRgb(22, 23, 26),
                    ElevatedSurface = Color.FromRgb(34, 36, 41),
                    ElevatedTopHighlight = Color.FromArgb(20, 255, 255, 255),
                    PrimaryInk = Color.FromRgb(214, 211, 203),
                    SecondaryInk = Color.FromRgb(138, 141, 150),
                    Hairline = Color.FromRgb(46, 49, 56),
                    Accent = Color.FromRgb(200, 141, 98),
                    VeilColor = Color.FromArgb(178, 22, 23, 26)
                };
            }

            return new GalleryPalette
            {
                IsDark = false,
                Canvas = Color.FromRgb(244, 241, 234),
                ElevatedSurface = Color.FromRgb(250, 248, 244),
                ElevatedTopHighlight = Color.FromArgb(180, 255, 254, 250),
                PrimaryInk = Color.FromRgb(35, 33, 30),
                SecondaryInk = Color.FromRgb(122, 116, 107),
                Hairline = Color.FromRgb(216, 211, 200),
                Accent = Color.FromRgb(158, 90, 60),
                VeilColor = Color.FromArgb(165, 244, 241, 234)
            };
        }
    }

    public class LibraryState
    {
        public List<BookItem> Books { get; set; }
        public int AtmosphereIndex { get; set; }
        public int ReaderThemeIndex { get; set; }
        public int ReaderFontIndex { get; set; }
        public double ReaderFontSize { get; set; }
        public double ReaderLineHeightScale { get; set; }
        public int ReaderMarginLevel { get; set; } // 0=宽版, 1=标准, 2=文库
        public bool ReaderBoldText { get; set; }
        public string ReaderCustomFontFamily { get; set; }
        public int ChineseScriptMode { get; set; } // 0=原字, 1=简体, 2=繁体
        public bool DarkInvertFixedPages { get; set; }
        public int TtsRate { get; set; }
        public string OwnerSealName { get; set; }    // 朱砂藏书印落款（如“藏书”“清斋”）
        public int DeskLightMode { get; set; }       // 0=无, 1=晨窗斜光, 2=黄昏暖阳, 3=雨夜台灯
        public int AmbientSoundMode { get; set; }    // 0=静默, 1=纸页翻动声, 2=细雨打窗, 3=深夜书斋
        public bool VerticalLayout { get; set; }
        public bool DemoSeeded { get; set; }
        public int SortMode { get; set; }
        public double WindowLeft { get; set; }
        public double WindowTop { get; set; }
        public double WindowWidth { get; set; }
        public double WindowHeight { get; set; }
        public bool WindowMaximized { get; set; }

        public LibraryState()
        {
            Books = new List<BookItem>();
            AtmosphereIndex = 0;
            ReaderThemeIndex = 0;
            ReaderFontIndex = 0;
            ReaderFontSize = 17.5;
            ReaderLineHeightScale = 1.85;
            ReaderMarginLevel = 1;
            ReaderBoldText = false;
            ReaderCustomFontFamily = string.Empty;
            ChineseScriptMode = 0;
            DarkInvertFixedPages = true;
            TtsRate = 0;
            OwnerSealName = "藏书";
            DeskLightMode = 1;
            AmbientSoundMode = 1;
            VerticalLayout = true;
            DemoSeeded = false;
            SortMode = 0;
        }
    }

    public struct RubySpan
    {
        public int Start;
        public int Length;
        public string Ruby;
    }

    /// <summary>
    /// Ruby (振り仮名) annotations are carried inside paragraph text with private-use markers:
    /// U+E000 base U+E001 ruby U+E002.
    /// </summary>
    public static class RubyText
    {
        public const char Open = '\uE000';
        public const char Sep = '\uE001';
        public const char Close = '\uE002';

        public static string Build(string baseText, string ruby)
        {
            string b = CleanPart(baseText);
            string r = CleanPart(ruby);
            if (string.IsNullOrEmpty(b)) return string.Empty;
            if (string.IsNullOrEmpty(r)) return b;
            return Open + b + Sep + r + Close;
        }

        private static string CleanPart(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            StringBuilder sb = new StringBuilder(s.Length);
            bool lastSpace = false;
            foreach (char c in s)
            {
                if (c == Open || c == Sep || c == Close) continue;
                bool ws = char.IsWhiteSpace(c) || c == '\u2028';
                if (ws)
                {
                    if (!lastSpace && sb.Length > 0) sb.Append(' ');
                    lastSpace = true;
                    continue;
                }
                sb.Append(c);
                lastSpace = false;
            }
            return sb.ToString().Trim();
        }

        public static string Strip(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            if (s.IndexOf(Open) < 0) return s;
            List<RubySpan> spans;
            return Parse(s, out spans);
        }

        public static string Parse(string s, out List<RubySpan> spans)
        {
            spans = new List<RubySpan>();
            if (string.IsNullOrEmpty(s)) return string.Empty;
            if (s.IndexOf(Open) < 0 && s.IndexOf(Sep) < 0 && s.IndexOf(Close) < 0) return s;

            StringBuilder sb = new StringBuilder(s.Length);
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == Open)
                {
                    int sep = s.IndexOf(Sep, i + 1);
                    int close = sep >= 0 ? s.IndexOf(Close, sep + 1) : -1;
                    if (sep < 0 || close < 0)
                    {
                        i++;
                        continue;
                    }
                    string b = s.Substring(i + 1, sep - i - 1);
                    string r = s.Substring(sep + 1, close - sep - 1).Trim();
                    int start = sb.Length;
                    sb.Append(b);
                    if (b.Length > 0 && r.Length > 0)
                    {
                        spans.Add(new RubySpan { Start = start, Length = b.Length, Ruby = r });
                    }
                    i = close + 1;
                    continue;
                }
                if (c == Sep || c == Close)
                {
                    i++;
                    continue;
                }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }
    }

    public static class BookResourceCache
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, Task<ParsedEpub>> ParseTasks = new Dictionary<string, Task<ParsedEpub>>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> ParseOrder = new List<string>();
        private static readonly Dictionary<string, BitmapSource> FrontCoverCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, BitmapSource> BackCoverCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, BitmapSource> ForeEdgeCache = new Dictionary<int, BitmapSource>();
        private static readonly Dictionary<int, BitmapSource> TopEdgeCache = new Dictionary<int, BitmapSource>();
        private const int MaxParsedBooks = 4;

        /// <summary>Starts (or reuses) a background full parse of the EPUB.</summary>
        public static Task<ParsedEpub> PrefetchEpub(BookItem book)
        {
            if (book == null || string.IsNullOrEmpty(book.EpubPath)) return null;
            lock (Sync)
            {
                Task<ParsedEpub> task;
                if (ParseTasks.TryGetValue(book.Id, out task) && !task.IsFaulted && !task.IsCanceled)
                {
                    ParseOrder.Remove(book.Id);
                    ParseOrder.Add(book.Id);
                    return task;
                }

                string path = book.EpubPath;
                task = Task.Factory.StartNew(delegate { return BookImporter.Parse(path, false); });
                ParseTasks[book.Id] = task;
                ParseOrder.Remove(book.Id);
                ParseOrder.Add(book.Id);
                while (ParseOrder.Count > MaxParsedBooks)
                {
                    string oldest = ParseOrder[0];
                    ParseOrder.RemoveAt(0);
                    Task<ParsedEpub> oldTask;
                    if (ParseTasks.TryGetValue(oldest, out oldTask))
                    {
                        ParseTasks.Remove(oldest);
                        DisposeTaskResult(oldTask);
                    }
                }
                return task;
            }
        }

        private static void DisposeTaskResult(Task<ParsedEpub> t)
        {
            if (t == null) return;
            if (t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null)
            {
                t.Result.Dispose();
            }
            else
            {
                t.ContinueWith(delegate(Task<ParsedEpub> done)
                {
                    if (!done.IsFaulted && !done.IsCanceled && done.Result != null) done.Result.Dispose();
                });
            }
        }

        public static ParsedEpub GetOrParseEpub(BookItem book)
        {
            Task<ParsedEpub> task = PrefetchEpub(book);
            if (task == null) return null;
            try
            {
                return task.Result;
            }
            catch (AggregateException ex)
            {
                lock (Sync)
                {
                    ParseTasks.Remove(book.Id);
                    ParseOrder.Remove(book.Id);
                }
                Exception inner = ex.InnerException ?? ex;
                throw new InvalidOperationException(inner.Message, inner);
            }
        }

        public static BitmapSource GetFrontCover(BookItem book, bool creaseOnRight)
        {
            string key = book.Id + (creaseOnRight ? "|r" : "|l");
            BitmapSource tex;
            if (!FrontCoverCache.TryGetValue(key, out tex))
            {
                tex = BookTextureFactory.RenderFrontCoverTexture(book, 760, 1080, creaseOnRight);
                FrontCoverCache[key] = tex;
            }
            return tex;
        }

        public static BitmapSource GetBackCover(BookItem book)
        {
            BitmapSource tex;
            if (!BackCoverCache.TryGetValue(book.Id, out tex))
            {
                tex = BookTextureFactory.RenderBackCoverTexture(book, 640, 910);
                BackCoverCache[book.Id] = tex;
            }
            return tex;
        }

        public static BitmapSource GetPageEdge(int pageCount, bool verticalLines)
        {
            int bucket = Math.Max(1, pageCount / 20);
            Dictionary<int, BitmapSource> map = verticalLines ? ForeEdgeCache : TopEdgeCache;
            BitmapSource tex;
            if (!map.TryGetValue(bucket, out tex))
            {
                tex = BookTextureFactory.RenderPageEdgeTexture(pageCount, verticalLines);
                map[bucket] = tex;
            }
            return tex;
        }

        public static void EvictBook(string bookId)
        {
            if (string.IsNullOrEmpty(bookId)) return;
            lock (Sync)
            {
                Task<ParsedEpub> oldTask;
                if (ParseTasks.TryGetValue(bookId, out oldTask))
                {
                    ParseTasks.Remove(bookId);
                    DisposeTaskResult(oldTask);
                }
                ParseOrder.Remove(bookId);
            }
            FrontCoverCache.Remove(bookId + "|r");
            FrontCoverCache.Remove(bookId + "|l");
            BackCoverCache.Remove(bookId);
        }

        public static void EvictCovers(string bookId)
        {
            if (string.IsNullOrEmpty(bookId)) return;
            FrontCoverCache.Remove(bookId + "|r");
            FrontCoverCache.Remove(bookId + "|l");
            BackCoverCache.Remove(bookId);
        }

        public static void DisposeAll()
        {
            lock (Sync)
            {
                foreach (Task<ParsedEpub> t in ParseTasks.Values)
                {
                    DisposeTaskResult(t);
                }
                ParseTasks.Clear();
                ParseOrder.Clear();
            }
        }
    }

    public static class ColorUtil
    {
        public static Color ParseHex(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            try
            {
                object obj = ColorConverter.ConvertFromString(hex);
                if (obj is Color) return (Color)obj;
            }
            catch
            {
            }
            return fallback;
        }

        public static string ToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return Color.FromArgb(
                (byte)(a.A + (b.A - a.A) * t),
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        public static Color Darken(Color c, double factor)
        {
            return Lerp(c, Colors.Black, factor);
        }

        public static Color Lighten(Color c, double factor)
        {
            return Lerp(c, Colors.White, factor);
        }

        public static double RelativeLuminance(Color c)
        {
            return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        }

        public static SolidColorBrush FrozenBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static Color WithAlpha(Color c, byte a)
        {
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        /// <summary>Horizontally mirrored copy (used for textures shown on 3D back faces).</summary>
        public static BitmapSource MirrorHorizontal(BitmapSource src)
        {
            if (src == null) return null;
            TransformedBitmap tb = new TransformedBitmap(src, new ScaleTransform(-1, 1));
            tb.Freeze();
            return tb;
        }

        public static double GetPixelsPerDip(Visual visual)
        {
            try
            {
                if (visual != null)
                {
                    DpiScale dpi = VisualTreeHelper.GetDpi(visual);
                    if (dpi.PixelsPerDip >= 0.75 && dpi.PixelsPerDip <= 4.0)
                    {
                        return dpi.PixelsPerDip;
                    }
                }
            }
            catch
            {
            }
            return 1.0;
        }
    }
}
