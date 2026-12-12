using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace BunkoShelf
{
    #region Native Windows Direct2D PDF Parser & Lazy LRU Page Provider

    public sealed class PdfFixedPageProvider : IFixedPageProvider
    {
        private readonly object _sync = new object();
        private PdfDocument _doc;
        private InMemoryRandomAccessStream _stream;
        private readonly int _pageCount;
        private readonly Dictionary<int, BitmapSource> _cache = new Dictionary<int, BitmapSource>();
        private readonly LinkedList<int> _lru = new LinkedList<int>();
        private const int MaxCachedPages = 14;

        public int PageCount { get { return _pageCount; } }

        public PdfFixedPageProvider(PdfDocument doc, InMemoryRandomAccessStream stream)
        {
            _doc = doc;
            _stream = stream;
            _pageCount = doc != null ? (int)doc.PageCount : 0;
        }

        public string GetPageTitle(int pageIndex)
        {
            return string.Format("第 {0} 页", pageIndex + 1);
        }

        public BitmapSource RenderPage(int pageIndex, int targetPixelWidth)
        {
            if (pageIndex < 0 || pageIndex >= _pageCount) return null;
            lock (_sync)
            {
                if (_doc == null) return null;
                int bucketPx = targetPixelWidth <= 1100 ? 1100 : (targetPixelWidth <= 1800 ? 1800 : 2800);
                int cacheKey = pageIndex * 10000 + bucketPx;
                BitmapSource cached;
                if (_cache.TryGetValue(cacheKey, out cached))
                {
                    _lru.Remove(cacheKey);
                    _lru.AddFirst(cacheKey);
                    return cached;
                }

                byte[] png = PdfBookParser.RenderPdfPagePng(_doc, (uint)pageIndex, bucketPx);
                BitmapSource bmp = png != null ? BookTextureFactory.DecodeBitmapCapped(png, bucketPx) : null;
                if (bmp != null)
                {
                    _cache[cacheKey] = bmp;
                    _lru.AddFirst(cacheKey);
                    while (_lru.Count > MaxCachedPages)
                    {
                        int oldest = _lru.Last.Value;
                        _lru.RemoveLast();
                        _cache.Remove(oldest);
                    }
                }
                return bmp;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_doc != null)
                {
                    try { Marshal.FinalReleaseComObject(_doc); } catch { }
                    _doc = null;
                }
                if (_stream != null)
                {
                    try { _stream.Dispose(); } catch { }
                    _stream = null;
                }
                _cache.Clear();
                _lru.Clear();
            }
        }
    }

    public static class PdfBookParser
    {
        public static volatile bool WasUsed;

        private static T RunOnMta<T>(Func<T> work)
        {
            // CRITICAL: WinRT async ops (Windows.Data.Pdf) marshal Completed callbacks back to an STA
            // caller apartment, which deadlocks if the WPF UI STA thread waits synchronously.
            // Running on a ThreadPool MTA thread guarantees zero STA deadlock and instant completion!
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.MTA)
            {
                return work();
            }
            Task<T> task = Task.Factory.StartNew(work);
            try
            {
                return task.Result;
            }
            catch (AggregateException ex)
            {
                if (ex.InnerException != null) throw ex.InnerException;
                throw;
            }
        }

        private static T WaitOp<T>(IAsyncOperation<T> op)
        {
            if (op.Status == AsyncStatus.Completed) return op.GetResults();
            if (op.Status == AsyncStatus.Error) throw op.ErrorCode;
            ManualResetEventSlim ev = new ManualResetEventSlim(false);
            op.Completed = delegate { ev.Set(); };
            ev.Wait();
            if (op.Status == AsyncStatus.Error) throw op.ErrorCode;
            return op.GetResults();
        }

        private static void WaitAction(IAsyncAction act)
        {
            if (act.Status == AsyncStatus.Completed) return;
            if (act.Status == AsyncStatus.Error) throw act.ErrorCode;
            ManualResetEventSlim ev = new ManualResetEventSlim(false);
            act.Completed = delegate { ev.Set(); };
            ev.Wait();
            if (act.Status == AsyncStatus.Error) throw act.ErrorCode;
        }

        public static byte[] RenderPdfPagePng(PdfDocument doc, uint pageIndex, int targetWidth)
        {
            if (doc == null || pageIndex >= doc.PageCount) return null;
            return RunOnMta(delegate
            {
                using (PdfPage page = doc.GetPage(pageIndex))
                using (InMemoryRandomAccessStream ms = new InMemoryRandomAccessStream())
                {
                    PdfPageRenderOptions opts = new PdfPageRenderOptions();
                    opts.DestinationWidth = (uint)Math.Max(200, targetWidth);
                    WaitAction(page.RenderToStreamAsync(ms, opts));
                    uint size = (uint)ms.Size;
                    if (size == 0) return null;
                    using (DataReader reader = new DataReader(ms.GetInputStreamAt(0)))
                    {
                        WaitOp(reader.LoadAsync(size));
                        byte[] buf = new byte[size];
                        reader.ReadBytes(buf);
                        return buf;
                    }
                }
            });
        }

        public static ParsedEpub Parse(string path, bool metadataOnly)
        {
            return RunOnMta(delegate { return ParseCore(path, metadataOnly); });
        }

        private static ParsedEpub ParseCore(string path, bool metadataOnly)
        {
            WasUsed = true;
            string fullPath = Path.GetFullPath(path);
            byte[] pdfBytes = File.ReadAllBytes(fullPath);
            InMemoryRandomAccessStream stream = new InMemoryRandomAccessStream();
            PdfDocument doc;
            try
            {
                using (DataWriter writer = new DataWriter(stream.GetOutputStreamAt(0)))
                {
                    writer.WriteBytes(pdfBytes);
                    WaitOp(writer.StoreAsync());
                    WaitOp(writer.FlushAsync());
                    writer.DetachStream();
                }
                stream.Seek(0);
                doc = WaitOp(PdfDocument.LoadFromStreamAsync(stream));
            }
            catch (Exception ex)
            {
                try { stream.Dispose(); } catch { }
                throw new InvalidDataException("无法打开该 PDF 文件（可能已损坏或受密码加密保护）：" + ex.Message, ex);
            }

            int pageCount = (int)doc.PageCount;
            if (pageCount <= 0)
            {
                throw new InvalidDataException("该 PDF 文件不包含任何页面。");
            }

            ParsedEpub book = new ParsedEpub
            {
                FilePath = fullPath,
                Format = "PDF",
                Publisher = "PDF 典藏",
                IsFixedPageBook = true,
                EstimatedPages = pageCount,
                TotalIllustrations = pageCount
            };
            TextAndDocParsers.ExtractFilenameHints(Path.GetFileNameWithoutExtension(fullPath), book);

            // Render Page 1 as high-res cover image
            try
            {
                byte[] coverPng = RenderPdfPagePng(doc, 0, 760);
                if (coverPng != null && coverPng.Length > 0)
                {
                    book.CoverBytes = coverPng;
                    book.CoverMediaType = "image/png";
                }
            }
            catch
            {
            }

            // Build clean landmark chapters for TOC navigation
            int step = pageCount <= 30 ? 5 : (pageCount <= 120 ? 10 : 20);
            for (int p = 0; p < pageCount; p += step)
            {
                int endP = Math.Min(pageCount, p + step);
                book.Chapters.Add(new ChapterData
                {
                    Index = book.Chapters.Count,
                    Title = string.Format("第 {0}–{1} 页", p + 1, endP),
                    Href = p.ToString() // stores 0-based start page index for fixed-page books!
                });
            }

            book.Description = string.Format("原生 PDF 版式电子书，共 {0} 页。支持双页翻阅、日系右翻/左翻切换与书脊厚度映射。", pageCount);

            if (!metadataOnly)
            {
                book.FixedPageProvider = new PdfFixedPageProvider(doc, stream);
            }
            else
            {
                try { Marshal.FinalReleaseComObject(doc); } catch { }
                try { stream.Dispose(); } catch { }
            }

            return book;
        }
    }

    #endregion

    #region Smart CBZ / ZIP Archive Parser & Lazy LRU Image Page Provider

    public sealed class ZipImagePageProvider : IFixedPageProvider
    {
        private readonly object _sync = new object();
        private readonly string _zipPath;
        private readonly List<string> _entryNames;
        private readonly Dictionary<int, BitmapSource> _cache = new Dictionary<int, BitmapSource>();
        private readonly LinkedList<int> _lru = new LinkedList<int>();
        private const int MaxCachedPages = 14;

        public int PageCount { get { return _entryNames.Count; } }

        public ZipImagePageProvider(string zipPath, List<string> entryNames)
        {
            _zipPath = zipPath;
            _entryNames = entryNames ?? new List<string>();
        }

        public string GetPageTitle(int pageIndex)
        {
            if (pageIndex < 0 || pageIndex >= _entryNames.Count) return string.Empty;
            string name = _entryNames[pageIndex];
            string dir = Path.GetDirectoryName(name.Replace('/', '\\'));
            if (!string.IsNullOrEmpty(dir))
            {
                string folder = Path.GetFileName(dir);
                if (!string.IsNullOrEmpty(folder)) return string.Format("{0} · {1}", folder, pageIndex + 1);
            }
            return string.Format("第 {0} 页", pageIndex + 1);
        }

        public BitmapSource RenderPage(int pageIndex, int targetPixelWidth)
        {
            if (pageIndex < 0 || pageIndex >= _entryNames.Count) return null;
            lock (_sync)
            {
                int cap = Math.Max(1400, Math.Min(3200, targetPixelWidth));
                int cacheKey = pageIndex * 10000 + (cap <= 1800 ? 1800 : 3200);
                BitmapSource cached;
                if (_cache.TryGetValue(cacheKey, out cached))
                {
                    _lru.Remove(cacheKey);
                    _lru.AddFirst(cacheKey);
                    return cached;
                }

                byte[] raw = EpubParser.ReadEntryBytesFromFile(_zipPath, _entryNames[pageIndex]);
                BitmapSource bmp = raw != null ? BookTextureFactory.DecodeBitmapCapped(raw, cap) : null;
                if (bmp != null)
                {
                    _cache[cacheKey] = bmp;
                    _lru.AddFirst(cacheKey);
                    while (_lru.Count > MaxCachedPages)
                    {
                        int oldest = _lru.Last.Value;
                        _lru.RemoveLast();
                        _cache.Remove(oldest);
                    }
                }
                return bmp;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                _cache.Clear();
                _lru.Clear();
            }
        }
    }

    public static class ArchiveBookParser
    {
        private static readonly HashSet<string> ImageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif"
        };

        private static readonly Regex NaturalSplitRegex = new Regex(@"(\d+)", RegexOptions.Compiled);

        public static ParsedEpub Parse(string path, bool metadataOnly)
        {
            string ext = Path.GetExtension(path ?? string.Empty).TrimStart('.').ToUpperInvariant();
            List<string> imageEntries = new List<string>();
            List<string> textEntries = new List<string>();
            List<string> htmlEntries = new List<string>();
            string fb2Entry = null;
            string epubEntry = null;

            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (string.IsNullOrEmpty(e.Name) || e.Length == 0) continue;
                    string norm = e.FullName.Replace('\\', '/');
                    if (norm.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase) || e.Name.StartsWith("._")) continue;

                    string eExt = Path.GetExtension(e.Name).ToLowerInvariant();
                    if (eExt == ".epub" && epubEntry == null) epubEntry = norm;
                    else if (eExt == ".fb2" && fb2Entry == null) fb2Entry = norm;
                    else if (eExt == ".txt" || eExt == ".md" || eExt == ".markdown") textEntries.Add(norm);
                    else if (eExt == ".html" || eExt == ".htm" || eExt == ".xhtml") htmlEntries.Add(norm);
                    else if (ImageExts.Contains(eExt)) imageEntries.Add(norm);
                }

                // Case A: ZIP wraps a single FB2 (.fb2.zip)
                if (fb2Entry != null && ext != "CBZ")
                {
                    byte[] fb2Bytes = ReadEntry(zip, fb2Entry);
                    return TextAndDocParsers.ParseFb2Bytes(path, fb2Bytes, metadataOnly);
                }

                // Case B: ZIP wraps an EPUB
                if (epubEntry != null && ext != "CBZ")
                {
                    string tempEpub = Path.Combine(Path.GetTempPath(), "bunko_zip_" + Guid.NewGuid().ToString("N") + ".epub");
                    try
                    {
                        byte[] epubBytes = ReadEntry(zip, epubEntry);
                        File.WriteAllBytes(tempEpub, epubBytes);
                        ParsedEpub inner = EpubParser.Parse(tempEpub, metadataOnly);
                        if (!metadataOnly)
                        {
                            // Eagerly cache illustrations for temp-unpacked epub since temp file will be cleaned up
                            foreach (ChapterData ch in inner.Chapters)
                            {
                                foreach (ContentBlock b in ch.Blocks)
                                {
                                    if (b.Type == ContentBlockType.Illustration && !string.IsNullOrEmpty(b.ImageKey) && !inner.Images.ContainsKey(b.ImageKey))
                                    {
                                        byte[] ib = EpubParser.ReadEntryBytesFromFile(tempEpub, b.ImageKey);
                                        if (ib != null) inner.Images[b.ImageKey] = ib;
                                    }
                                }
                            }
                        }
                        inner.FilePath = path;
                        return inner;
                    }
                    finally
                    {
                        try { if (File.Exists(tempEpub)) File.Delete(tempEpub); } catch { }
                    }
                }

                // Case C: Text / HTML novel chapter bundle inside a ZIP
                if (ext != "CBZ" && (textEntries.Count > 0 || htmlEntries.Count > 0) && imageEntries.Count <= textEntries.Count + htmlEntries.Count + 4)
                {
                    return ParseTextBundleZip(path, zip, textEntries, htmlEntries, imageEntries, metadataOnly);
                }

                // Case D: CBZ or Illustrated Manga / Picture Book ZIP
                if (imageEntries.Count > 0)
                {
                    imageEntries.Sort(NaturalCompare);
                    return BuildFixedImageBook(path, ext, zip, imageEntries, metadataOnly);
                }
            }

            throw new InvalidDataException("该压缩包内未找到可识别的文本、电子书或图片页内容。");
        }

        private static ParsedEpub ParseTextBundleZip(
            string path,
            ZipArchive zip,
            List<string> textEntries,
            List<string> htmlEntries,
            List<string> imageEntries,
            bool metadataOnly)
        {
            ParsedEpub book = new ParsedEpub
            {
                FilePath = path,
                Format = "ZIP",
                Publisher = "合集文库"
            };
            TextAndDocParsers.ExtractFilenameHints(Path.GetFileNameWithoutExtension(path), book);

            // Find optional cover image inside ZIP
            imageEntries.Sort(NaturalCompare);
            string coverName = imageEntries.FirstOrDefault(n => n.IndexOf("cover", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? imageEntries.FirstOrDefault();
            if (!string.IsNullOrEmpty(coverName))
            {
                byte[] cb = ReadEntry(zip, coverName);
                if (cb != null && cb.Length > 1000)
                {
                    book.CoverBytes = cb;
                    book.CoverMediaType = TextAndDocParsers.GuessImageMime(coverName);
                }
            }

            List<ChapterData> allChapters = new List<ChapterData>();
            if (textEntries.Count >= htmlEntries.Count)
            {
                textEntries.Sort(NaturalCompare);
                if (textEntries.Count == 1)
                {
                    string txt = TextAndDocParsers.DecodeTextSmart(ReadEntry(zip, textEntries[0]));
                    ParsedEpub single = TextAndDocParsers.ParseTxtContent(path, txt, "ZIP", metadataOnly);
                    if (single.CoverBytes == null)
                    {
                        single.CoverBytes = book.CoverBytes;
                        single.CoverMediaType = book.CoverMediaType;
                    }
                    return single;
                }

                foreach (string te in textEntries)
                {
                    string txt = TextAndDocParsers.DecodeTextSmart(ReadEntry(zip, te));
                    string chTitle = Path.GetFileNameWithoutExtension(te);
                    ChapterData ch = new ChapterData { Index = allChapters.Count, Title = chTitle };
                    ch.Blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = chTitle, Level = 1 });
                    foreach (string line in txt.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
                    {
                        string t = TextAndDocParsers.ConvertNarouRuby(line.Trim().TrimStart('\u3000', ' '));
                        if (!string.IsNullOrEmpty(t))
                        {
                            ch.Blocks.Add(new ContentBlock { Type = ContentBlockType.Paragraph, Text = t });
                        }
                    }
                    if (ch.Blocks.Count > 1) allChapters.Add(ch);
                }
            }
            else
            {
                htmlEntries.Sort(NaturalCompare);
                foreach (string he in htmlEntries)
                {
                    string html = TextAndDocParsers.DecodeTextSmart(ReadEntry(zip, he));
                    List<ChapterData> chs = TextAndDocParsers.ParseHtmlToChapters(html, string.Empty, null, book, metadataOnly);
                    allChapters.AddRange(chs);
                }
            }

            TextAndDocParsers.FinalizeChapters(book, allChapters, metadataOnly);
            return book;
        }

        private static ParsedEpub BuildFixedImageBook(
            string path,
            string ext,
            ZipArchive zip,
            List<string> sortedImages,
            bool metadataOnly)
        {
            ParsedEpub book = new ParsedEpub
            {
                FilePath = path,
                Format = string.IsNullOrEmpty(ext) ? "CBZ" : ext,
                Publisher = "画集 / 漫画",
                IsFixedPageBook = true,
                EstimatedPages = sortedImages.Count,
                TotalIllustrations = sortedImages.Count
            };
            TextAndDocParsers.ExtractFilenameHints(Path.GetFileNameWithoutExtension(path), book);

            // First image = book cover
            byte[] firstBytes = ReadEntry(zip, sortedImages[0]);
            if (firstBytes != null && firstBytes.Length > 0)
            {
                book.CoverBytes = firstBytes;
                book.CoverMediaType = TextAndDocParsers.GuessImageMime(sortedImages[0]);
            }

            // Detect chapter subfolders if organized by chapter directories, else create clean page landmarks
            string lastFolder = null;
            List<ChapterData> folderChapters = new List<ChapterData>();
            for (int i = 0; i < sortedImages.Count; i++)
            {
                string dir = Path.GetDirectoryName(sortedImages[i].Replace('/', '\\'));
                string folder = !string.IsNullOrEmpty(dir) ? Path.GetFileName(dir) : string.Empty;
                if (!string.IsNullOrEmpty(folder) && !string.Equals(folder, lastFolder, StringComparison.OrdinalIgnoreCase))
                {
                    folderChapters.Add(new ChapterData
                    {
                        Index = folderChapters.Count,
                        Title = folder,
                        Href = i.ToString()
                    });
                    lastFolder = folder;
                }
            }

            if (folderChapters.Count >= 2)
            {
                if (folderChapters[0].Href != "0")
                {
                    folderChapters.Insert(0, new ChapterData { Index = 0, Title = "封面 / 前页", Href = "0" });
                    for (int k = 0; k < folderChapters.Count; k++) folderChapters[k].Index = k;
                }
                book.Chapters.AddRange(folderChapters);
            }
            else
            {
                int step = sortedImages.Count <= 30 ? 5 : (sortedImages.Count <= 120 ? 10 : 20);
                for (int p = 0; p < sortedImages.Count; p += step)
                {
                    int endP = Math.Min(sortedImages.Count, p + step);
                    book.Chapters.Add(new ChapterData
                    {
                        Index = book.Chapters.Count,
                        Title = string.Format("第 {0}–{1} 页", p + 1, endP),
                        Href = p.ToString()
                    });
                }
            }

            book.Description = string.Format("图像/漫画卷册，共 {0} 页。支持 3D 翻页与日系右翻阅读。", sortedImages.Count);

            if (!metadataOnly)
            {
                book.FixedPageProvider = new ZipImagePageProvider(path, sortedImages);
            }
            return book;
        }

        private static byte[] ReadEntry(ZipArchive zip, string normalizedPath)
        {
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                if (string.Equals(e.FullName.Replace('\\', '/'), normalizedPath, StringComparison.OrdinalIgnoreCase))
                {
                    using (Stream s = e.Open())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            return null;
        }

        public static int NaturalCompare(string a, string b)
        {
            if (a == b) return 0;
            if (a == null) return -1;
            if (b == null) return 1;

            string[] pa = NaturalSplitRegex.Split(a);
            string[] pb = NaturalSplitRegex.Split(b);
            int len = Math.Min(pa.Length, pb.Length);
            for (int i = 0; i < len; i++)
            {
                if (pa[i] == pb[i]) continue;
                long na, nb;
                if (long.TryParse(pa[i], out na) && long.TryParse(pb[i], out nb))
                {
                    int cmp = na.CompareTo(nb);
                    if (cmp != 0) return cmp;
                }
                int sc = StringComparer.OrdinalIgnoreCase.Compare(pa[i], pb[i]);
                if (sc != 0) return sc;
            }
            return pa.Length.CompareTo(pb.Length);
        }
    }

    #endregion
}
