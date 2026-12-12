using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace BunkoShelf
{
    public class ImportPrep
    {
        public string SourcePath;
        public string Hash;
        public bool Duplicate;
        public BookItem Item;
    }

    public class LibraryManager
    {
        public string BaseDir { get; private set; }
        public string LibraryDir { get; private set; }
        public string CoversDir { get; private set; }
        public string DemoDir { get; private set; }
        public string StatePath { get; private set; }
        public LibraryState State { get; private set; }

        private readonly JavaScriptSerializer _json;
        private readonly DispatcherTimer _saveTimer;

        public LibraryManager(string baseDir)
        {
            BaseDir = Path.GetFullPath(baseDir);
            LibraryDir = Path.Combine(BaseDir, "Library");
            CoversDir = Path.Combine(BaseDir, "Covers");
            DemoDir = Path.Combine(BaseDir, "DemoBooks");
            StatePath = Path.Combine(BaseDir, "library.json");

            Directory.CreateDirectory(LibraryDir);
            Directory.CreateDirectory(CoversDir);
            Directory.CreateDirectory(DemoDir);

            _json = new JavaScriptSerializer();
            _json.MaxJsonLength = 64 * 1024 * 1024;

            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _saveTimer.Tick += delegate
            {
                _saveTimer.Stop();
                SaveState();
            };

            LoadState();
        }

        #region Persistence (relative paths · atomic writes · backup recovery)

        public void LoadState()
        {
            LibraryState loaded = TryLoadFrom(StatePath) ?? TryLoadFrom(StatePath + ".bak");
            if (loaded == null) loaded = new LibraryState();
            if (loaded.Books == null) loaded.Books = new List<BookItem>();

            foreach (BookItem b in loaded.Books)
            {
                b.EpubPath = ResolveOrHealPath(b.EpubPath, DemoDir, LibraryDir);
                b.CoverCachePath = ResolveOrHealPath(b.CoverCachePath, CoversDir, null);
                if (string.IsNullOrEmpty(b.Format))
                {
                    string ext = Path.GetExtension(b.EpubPath ?? string.Empty).TrimStart('.').ToUpperInvariant();
                    b.Format = string.IsNullOrEmpty(ext) ? "EPUB" : ext;
                }
                if (b.Bookmarks == null) b.Bookmarks = new List<BookmarkEntry>();
                if (b.Highlights == null) b.Highlights = new List<HighlightEntry>();
                if (b.PreferredZoom < 0.7 || b.PreferredZoom > 3.2) b.PreferredZoom = 1.0;
                if (b.SeriesName == null) b.SeriesName = string.Empty;
                if (b.ObiQuote == null) b.ObiQuote = string.Empty;
                if (b.PrefFontSize < 12.0 || b.PrefFontSize > 36.0) b.PrefFontSize = 17.5;
                if (b.PrefLineHeightScale < 1.35 || b.PrefLineHeightScale > 2.4) b.PrefLineHeightScale = 1.85;
                if (b.ReadingProgress >= 0.985) b.IsFinished = true;
                if (b.FileHash == null) b.FileHash = string.Empty;
                // Never silently delete a record (and its reading progress) just because the file moved.
                b.IsMissing = string.IsNullOrEmpty(b.EpubPath) || !File.Exists(b.EpubPath);
                if (!string.IsNullOrEmpty(b.CoverCachePath) && !File.Exists(b.CoverCachePath)) b.CoverCachePath = string.Empty;
            }
            if (loaded.ReaderFontSize < 12.0 || loaded.ReaderFontSize > 36.0) loaded.ReaderFontSize = 17.5;
            if (loaded.ReaderLineHeightScale < 1.35 || loaded.ReaderLineHeightScale > 2.4) loaded.ReaderLineHeightScale = 1.85;
            if (loaded.ReaderMarginLevel < 0 || loaded.ReaderMarginLevel > 2) loaded.ReaderMarginLevel = 1;
            if (loaded.ReaderCustomFontFamily == null) loaded.ReaderCustomFontFamily = string.Empty;
            if (loaded.ChineseScriptMode < 0 || loaded.ChineseScriptMode > 2) loaded.ChineseScriptMode = 0;
            if (string.IsNullOrWhiteSpace(loaded.OwnerSealName)) loaded.OwnerSealName = "藏书";
            if (loaded.DeskLightMode < 0 || loaded.DeskLightMode > 3) loaded.DeskLightMode = 1;
            if (loaded.AmbientSoundMode < 0 || loaded.AmbientSoundMode > 3) loaded.AmbientSoundMode = 1;
            State = loaded;
        }

        private string ResolveOrHealPath(string p, string primaryDir, string secondaryDir)
        {
            string resolved = ResolvePath(p);
            if (string.IsNullOrEmpty(resolved)) return string.Empty;
            // If an old absolute path points outside BaseDir, prefer the local copy inside BaseDir if present (portable migration)
            string baseWithSep = BaseDir.EndsWith("\\") ? BaseDir : BaseDir + "\\";
            bool insideBase = resolved.StartsWith(baseWithSep, StringComparison.OrdinalIgnoreCase);
            if (!insideBase || !File.Exists(resolved))
            {
                string fileName = Path.GetFileName(resolved);
                if (!string.IsNullOrEmpty(fileName))
                {
                    if (!string.IsNullOrEmpty(primaryDir))
                    {
                        string cand = Path.Combine(primaryDir, fileName);
                        if (File.Exists(cand)) return cand;
                    }
                    if (!string.IsNullOrEmpty(secondaryDir))
                    {
                        string cand = Path.Combine(secondaryDir, fileName);
                        if (File.Exists(cand)) return cand;
                    }
                }
            }
            return resolved;
        }

        private LibraryState TryLoadFrom(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                string raw = File.ReadAllText(path, Encoding.UTF8);
                LibraryState st = _json.Deserialize<LibraryState>(raw);
                if (st != null && st.Books != null) return st;
            }
            catch
            {
            }
            return null;
        }

        /// <summary>Coalesces frequent saves (page turns) into one write.</summary>
        public void RequestSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        public void FlushPendingSave()
        {
            if (_saveTimer.IsEnabled)
            {
                _saveTimer.Stop();
                SaveState();
            }
        }

        public void SaveState()
        {
            _saveTimer.Stop();
            List<KeyValuePair<string, string>> originals = new List<KeyValuePair<string, string>>();
            try
            {
                foreach (BookItem b in State.Books)
                {
                    originals.Add(new KeyValuePair<string, string>(b.EpubPath, b.CoverCachePath));
                    b.EpubPath = RelativizePath(b.EpubPath);
                    b.CoverCachePath = RelativizePath(b.CoverCachePath);
                }
                string json = _json.Serialize(State);

                string tmp = StatePath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(StatePath))
                {
                    try
                    {
                        File.Replace(tmp, StatePath, StatePath + ".bak", true);
                    }
                    catch
                    {
                        File.Copy(tmp, StatePath, true);
                        File.Delete(tmp);
                    }
                }
                else
                {
                    File.Move(tmp, StatePath);
                }
            }
            catch
            {
            }
            finally
            {
                for (int i = 0; i < originals.Count && i < State.Books.Count; i++)
                {
                    State.Books[i].EpubPath = originals[i].Key;
                    State.Books[i].CoverCachePath = originals[i].Value;
                }
            }
        }

        public string ResolvePath(string p)
        {
            if (string.IsNullOrEmpty(p)) return string.Empty;
            try
            {
                if (Path.IsPathRooted(p)) return p;
                return Path.GetFullPath(Path.Combine(BaseDir, p));
            }
            catch
            {
                return p;
            }
        }

        public string RelativizePath(string p)
        {
            if (string.IsNullOrEmpty(p)) return string.Empty;
            string baseWithSep = BaseDir.EndsWith("\\") ? BaseDir : BaseDir + "\\";
            if (p.StartsWith(baseWithSep, StringComparison.OrdinalIgnoreCase))
            {
                return p.Substring(baseWithSep.Length);
            }
            return p;
        }

        /// <summary>Deletes cover images no longer referenced by any book (leftovers from re-imports / removals).</summary>
        public int CleanupOrphanCovers()
        {
            int removed = 0;
            try
            {
                HashSet<string> referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (BookItem b in State.Books)
                {
                    if (!string.IsNullOrEmpty(b.CoverCachePath)) referenced.Add(Path.GetFullPath(b.CoverCachePath));
                }
                foreach (string f in Directory.GetFiles(CoversDir))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".gif" && ext != ".webp" && ext != ".bmp") continue;
                    if (referenced.Contains(Path.GetFullPath(f))) continue;
                    try
                    {
                        File.Delete(f);
                        removed++;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            return removed;
        }

        #endregion

        #region Import (hash de-duplication · background-safe prepare · UI-thread commit)

        public static string ComputeFileHash(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (SHA1 sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(h.Length * 2);
                foreach (byte x in h) sb.Append(x.ToString("x2"));
                return sb.ToString();
            }
        }

        public HashSet<string> SnapshotKnownHashes()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BookItem b in State.Books)
            {
                if (!string.IsNullOrEmpty(b.FileHash)) set.Add(b.FileHash);
            }
            return set;
        }

        public BookItem FindByHash(string hash)
        {
            if (string.IsNullOrEmpty(hash)) return null;
            return State.Books.FirstOrDefault(b => string.Equals(b.FileHash, hash, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Thread-safe: parses, copies and extracts the cover without touching State.</summary>
        public ImportPrep PrepareImport(string sourcePath, bool copyIntoLibrary, HashSet<string> knownHashes)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
            {
                throw new FileNotFoundException("找不到指定的书籍文件", sourcePath);
            }

            ImportPrep prep = new ImportPrep { SourcePath = sourcePath };
            prep.Hash = ComputeFileHash(sourcePath);
            if (knownHashes != null)
            {
                if (knownHashes.Contains(prep.Hash))
                {
                    prep.Duplicate = true;
                    return prep;
                }
                knownHashes.Add(prep.Hash);
            }

            using (ParsedEpub parsed = BookImporter.Parse(sourcePath, true))
            {
                string id = Guid.NewGuid().ToString("N").Substring(0, 12);
                string fileExt = Path.GetExtension(sourcePath);
                if (string.IsNullOrEmpty(fileExt)) fileExt = ".txt";

                string targetPath = sourcePath;
                if (copyIntoLibrary && !Path.GetFullPath(sourcePath).StartsWith(LibraryDir, StringComparison.OrdinalIgnoreCase))
                {
                    string safeName = SanitizeFileName(Path.GetFileNameWithoutExtension(sourcePath));
                    if (string.IsNullOrEmpty(safeName)) safeName = "book";
                    targetPath = Path.Combine(LibraryDir, string.Format("{0}_{1}{2}", safeName, id, fileExt.ToLowerInvariant()));
                    File.Copy(sourcePath, targetPath, true);
                }

                string coverPath = string.Empty;
                if (parsed.CoverBytes != null && parsed.CoverBytes.Length > 0)
                {
                    string ext = EpubParser.SniffImageExtension(parsed.CoverBytes, parsed.CoverMediaType);
                    coverPath = Path.Combine(CoversDir, id + ext);
                    File.WriteAllBytes(coverPath, parsed.CoverBytes);
                }

                SpinePalette palette = EpubParser.ExtractSpinePalette(parsed.CoverBytes, parsed.Title);

                int hash = Math.Abs((parsed.Title ?? id).GetHashCode());
                double heightFactor = 0.94 + (hash % 10) * 0.01;
                int spineStyle = hash % 3;

                prep.Item = new BookItem
                {
                    Id = id,
                    Format = string.IsNullOrEmpty(parsed.Format) ? fileExt.TrimStart('.').ToUpperInvariant() : parsed.Format,
                    Title = parsed.Title,
                    Author = parsed.Author,
                    Publisher = parsed.Publisher,
                    Description = parsed.Description,
                    EpubPath = targetPath,
                    CoverCachePath = coverPath,
                    FileHash = prep.Hash,
                    PageCount = parsed.EstimatedPages,
                    CharCount = parsed.TotalChars,
                    ChapterCount = Math.Max(1, parsed.Chapters.Count),
                    SpineBgHex = palette.BgHex,
                    SpineAccentHex = palette.AccentHex,
                    SpineTextHex = palette.TextHex,
                    SpineStyle = spineStyle,
                    HeightFactor = heightFactor,
                    SeriesName = SeriesHelper.InferSeriesName(parsed.Title),
                    AddedUtc = DateTime.UtcNow.ToString("o")
                };
            }
            return prep;
        }

        /// <summary>UI thread: adds the prepared book (or resolves the existing duplicate).</summary>
        public BookItem CommitImport(ImportPrep prep)
        {
            if (prep == null) return null;
            BookItem existing = FindByHash(prep.Hash);
            if (prep.Duplicate || existing != null)
            {
                if (prep.Item != null) DiscardPreparedFiles(prep.Item);
                return existing;
            }
            State.Books.Add(prep.Item);
            SaveState();
            return prep.Item;
        }

        private void DiscardPreparedFiles(BookItem item)
        {
            try
            {
                if (!string.IsNullOrEmpty(item.CoverCachePath) && File.Exists(item.CoverCachePath)) File.Delete(item.CoverCachePath);
                if (!string.IsNullOrEmpty(item.EpubPath) && item.EpubPath.StartsWith(LibraryDir, StringComparison.OrdinalIgnoreCase) && File.Exists(item.EpubPath))
                {
                    File.Delete(item.EpubPath);
                }
            }
            catch
            {
            }
        }

        /// <summary>Synchronous import (used for demo seeding).</summary>
        public BookItem ImportEpub(string sourcePath, bool copyIntoLibrary)
        {
            ImportPrep prep = PrepareImport(sourcePath, copyIntoLibrary, SnapshotKnownHashes());
            if (prep.Duplicate) return FindByHash(prep.Hash);
            return CommitImport(prep);
        }

        #endregion

        #region Book maintenance

        public void RemoveBook(BookItem book)
        {
            if (book == null) return;
            BookResourceCache.EvictBook(book.Id);
            State.Books.RemoveAll(b => b.Id == book.Id);
            try
            {
                if (!string.IsNullOrEmpty(book.CoverCachePath) && File.Exists(book.CoverCachePath)
                    && Path.GetFullPath(book.CoverCachePath).StartsWith(CoversDir, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(book.CoverCachePath);
                }
                if (!string.IsNullOrEmpty(book.EpubPath)
                    && Path.GetFullPath(book.EpubPath).StartsWith(LibraryDir, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(book.EpubPath))
                {
                    File.Delete(book.EpubPath);
                }
            }
            catch
            {
            }
            SaveState();
        }

        public void UpdateProgress(BookItem book, int pageIndex, double ratio, ReadingAnchor anchor)
        {
            if (book == null) return;
            book.CurrentPageInBook = Math.Max(0, pageIndex);
            book.CurrentChapterIndex = Math.Max(0, anchor.Chapter);
            book.CurrentBlockIndex = Math.Max(0, anchor.Block);
            book.CurrentCharOffset = Math.Max(0, anchor.Offset);
            book.AnchorVersion = 1;
            book.LastReadUtc = DateTime.UtcNow.ToString("o");
            book.ReadingProgress = Math.Max(0.0, Math.Min(1.0, ratio));
            if (book.ReadingProgress >= 0.985) book.IsFinished = true;
            RequestSave();
        }

        public void ReplaceCover(BookItem book, string imagePath)
        {
            byte[] bytes = File.ReadAllBytes(imagePath);
            if (BookTextureFactory.DecodeBitmapFromBytes(bytes, 64) == null)
            {
                throw new InvalidDataException("无法识别该图片格式。");
            }
            string ext = EpubParser.SniffImageExtension(bytes, null);
            string newPath = Path.Combine(CoversDir, string.Format("{0}_{1}{2}", book.Id, DateTime.UtcNow.Ticks % 1000000, ext));
            File.WriteAllBytes(newPath, bytes);

            string old = book.CoverCachePath;
            book.CoverCachePath = newPath;
            SpinePalette p = EpubParser.ExtractSpinePalette(bytes, book.Title);
            book.SpineBgHex = p.BgHex;
            book.SpineAccentHex = p.AccentHex;
            book.SpineTextHex = p.TextHex;
            try
            {
                if (!string.IsNullOrEmpty(old) && File.Exists(old) && Path.GetFullPath(old).StartsWith(CoversDir, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(old);
                }
            }
            catch
            {
            }
            BookResourceCache.EvictCovers(book.Id);
            SaveState();
        }

        public void RelinkBook(BookItem book, string newBookPath)
        {
            if (!File.Exists(newBookPath)) throw new FileNotFoundException("找不到指定的书籍文件", newBookPath);
            string fmt;
            using (ParsedEpub check = BookImporter.Parse(newBookPath, true))
            {
                fmt = check.Format;
            }
            string fileExt = Path.GetExtension(newBookPath);
            if (string.IsNullOrEmpty(fileExt)) fileExt = ".epub";
            string target = newBookPath;
            if (!Path.GetFullPath(newBookPath).StartsWith(LibraryDir, StringComparison.OrdinalIgnoreCase))
            {
                string safeName = SanitizeFileName(Path.GetFileNameWithoutExtension(newBookPath));
                target = Path.Combine(LibraryDir, string.Format("{0}_{1}{2}", string.IsNullOrEmpty(safeName) ? "book" : safeName, book.Id, fileExt.ToLowerInvariant()));
                File.Copy(newBookPath, target, true);
            }
            book.EpubPath = target;
            book.Format = string.IsNullOrEmpty(fmt) ? fileExt.TrimStart('.').ToUpperInvariant() : fmt;
            book.FileHash = ComputeFileHash(target);
            book.IsMissing = false;
            BookResourceCache.EvictBook(book.Id);
            SaveState();
        }

        public void MoveBook(BookItem dragged, BookItem target, bool after)
        {
            if (dragged == null || target == null || dragged.Id == target.Id) return;
            List<BookItem> list = State.Books;
            int from = list.FindIndex(b => b.Id == dragged.Id);
            if (from < 0) return;
            list.RemoveAt(from);
            int to = list.FindIndex(b => b.Id == target.Id);
            if (to < 0)
            {
                list.Insert(Math.Min(from, list.Count), dragged);
                return;
            }
            list.Insert(after ? to + 1 : to, dragged);
            SaveState();
        }

        #endregion

        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "book";
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            foreach (char c in name)
            {
                if (Array.IndexOf(invalid, c) < 0)
                {
                    sb.Append(c);
                }
            }
            string s = sb.ToString().Trim();
            if (s.Length > 40) s = s.Substring(0, 40);
            return s;
        }
    }
}
