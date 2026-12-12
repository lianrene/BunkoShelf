using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace BunkoShelf
{
    /// <summary>
    /// Zero-dependency Simplified/Traditional Chinese script converter powered by Windows kernel32 LCMapStringEx.
    /// </summary>
    public static class ChineseScriptConverter
    {
        private const uint LcmapSimplifiedChinese = 0x02000000;
        private const uint LcmapTraditionalChinese = 0x04000000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int LCMapStringEx(
            string lpLocaleName,
            uint dwMapFlags,
            string lpSrcStr,
            int cchSrc,
            StringBuilder lpDestStr,
            int cchDest,
            IntPtr lpVersionInformation,
            IntPtr lpReserved,
            IntPtr sortHandle);

        /// <summary>mode: 0 = original, 1 = Simplified Chinese, 2 = Traditional Chinese.</summary>
        public static string Convert(string text, int mode)
        {
            if (mode == 0 || string.IsNullOrEmpty(text)) return text;
            uint flag = mode == 1 ? LcmapSimplifiedChinese : LcmapTraditionalChinese;
            try
            {
                int req = LCMapStringEx("zh-CN", flag, text, text.Length, null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (req <= 0) return text;
                StringBuilder sb = new StringBuilder(req);
                int written = LCMapStringEx("zh-CN", flag, text, text.Length, sb, sb.Capacity, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                return written > 0 ? sb.ToString(0, written) : text;
            }
            catch
            {
                return text;
            }
        }
    }

    /// <summary>
    /// Warm-obsidian eye-care inversion filter for scanned EPUB &amp; white-paper PDF pages in QuietNight theme.
    /// Maps pure white (#FFFFFF) to BunkoShelf's QuietNight paper (#1D1F24) and dark ink to soft silver (#D6D3CB).
    /// </summary>
    public static class NightPageFilter
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<BitmapSource, BitmapSource> Cache = new Dictionary<BitmapSource, BitmapSource>();
        private static readonly LinkedList<BitmapSource> Lru = new LinkedList<BitmapSource>();
        private const int MaxCached = 14;

        private static readonly byte[] LutR = new byte[256];
        private static readonly byte[] LutG = new byte[256];
        private static readonly byte[] LutB = new byte[256];

        static NightPageFilter()
        {
            // Smooth linear-tone inversion calibrated to BunkoShelf QuietNight tokens:
            // Source white (255) -> QuietNight paper (29, 31, 36)
            // Source black (0)   -> QuietNight ink   (214, 211, 203)
            for (int v = 0; v < 256; v++)
            {
                double t = (255.0 - v) / 255.0; // 0 for white bg, 1 for black ink
                // Mild contrast curve so faint scans stay crisp while paper stays velvety dark
                double c = Math.Pow(t, 0.92);
                LutR[v] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(29.0 + (214.0 - 29.0) * c)));
                LutG[v] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(31.0 + (211.0 - 31.0) * c)));
                LutB[v] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(36.0 + (203.0 - 36.0) * c)));
            }
        }

        public static BitmapSource Apply(BitmapSource src)
        {
            if (src == null) return null;
            lock (Sync)
            {
                BitmapSource hit;
                if (Cache.TryGetValue(src, out hit))
                {
                    Lru.Remove(src);
                    Lru.AddFirst(src);
                    return hit;
                }
            }

            try
            {
                BitmapSource bgra = src.Format == PixelFormats.Bgra32
                    ? src
                    : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                if (w <= 0 || h <= 0) return src;

                int stride = w * 4;
                byte[] px = new byte[stride * h];
                bgra.CopyPixels(px, stride, 0);

                for (int i = 0; i < px.Length; i += 4)
                {
                    byte b = px[i];
                    byte g = px[i + 1];
                    byte r = px[i + 2];
                    int maxC = Math.Max(r, Math.Max(g, b));
                    int minC = Math.Min(r, Math.Min(g, b));

                    if (maxC - minC < 26)
                    {
                        // Neutral scan/text pixel -> calibrated warm obsidian paper & silver ink
                        int lum = (r * 77 + g * 150 + b * 29) >> 8;
                        px[i] = LutB[lum];
                        px[i + 1] = LutG[lum];
                        px[i + 2] = LutR[lum];
                    }
                    else
                    {
                        // Colored artwork / accent line -> preserve hue with softened night luminance
                        px[i] = LutB[b];
                        px[i + 1] = LutG[g];
                        px[i + 2] = LutR[r];
                    }
                }

                BitmapSource result = BitmapSource.Create(w, h, src.DpiX > 0 ? src.DpiX : 96, src.DpiY > 0 ? src.DpiY : 96, PixelFormats.Bgra32, null, px, stride);
                result.Freeze();

                lock (Sync)
                {
                    Cache[src] = result;
                    Lru.AddFirst(src);
                    while (Lru.Count > MaxCached)
                    {
                        BitmapSource oldest = Lru.Last.Value;
                        Lru.RemoveLast();
                        Cache.Remove(oldest);
                    }
                }
                return result;
            }
            catch
            {
                return src;
            }
        }
    }

    /// <summary>
    /// Zero-dependency native Windows SAPI5 TTS engine (late-bound COM SAPI.SpVoice).
    /// Supports async read-aloud, pause/resume, speed rate, voice switching, and auto-turn callback.
    /// </summary>
    public sealed class NativeTtsEngine : IDisposable
    {
        private const int SvsFlagsAsync = 1;
        private const int SvsfPurgeBeforeSpeak = 2;

        private object _voice;
        private readonly List<string> _voiceNames = new List<string>();
        private readonly List<object> _voiceTokens = new List<object>();
        private readonly DispatcherTimer _pollTimer;
        private bool _isSpeaking;
        private bool _isPaused;
        private int _rate;
        private int _voiceIndex;

        public event Action UtteranceCompleted;

        public bool IsAvailable { get { return _voice != null; } }
        public bool IsSpeaking { get { return _isSpeaking; } }
        public bool IsPaused { get { return _isPaused; } }
        public int Rate { get { return _rate; } }
        public int VoiceIndex { get { return _voiceIndex; } }
        public IList<string> VoiceNames { get { return _voiceNames; } }

        public NativeTtsEngine()
        {
            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _pollTimer.Tick += OnPollTick;
            TryInit();
        }

        private void TryInit()
        {
            try
            {
                Type t = Type.GetTypeFromProgID("SAPI.SpVoice");
                if (t == null) return;
                _voice = Activator.CreateInstance(t);
                object tokens = _voice.GetType().InvokeMember("GetVoices", BindingFlags.InvokeMethod, null, _voice, null);
                if (tokens != null)
                {
                    int count = Convert.ToInt32(tokens.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, tokens, null));
                    int zhIdx = -1;
                    for (int i = 0; i < count; i++)
                    {
                        object tok = tokens.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, tokens, new object[] { i });
                        string desc = Convert.ToString(tok.GetType().InvokeMember("GetDescription", BindingFlags.InvokeMethod, null, tok, null));
                        _voiceTokens.Add(tok);
                        _voiceNames.Add(string.IsNullOrEmpty(desc) ? ("语音 " + (i + 1)) : desc);
                        if (zhIdx < 0 && (desc.IndexOf("Chinese", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("Huihui", StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf("中文", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            zhIdx = i;
                        }
                    }
                    if (zhIdx >= 0) SelectVoice(zhIdx);
                }
            }
            catch
            {
                _voice = null;
            }
        }

        public void SetRate(int rate)
        {
            _rate = Math.Max(-6, Math.Min(6, rate));
            if (_voice == null) return;
            try
            {
                _voice.GetType().InvokeMember("Rate", BindingFlags.SetProperty, null, _voice, new object[] { _rate });
            }
            catch { }
        }

        public void SelectVoice(int index)
        {
            if (_voice == null || index < 0 || index >= _voiceTokens.Count) return;
            _voiceIndex = index;
            try
            {
                _voice.GetType().InvokeMember("Voice", BindingFlags.SetProperty, null, _voice, new object[] { _voiceTokens[index] });
            }
            catch { }
        }

        public void Speak(string text)
        {
            if (_voice == null) return;
            string clean = (text ?? string.Empty).Trim();
            if (clean.Length == 0)
            {
                if (UtteranceCompleted != null) UtteranceCompleted();
                return;
            }
            try
            {
                if (_isPaused)
                {
                    _voice.GetType().InvokeMember("Resume", BindingFlags.InvokeMethod, null, _voice, null);
                    _isPaused = false;
                }
                _voice.GetType().InvokeMember("Speak", BindingFlags.InvokeMethod, null, _voice, new object[] { clean, SvsFlagsAsync | SvsfPurgeBeforeSpeak });
                _isSpeaking = true;
                _pollTimer.Start();
            }
            catch
            {
                _isSpeaking = false;
                _pollTimer.Stop();
            }
        }

        public void Pause()
        {
            if (_voice == null || !_isSpeaking || _isPaused) return;
            try
            {
                _voice.GetType().InvokeMember("Pause", BindingFlags.InvokeMethod, null, _voice, null);
                _isPaused = true;
                _pollTimer.Stop();
            }
            catch { }
        }

        public void Resume()
        {
            if (_voice == null || !_isPaused) return;
            try
            {
                _voice.GetType().InvokeMember("Resume", BindingFlags.InvokeMethod, null, _voice, null);
                _isPaused = false;
                _pollTimer.Start();
            }
            catch { }
        }

        public void Stop()
        {
            _pollTimer.Stop();
            bool wasActive = _isSpeaking || _isPaused;
            _isSpeaking = false;
            _isPaused = false;
            if (_voice == null || !wasActive) return;
            try
            {
                if (_isPaused) _voice.GetType().InvokeMember("Resume", BindingFlags.InvokeMethod, null, _voice, null);
                _voice.GetType().InvokeMember("Speak", BindingFlags.InvokeMethod, null, _voice, new object[] { string.Empty, SvsFlagsAsync | SvsfPurgeBeforeSpeak });
            }
            catch { }
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (_voice == null || !_isSpeaking || _isPaused)
            {
                _pollTimer.Stop();
                return;
            }
            try
            {
                object status = _voice.GetType().InvokeMember("Status", BindingFlags.GetProperty, null, _voice, null);
                int state = Convert.ToInt32(status.GetType().InvokeMember("RunningState", BindingFlags.GetProperty, null, status, null));
                // SRSEDone = 1, SRSEIsSpeaking = 2
                if (state == 1)
                {
                    _isSpeaking = false;
                    _pollTimer.Stop();
                    if (UtteranceCompleted != null) UtteranceCompleted();
                }
            }
            catch
            {
                _isSpeaking = false;
                _pollTimer.Stop();
            }
        }

        public void Dispose()
        {
            Stop();
            if (_voice != null)
            {
                try { Marshal.FinalReleaseComObject(_voice); } catch { }
                _voice = null;
            }
            _voiceTokens.Clear();
            _voiceNames.Clear();
        }
    }

    /// <summary>
    /// Exports a book's highlights, notes, and bookmarks as clean readable Markdown.
    /// </summary>
    public static class NotesExporter
    {
        public static string BuildMarkdown(BookItem book)
        {
            if (book == null) return string.Empty;
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("# 《{0}》阅读笔记与摘录\r\n\r\n", book.Title);
            sb.AppendFormat("- **作者**：{0}\r\n", string.IsNullOrWhiteSpace(book.Author) ? "佚名" : book.Author);
            sb.AppendFormat("- **出版 / 格式**：{0} · {1}\r\n", string.IsNullOrWhiteSpace(book.Publisher) ? "轻文库" : book.Publisher, string.IsNullOrWhiteSpace(book.Format) ? "EPUB" : book.Format);
            sb.AppendFormat("- **阅读进度**：{0:P0}（累计阅读 {1}）\r\n", book.ReadingProgress, FormatDuration(book.TotalReadSeconds));
            sb.AppendFormat("- **导出时间**：{0}\r\n\r\n", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));

            if (book.Highlights != null && book.Highlights.Count > 0)
            {
                sb.Append("## 划线与批注\r\n\r\n");
                foreach (HighlightEntry h in book.Highlights)
                {
                    if (!string.IsNullOrWhiteSpace(h.ChapterTitle))
                    {
                        sb.AppendFormat("### {0}\r\n\r\n", h.ChapterTitle);
                    }
                    sb.AppendFormat("> {0}\r\n\r\n", (h.Quote ?? string.Empty).Replace("\n", "\r\n> "));
                    if (!string.IsNullOrWhiteSpace(h.Note))
                    {
                        sb.AppendFormat("**批注**：{0}\r\n\r\n", h.Note.Trim());
                    }
                }
            }

            if (book.Bookmarks != null && book.Bookmarks.Count > 0)
            {
                sb.Append("## 书签\r\n\r\n");
                foreach (BookmarkEntry bm in book.Bookmarks)
                {
                    sb.AppendFormat("- **{0}**：{1}\r\n", string.IsNullOrWhiteSpace(bm.ChapterTitle) ? "书签" : bm.ChapterTitle, bm.Label);
                }
                sb.Append("\r\n");
            }

            return sb.ToString();
        }

        public static string FormatDuration(int totalSeconds)
        {
            if (totalSeconds < 60) return "不足 1 分钟";
            int mins = totalSeconds / 60;
            if (mins < 60) return string.Format("{0} 分钟", mins);
            int hrs = mins / 60;
            int rem = mins % 60;
            return rem > 0 ? string.Format("{0} 小时 {1} 分", hrs, rem) : string.Format("{0} 小时", hrs);
        }
    }
}
