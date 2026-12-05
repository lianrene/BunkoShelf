using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;

namespace BunkoShelf
{
    public class SpinePalette
    {
        public string BgHex { get; set; }
        public string AccentHex { get; set; }
        public string TextHex { get; set; }
    }

    public static class EpubParser
    {
        private const char BrMarker = '\u2028';

        private static readonly Dictionary<string, string> HtmlEntities = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "nbsp", "\u00A0" },
            { "ensp", "\u2002" },
            { "emsp", "\u2003" },
            { "thinsp", "\u2009" },
            { "mdash", "\u2014" },
            { "ndash", "\u2013" },
            { "hellip", "\u2026" },
            { "ldquo", "\u201C" },
            { "rdquo", "\u201D" },
            { "lsquo", "\u2018" },
            { "rsquo", "\u2019" },
            { "middot", "\u00B7" },
            { "bull", "\u2022" },
            { "copy", "\u00A9" },
            { "reg", "\u00AE" },
            { "trade", "\u2122" },
            { "times", "\u00D7" },
            { "divide", "\u00F7" },
            { "deg", "\u00B0" },
            { "laquo", "\u00AB" },
            { "raquo", "\u00BB" },
            { "hearts", "\u2665" },
            { "star", "\u2605" },
            { "larr", "\u2190" },
            { "rarr", "\u2192" }
        };

        private static readonly Regex NamedEntityRegex = new Regex("&([a-zA-Z]+);", RegexOptions.Compiled);
        private static readonly Regex DoctypeRegex = new Regex(@"<!DOCTYPE[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex WhitespaceRegex = new Regex(@"[ \t\r\n\f\v]+", RegexOptions.Compiled);
        private static readonly Regex BrSpaceRegex = new Regex(" ?\u2028 ?", RegexOptions.Compiled);
        private static readonly Regex EncodingDeclRegex = new Regex("(?:encoding|charset)\\s*=\\s*[\"']?([A-Za-z0-9_\\-]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private class ManifestItem
        {
            public string Id;
            public string Href;
            public string FullPath;
            public string MediaType;
            public string Properties;
        }

        private class TocEntry
        {
            public string File;
            public string Fragment;
            public string Title;
        }

        public static ParsedEpub Parse(string epubPath, bool metadataOnly)
        {
            if (string.IsNullOrEmpty(epubPath) || !File.Exists(epubPath))
            {
                throw new FileNotFoundException("找不到指定的 EPUB 文件。", epubPath);
            }

            ParsedEpub result = new ParsedEpub();
            result.FilePath = epubPath;
            result.Title = Path.GetFileNameWithoutExtension(epubPath);

            using (FileStream fs = new FileStream(epubPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                Dictionary<string, ZipArchiveEntry> entryMap = BuildEntryMap(zip);
                string opfPath = FindOpfPath(entryMap);
                if (string.IsNullOrEmpty(opfPath))
                {
                    throw new InvalidDataException("无效的 EPUB 文件：未找到 OPF 目录清单。");
                }

                string opfDir = GetZipDirectory(opfPath);
                XDocument opfDoc = ParseXmlSafe(ReadEntryText(entryMap, opfPath));
                if (opfDoc == null || opfDoc.Root == null)
                {
                    throw new InvalidDataException("无法解析 EPUB 的 OPF 元数据文件。");
                }

                // 1. Metadata (first dc:title wins — later titles are usually subtitles / collection names)
                string coverMetaId = null;
                bool titleSet = false;
                bool authorSet = false;
                XElement metadataElem = opfDoc.Root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("metadata", StringComparison.OrdinalIgnoreCase));
                if (metadataElem != null)
                {
                    foreach (XElement el in metadataElem.Elements())
                    {
                        string local = el.Name.LocalName.ToLowerInvariant();
                        string val = (el.Value ?? string.Empty).Trim();
                        if (local == "title" && !string.IsNullOrEmpty(val) && !titleSet)
                        {
                            result.Title = CleanSingleLine(val);
                            titleSet = true;
                        }
                        else if (local == "creator" && !string.IsNullOrEmpty(val) && !authorSet)
                        {
                            result.Author = CleanSingleLine(val);
                            authorSet = true;
                        }
                        else if (local == "publisher" && !string.IsNullOrEmpty(val))
                        {
                            result.Publisher = CleanSingleLine(val);
                        }
                        else if (local == "language" && !string.IsNullOrEmpty(val))
                        {
                            result.Language = val;
                        }
                        else if (local == "description" && !string.IsNullOrEmpty(val))
                        {
                            result.Description = CleanSingleLine(DecodeEntities(StripHtmlTags(val)));
                        }
                        else if (local == "meta")
                        {
                            string nameAttr = GetAttr(el, "name");
                            string contentAttr = GetAttr(el, "content");
                            if (string.Equals(nameAttr, "cover", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(contentAttr))
                            {
                                coverMetaId = contentAttr.Trim();
                            }
                        }
                    }
                }

                // 2. Manifest
                Dictionary<string, ManifestItem> manifestById = new Dictionary<string, ManifestItem>(StringComparer.OrdinalIgnoreCase);
                List<ManifestItem> manifestAll = new List<ManifestItem>();
                XElement manifestElem = opfDoc.Root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("manifest", StringComparison.OrdinalIgnoreCase));
                if (manifestElem != null)
                {
                    foreach (XElement item in manifestElem.Elements())
                    {
                        if (!item.Name.LocalName.Equals("item", StringComparison.OrdinalIgnoreCase)) continue;
                        ManifestItem mi = new ManifestItem();
                        mi.Id = GetAttr(item, "id");
                        mi.Href = SafeUnescape(GetAttr(item, "href"));
                        mi.FullPath = CombineZipPath(opfDir, mi.Href);
                        mi.MediaType = GetAttr(item, "media-type");
                        mi.Properties = GetAttr(item, "properties");
                        if (!string.IsNullOrEmpty(mi.Id) && !manifestById.ContainsKey(mi.Id))
                        {
                            manifestById[mi.Id] = mi;
                        }
                        manifestAll.Add(mi);
                    }
                }

                // 3. Spine
                List<ManifestItem> spineItems = new List<ManifestItem>();
                string ncxId = null;
                XElement spineElem = opfDoc.Root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("spine", StringComparison.OrdinalIgnoreCase));
                if (spineElem != null)
                {
                    ncxId = GetAttr(spineElem, "toc");
                    foreach (XElement itemref in spineElem.Elements())
                    {
                        if (!itemref.Name.LocalName.Equals("itemref", StringComparison.OrdinalIgnoreCase)) continue;
                        string idref = GetAttr(itemref, "idref");
                        ManifestItem mi;
                        if (!string.IsNullOrEmpty(idref) && manifestById.TryGetValue(idref, out mi))
                        {
                            spineItems.Add(mi);
                        }
                    }
                }

                // 4. TOC: file -> title, plus in-file #anchor split points (several chapters inside one XHTML)
                List<TocEntry> tocEntries = ParseTocEntries(entryMap, manifestAll, manifestById, ncxId);
                Dictionary<string, string> tocTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, Dictionary<string, string>> tocBreaks = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
                foreach (TocEntry te in tocEntries)
                {
                    if (!tocTitles.ContainsKey(te.File))
                    {
                        tocTitles[te.File] = te.Title;
                    }
                    else if (!string.IsNullOrEmpty(te.Fragment))
                    {
                        Dictionary<string, string> d;
                        if (!tocBreaks.TryGetValue(te.File, out d))
                        {
                            d = new Dictionary<string, string>(StringComparer.Ordinal);
                            tocBreaks[te.File] = d;
                        }
                        if (!d.ContainsKey(te.Fragment)) d[te.Fragment] = te.Title;
                    }
                }

                // 5. Cover image
                ManifestItem coverItem = FindCoverManifestItem(manifestAll, manifestById, coverMetaId);
                if (coverItem != null)
                {
                    result.CoverBytes = ReadEntryBytes(entryMap, coverItem.FullPath);
                    result.CoverMediaType = coverItem.MediaType;
                }

                if (result.CoverBytes == null && spineItems.Count > 0)
                {
                    string firstHtml = ReadEntryText(entryMap, spineItems[0].FullPath);
                    if (!string.IsNullOrEmpty(firstHtml))
                    {
                        string firstImgSrc = ExtractFirstImageSrc(firstHtml);
                        if (!string.IsNullOrEmpty(firstImgSrc))
                        {
                            string resolved = CombineZipPath(GetZipDirectory(spineItems[0].FullPath), SafeUnescape(firstImgSrc));
                            byte[] imgBytes = ReadEntryBytes(entryMap, resolved);
                            if (imgBytes != null && imgBytes.Length > 1000)
                            {
                                result.CoverBytes = imgBytes;
                                result.CoverMediaType = GuessMediaType(resolved);
                            }
                        }
                    }
                }

                if (result.CoverBytes == null)
                {
                    foreach (ManifestItem mi in manifestAll)
                    {
                        if (mi.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && mi.MediaType.IndexOf("svg", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            byte[] b = ReadEntryBytes(entryMap, mi.FullPath);
                            if (b != null && b.Length > 2000)
                            {
                                result.CoverBytes = b;
                                result.CoverMediaType = mi.MediaType;
                                break;
                            }
                        }
                    }
                }

                // 6. Chapters
                int totalCjkChars = 0;
                int totalLatinWords = 0;
                int totalImages = 0;
                int chapterCounter = 0;

                for (int i = 0; i < spineItems.Count; i++)
                {
                    ManifestItem si = spineItems[i];
                    if (si.Properties.IndexOf("nav", StringComparison.OrdinalIgnoreCase) >= 0 && spineItems.Count > 2)
                    {
                        continue;
                    }

                    string html = ReadEntryText(entryMap, si.FullPath);
                    if (string.IsNullOrEmpty(html)) continue;

                    string fileKey = NormalizeZipKey(si.FullPath);
                    string chapterDir = GetZipDirectory(si.FullPath);
                    string tocTitle;
                    tocTitles.TryGetValue(fileKey, out tocTitle);
                    Dictionary<string, string> breaks;
                    Dictionary<string, string> breaksCopy = tocBreaks.TryGetValue(fileKey, out breaks)
                        ? new Dictionary<string, string>(breaks, StringComparer.Ordinal)
                        : null;

                    List<ContentBlock> blocks = ParseChapterHtml(html, chapterDir, entryMap, breaksCopy);

                    bool isPureCoverPage = (i == 0 && blocks.Count == 1 && blocks[0].Type == ContentBlockType.Illustration
                        && spineItems.Count > 1
                        && (si.Id.IndexOf("cover", StringComparison.OrdinalIgnoreCase) >= 0
                            || si.Href.IndexOf("cover", StringComparison.OrdinalIgnoreCase) >= 0));
                    if (isPureCoverPage) continue;

                    // Split at TOC anchors
                    List<List<ContentBlock>> segments = new List<List<ContentBlock>>();
                    List<string> segmentTitles = new List<string>();
                    List<ContentBlock> cur = new List<ContentBlock>();
                    string curTitle = tocTitle;
                    foreach (ContentBlock b in blocks)
                    {
                        if (b.Type == ContentBlockType.ChapterBreak)
                        {
                            segments.Add(cur);
                            segmentTitles.Add(curTitle);
                            cur = new List<ContentBlock>();
                            curTitle = b.Text;
                            continue;
                        }
                        cur.Add(b);
                    }
                    segments.Add(cur);
                    segmentTitles.Add(curTitle);

                    for (int s = 0; s < segments.Count; s++)
                    {
                        List<ContentBlock> seg = segments[s];
                        if (seg.Count == 0) continue;

                        ChapterData ch = new ChapterData();
                        ch.Href = si.FullPath;
                        ch.Title = segmentTitles[s] ?? string.Empty;

                        int chChars = 0;
                        int chImages = 0;
                        foreach (ContentBlock b in seg)
                        {
                            if (b.Type == ContentBlockType.Illustration)
                            {
                                chImages++;
                                totalImages++;
                            }
                            else if (!string.IsNullOrEmpty(b.Text))
                            {
                                string plain = RubyText.Strip(b.Text);
                                int cjk, words;
                                CountTextStats(plain, out cjk, out words);
                                totalCjkChars += cjk;
                                totalLatinWords += words;
                                chChars += plain.Length;

                                if (string.IsNullOrEmpty(ch.Title) && b.Type == ContentBlockType.Heading)
                                {
                                    ch.Title = plain.Replace('\n', ' ');
                                }
                            }
                        }

                        chapterCounter++;
                        ch.Index = result.Chapters.Count;
                        if (string.IsNullOrEmpty(ch.Title))
                        {
                            ch.Title = string.Format("第 {0} 节", chapterCounter);
                        }
                        ch.CharCount = chChars;
                        ch.ImageCount = chImages;
                        if (!metadataOnly)
                        {
                            ch.Blocks = seg;
                        }
                        result.Chapters.Add(ch);
                    }
                }

                result.TotalChars = totalCjkChars + totalLatinWords * 5;
                result.TotalWords = totalLatinWords;
                result.TotalIllustrations = totalImages;

                double textPages = (totalCjkChars / 450.0) + (totalLatinWords / 250.0);
                double structuralPages = totalImages * 1.0 + result.Chapters.Count * 0.45 + 6.0;
                result.EstimatedPages = Math.Max(32, (int)Math.Round(textPages + structuralPages));
            }

            return result;
        }

        /// <summary>Reads one archive entry (used for lazy illustration loading).</summary>
        public static byte[] ReadEntryBytesFromFile(string epubPath, string key)
        {
            if (string.IsNullOrEmpty(epubPath) || !File.Exists(epubPath) || string.IsNullOrEmpty(key)) return null;
            using (FileStream fs = new FileStream(epubPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                string norm = NormalizeZipKey(key);
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (string.Equals(NormalizeZipKey(e.FullName), norm, StringComparison.OrdinalIgnoreCase))
                    {
                        using (Stream s = e.Open())
                        using (MemoryStream ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            return ms.ToArray();
                        }
                    }
                }
            }
            return null;
        }

        #region Zip paths

        private static Dictionary<string, ZipArchiveEntry> BuildEntryMap(ZipArchive zip)
        {
            Dictionary<string, ZipArchiveEntry> map = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string key = NormalizeZipKey(entry.FullName);
                if (!map.ContainsKey(key))
                {
                    map[key] = entry;
                }
            }
            return map;
        }

        private static string NormalizeZipKey(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            string p = path.Replace('\\', '/');
            int hash = p.IndexOf('#');
            if (hash >= 0) p = p.Substring(0, hash);
            while (p.StartsWith("/")) p = p.Substring(1);
            return p;
        }

        private static string GetZipDirectory(string path)
        {
            string p = NormalizeZipKey(path);
            int idx = p.LastIndexOf('/');
            return idx > 0 ? p.Substring(0, idx) : string.Empty;
        }

        private static string CombineZipPath(string baseDir, string relative)
        {
            if (string.IsNullOrEmpty(relative)) return NormalizeZipKey(baseDir);
            string rel = relative.Replace('\\', '/');
            int hash = rel.IndexOf('#');
            if (hash >= 0) rel = rel.Substring(0, hash);
            if (rel.StartsWith("/")) return NormalizeZipKey(rel);

            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(baseDir))
            {
                parts.AddRange(baseDir.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries));
            }
            foreach (string seg in rel.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (seg == ".") continue;
                if (seg == "..")
                {
                    if (parts.Count > 0) parts.RemoveAt(parts.Count - 1);
                }
                else
                {
                    parts.Add(seg);
                }
            }
            return string.Join("/", parts.ToArray());
        }

        /// <summary>Uri.UnescapeDataString throws on stray '%' (e.g. "100%.xhtml") — fall back to the raw value.</summary>
        private static string SafeUnescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            if (s.IndexOf('%') < 0) return s;
            try
            {
                return Uri.UnescapeDataString(s);
            }
            catch
            {
                return s;
            }
        }

        private static string FindOpfPath(Dictionary<string, ZipArchiveEntry> entryMap)
        {
            string containerXml = ReadEntryText(entryMap, "META-INF/container.xml");
            if (!string.IsNullOrEmpty(containerXml))
            {
                XDocument doc = ParseXmlSafe(containerXml);
                if (doc != null)
                {
                    XElement rf = doc.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals("rootfile", StringComparison.OrdinalIgnoreCase));
                    if (rf != null)
                    {
                        string fp = GetAttr(rf, "full-path");
                        if (!string.IsNullOrEmpty(fp))
                        {
                            string key = NormalizeZipKey(SafeUnescape(fp));
                            if (entryMap.ContainsKey(key)) return key;
                        }
                    }
                }
            }

            foreach (string key in entryMap.Keys)
            {
                if (key.EndsWith(".opf", StringComparison.OrdinalIgnoreCase))
                {
                    return key;
                }
            }
            return null;
        }

        #endregion

        #region Cover & TOC

        private static ManifestItem FindCoverManifestItem(List<ManifestItem> all, Dictionary<string, ManifestItem> byId, string coverMetaId)
        {
            foreach (ManifestItem mi in all)
            {
                if (mi.Properties.IndexOf("cover-image", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return mi;
                }
            }

            if (!string.IsNullOrEmpty(coverMetaId))
            {
                ManifestItem found;
                if (byId.TryGetValue(coverMetaId, out found) && found.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                {
                    return found;
                }
                foreach (ManifestItem mi in all)
                {
                    if (mi.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                        && (mi.Href.EndsWith(coverMetaId, StringComparison.OrdinalIgnoreCase)
                            || mi.FullPath.EndsWith(coverMetaId, StringComparison.OrdinalIgnoreCase)))
                    {
                        return mi;
                    }
                }
            }

            foreach (ManifestItem mi in all)
            {
                if (mi.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                    && (mi.Id.IndexOf("cover", StringComparison.OrdinalIgnoreCase) >= 0
                        || mi.Href.IndexOf("cover", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return mi;
                }
            }

            return null;
        }

        private static List<TocEntry> ParseTocEntries(
            Dictionary<string, ZipArchiveEntry> entryMap,
            List<ManifestItem> manifestAll,
            Dictionary<string, ManifestItem> manifestById,
            string ncxId)
        {
            List<TocEntry> list = new List<TocEntry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // EPUB 3 nav (prefer the epub:type="toc" nav; ignore landmarks / page-list)
            ManifestItem navItem = manifestAll.FirstOrDefault(m => m.Properties.IndexOf("nav", StringComparison.OrdinalIgnoreCase) >= 0);
            if (navItem != null)
            {
                XDocument navDoc = ParseXmlSafe(ReadEntryText(entryMap, navItem.FullPath));
                if (navDoc != null)
                {
                    string navDir = GetZipDirectory(navItem.FullPath);
                    List<XElement> navs = navDoc.Descendants().Where(e => e.Name.LocalName.Equals("nav", StringComparison.OrdinalIgnoreCase)).ToList();
                    XElement tocNav = navs.FirstOrDefault(n => n.Attributes().Any(a => a.Name.LocalName == "type" && a.Value.IndexOf("toc", StringComparison.OrdinalIgnoreCase) >= 0));
                    IEnumerable<XElement> scope = tocNav != null ? tocNav.Descendants() : navDoc.Descendants();
                    foreach (XElement a in scope.Where(e => e.Name.LocalName.Equals("a", StringComparison.OrdinalIgnoreCase)))
                    {
                        AddTocEntry(list, seen, navDir, GetAttr(a, "href"), CleanSingleLine(RubyText.Strip(CollectVisibleText(a))));
                    }
                }
            }

            // EPUB 2 NCX
            if (list.Count == 0)
            {
                ManifestItem ncxItem = null;
                if (!string.IsNullOrEmpty(ncxId)) manifestById.TryGetValue(ncxId, out ncxItem);
                if (ncxItem == null)
                {
                    ncxItem = manifestAll.FirstOrDefault(m => m.MediaType.IndexOf("ncx", StringComparison.OrdinalIgnoreCase) >= 0
                        || m.Href.EndsWith(".ncx", StringComparison.OrdinalIgnoreCase));
                }
                if (ncxItem != null)
                {
                    XDocument ncxDoc = ParseXmlSafe(ReadEntryText(entryMap, ncxItem.FullPath));
                    if (ncxDoc != null)
                    {
                        string ncxDir = GetZipDirectory(ncxItem.FullPath);
                        foreach (XElement np in ncxDoc.Descendants().Where(e => e.Name.LocalName.Equals("navPoint", StringComparison.OrdinalIgnoreCase)))
                        {
                            XElement label = np.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals("text", StringComparison.OrdinalIgnoreCase));
                            XElement content = np.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("content", StringComparison.OrdinalIgnoreCase));
                            if (label != null && content != null)
                            {
                                AddTocEntry(list, seen, ncxDir, GetAttr(content, "src"), CleanSingleLine(label.Value));
                            }
                        }
                    }
                }
            }

            return list;
        }

        private static void AddTocEntry(List<TocEntry> list, HashSet<string> seen, string baseDir, string href, string title)
        {
            if (string.IsNullOrEmpty(href) || string.IsNullOrEmpty(title)) return;
            string raw = SafeUnescape(href);
            string frag = string.Empty;
            int h = raw.IndexOf('#');
            if (h >= 0)
            {
                frag = raw.Substring(h + 1);
                raw = raw.Substring(0, h);
            }
            if (string.IsNullOrEmpty(raw)) return;
            string file = NormalizeZipKey(CombineZipPath(baseDir, raw));
            if (!seen.Add(file + "#" + frag)) return;
            list.Add(new TocEntry { File = file, Fragment = frag, Title = title });
        }

        #endregion

        #region Chapter XHTML → content blocks (ruby · <br> · anchors)

        private static List<ContentBlock> ParseChapterHtml(
            string html,
            string chapterDir,
            Dictionary<string, ZipArchiveEntry> entryMap,
            Dictionary<string, string> breaks)
        {
            List<ContentBlock> blocks = new List<ContentBlock>();
            XDocument doc = ParseXmlSafe(html);
            if (doc != null && doc.Root != null)
            {
                XElement body = doc.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals("body", StringComparison.OrdinalIgnoreCase));
                if (body == null) body = doc.Root;
                ExtractBlocksFromXml(body, chapterDir, entryMap, breaks, blocks);
                if (blocks.Any(b => b.Type != ContentBlockType.ChapterBreak))
                {
                    return blocks;
                }
                blocks.Clear();
            }

            ParseChapterHtmlFallback(html, chapterDir, entryMap, blocks);
            return blocks;
        }

        private static string FindBreakTitle(XElement el, Dictionary<string, string> breaks, bool deep)
        {
            if (breaks == null || breaks.Count == 0) return null;
            string id = GetAttr(el, "id");
            string title;
            if (!string.IsNullOrEmpty(id) && breaks.TryGetValue(id, out title))
            {
                breaks.Remove(id);
                return title;
            }
            if (deep)
            {
                foreach (XElement d in el.Descendants())
                {
                    string did = GetAttr(d, "id");
                    if (!string.IsNullOrEmpty(did) && breaks.TryGetValue(did, out title))
                    {
                        breaks.Remove(did);
                        return title;
                    }
                }
            }
            return null;
        }

        private static void ExtractBlocksFromXml(
            XElement container,
            string chapterDir,
            Dictionary<string, ZipArchiveEntry> entryMap,
            Dictionary<string, string> breaks,
            List<ContentBlock> blocks)
        {
            StringBuilder inlineAccum = new StringBuilder();

            Action flushInline = delegate
            {
                string txt = NormalizeParagraph(inlineAccum.ToString());
                inlineAccum.Length = 0;
                if (!string.IsNullOrEmpty(txt))
                {
                    blocks.Add(new ContentBlock { Type = ContentBlockType.Paragraph, Text = txt });
                }
            };

            foreach (XNode node in container.Nodes())
            {
                if (node is XText)
                {
                    inlineAccum.Append(((XText)node).Value);
                    continue;
                }

                XElement el = node as XElement;
                if (el == null) continue;
                string tag = el.Name.LocalName.ToLowerInvariant();

                if (tag == "script" || tag == "style" || tag == "head" || tag == "title" || tag == "rt" || tag == "rp")
                {
                    continue;
                }

                bool isContainer = tag == "div" || tag == "section" || tag == "article" || tag == "main" || tag == "figure" || tag == "ul" || tag == "ol" || tag == "body";
                string breakTitle = FindBreakTitle(el, breaks, !isContainer);
                if (breakTitle != null)
                {
                    flushInline();
                    blocks.Add(new ContentBlock { Type = ContentBlockType.ChapterBreak, Text = breakTitle });
                }

                if (tag == "hr")
                {
                    flushInline();
                    blocks.Add(new ContentBlock { Type = ContentBlockType.Separator, Text = "✦  ✦  ✦" });
                    continue;
                }

                if (tag == "img" || tag == "image")
                {
                    flushInline();
                    string src = GetAttr(el, "src");
                    if (string.IsNullOrEmpty(src)) src = GetAttr(el, "href");
                    TryAddIllustration(src, chapterDir, entryMap, blocks);
                    continue;
                }

                if (tag == "svg")
                {
                    flushInline();
                    foreach (XElement imgEl in el.Descendants().Where(e => e.Name.LocalName.Equals("image", StringComparison.OrdinalIgnoreCase)))
                    {
                        string src = GetAttr(imgEl, "href");
                        if (string.IsNullOrEmpty(src)) src = GetAttr(imgEl, "src");
                        TryAddIllustration(src, chapterDir, entryMap, blocks);
                    }
                    continue;
                }

                if (tag == "h1" || tag == "h2" || tag == "h3" || tag == "h4" || tag == "h5" || tag == "h6")
                {
                    flushInline();
                    string htxt = NormalizeParagraph(CollectVisibleText(el)).Replace('\n', ' ');
                    if (!string.IsNullOrEmpty(htxt))
                    {
                        int lvl = tag[1] - '0';
                        blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = htxt, Level = lvl });
                    }
                    continue;
                }

                if (tag == "p" || tag == "li" || tag == "blockquote" || tag == "dd" || tag == "dt")
                {
                    flushInline();
                    bool hasImg = el.Descendants().Any(e =>
                        e.Name.LocalName.Equals("img", StringComparison.OrdinalIgnoreCase)
                        || e.Name.LocalName.Equals("image", StringComparison.OrdinalIgnoreCase)
                        || e.Name.LocalName.Equals("svg", StringComparison.OrdinalIgnoreCase));
                    bool hasBlockChildren = el.Elements().Any(e =>
                    {
                        string t = e.Name.LocalName.ToLowerInvariant();
                        return t == "p" || t == "div" || t == "blockquote" || t == "ul" || t == "ol";
                    });
                    if (hasImg || hasBlockChildren)
                    {
                        ExtractBlocksFromXml(el, chapterDir, entryMap, breaks, blocks);
                    }
                    else
                    {
                        string ptxt = NormalizeParagraph(CollectVisibleText(el));
                        if (!string.IsNullOrEmpty(ptxt))
                        {
                            blocks.Add(new ContentBlock { Type = ContentBlockType.Paragraph, Text = ptxt });
                        }
                    }
                    continue;
                }

                if (isContainer || tag == "table" || tag == "tbody" || tag == "tr" || tag == "td" || tag == "dl" || tag == "aside" || tag == "header" || tag == "footer" || tag == "nav")
                {
                    flushInline();
                    ExtractBlocksFromXml(el, chapterDir, entryMap, breaks, blocks);
                    continue;
                }

                if (tag == "br")
                {
                    flushInline();
                    continue;
                }

                // Inline element (span, em, strong, ruby, a, etc.)
                AppendInlineElement(el, inlineAccum);
            }

            flushInline();
        }

        private static string CollectVisibleText(XElement el)
        {
            StringBuilder sb = new StringBuilder();
            AppendVisibleChildren(el, sb);
            return sb.ToString();
        }

        private static void AppendVisibleChildren(XElement el, StringBuilder sb)
        {
            foreach (XNode n in el.Nodes())
            {
                XText xt = n as XText;
                if (xt != null)
                {
                    sb.Append(xt.Value);
                    continue;
                }
                XElement child = n as XElement;
                if (child != null) AppendInlineElement(child, sb);
            }
        }

        private static void AppendInlineElement(XElement el, StringBuilder sb)
        {
            string tag = el.Name.LocalName.ToLowerInvariant();
            if (tag == "rt" || tag == "rp" || tag == "script" || tag == "style") return;
            if (tag == "br")
            {
                sb.Append(BrMarker);
                return;
            }
            if (tag == "ruby")
            {
                sb.Append(BuildRubyMarkup(el));
                return;
            }
            AppendVisibleChildren(el, sb);
        }

        /// <summary>&lt;ruby&gt;漢字&lt;rp&gt;(&lt;/rp&gt;&lt;rt&gt;かんじ&lt;/rt&gt;&lt;rp&gt;)&lt;/rp&gt;&lt;/ruby&gt; → marked base+annotation.</summary>
        private static string BuildRubyMarkup(XElement ruby)
        {
            StringBuilder b = new StringBuilder();
            StringBuilder r = new StringBuilder();
            foreach (XNode n in ruby.Nodes())
            {
                XText xt = n as XText;
                if (xt != null)
                {
                    b.Append(xt.Value);
                    continue;
                }
                XElement c = n as XElement;
                if (c == null) continue;
                string t = c.Name.LocalName.ToLowerInvariant();
                if (t == "rp") continue;
                if (t == "rt" || t == "rtc") r.Append(RubyText.Strip(CollectVisibleText(c)));
                else b.Append(RubyText.Strip(CollectVisibleText(c)));
            }
            return RubyText.Build(b.ToString(), r.ToString());
        }

        private static void ParseChapterHtmlFallback(
            string html,
            string chapterDir,
            Dictionary<string, ZipArchiveEntry> entryMap,
            List<ContentBlock> blocks)
        {
            string body = html;
            Match bodyMatch = Regex.Match(html, @"<body[^>]*>(.*?)</body>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (bodyMatch.Success) body = bodyMatch.Groups[1].Value;

            body = Regex.Replace(body, @"<(script|style)[^>]*>.*?</\1>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            body = Regex.Replace(body, @"<ruby[^>]*>(.*?)</ruby>", delegate(Match m)
            {
                string inner = m.Groups[1].Value;
                StringBuilder rt = new StringBuilder();
                foreach (Match rm in Regex.Matches(inner, @"<rt[^>]*>(.*?)</rt>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
                {
                    rt.Append(rm.Groups[1].Value);
                }
                string baseText = Regex.Replace(inner, @"<(rt|rp)[^>]*>.*?</\1>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                return RubyText.Build(DecodeEntities(StripHtmlTags(baseText)), DecodeEntities(StripHtmlTags(rt.ToString())));
            }, RegexOptions.IgnoreCase | RegexOptions.Singleline);
            body = Regex.Replace(body, @"<(rt|rp)[^>]*>.*?</\1>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            body = Regex.Replace(body, @"<br\s*/?>", BrMarker.ToString(), RegexOptions.IgnoreCase);

            Regex tokenRegex = new Regex(
                @"<(h[1-6])[^>]*>(.*?)</\1>|<img[^>]+src\s*=\s*[""']([^""']+)[""'][^>]*>|<image[^>]+href\s*=\s*[""']([^""']+)[""'][^>]*>|<p[^>]*>(.*?)</p>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);

            foreach (Match m in tokenRegex.Matches(body))
            {
                if (m.Groups[1].Success)
                {
                    string txt = NormalizeParagraph(DecodeEntities(StripHtmlTags(m.Groups[2].Value))).Replace('\n', ' ');
                    if (!string.IsNullOrEmpty(txt))
                    {
                        blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = txt, Level = 2 });
                    }
                }
                else if (m.Groups[3].Success)
                {
                    TryAddIllustration(m.Groups[3].Value, chapterDir, entryMap, blocks);
                }
                else if (m.Groups[4].Success)
                {
                    TryAddIllustration(m.Groups[4].Value, chapterDir, entryMap, blocks);
                }
                else if (m.Groups[5].Success)
                {
                    string inner = m.Groups[5].Value;
                    Match innerImg = Regex.Match(inner, @"<img[^>]+src\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                    if (innerImg.Success)
                    {
                        TryAddIllustration(innerImg.Groups[1].Value, chapterDir, entryMap, blocks);
                    }
                    string txt = NormalizeParagraph(DecodeEntities(StripHtmlTags(inner)));
                    if (!string.IsNullOrEmpty(txt))
                    {
                        blocks.Add(new ContentBlock { Type = ContentBlockType.Paragraph, Text = txt });
                    }
                }
            }

            if (blocks.Count == 0)
            {
                string plain = DecodeEntities(StripHtmlTags(body));
                foreach (string line in plain.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string t = NormalizeParagraph(line);
                    if (!string.IsNullOrEmpty(t))
                    {
                        blocks.Add(new ContentBlock { Type = ContentBlockType.Paragraph, Text = t });
                    }
                }
            }
        }

        private static void TryAddIllustration(string src, string chapterDir, Dictionary<string, ZipArchiveEntry> entryMap, List<ContentBlock> blocks)
        {
            if (string.IsNullOrEmpty(src)) return;
            if (src.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || src.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
            string resolved = NormalizeZipKey(CombineZipPath(chapterDir, SafeUnescape(src)));
            if (!entryMap.ContainsKey(resolved)) return;
            if (resolved.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) return;

            // Images are decoded lazily on demand (ParsedEpub.GetIllustration) — keeps big EPUBs light in memory.
            blocks.Add(new ContentBlock
            {
                Type = ContentBlockType.Illustration,
                ImageKey = resolved
            });
        }

        private static string ExtractFirstImageSrc(string html)
        {
            Match m = Regex.Match(html, @"<(?:img|image)[^>]+(?:src|href)\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        #endregion

        #region Text helpers

        private static XDocument ParseXmlSafe(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml)) return null;
            try
            {
                string cleaned = xml.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
                cleaned = DoctypeRegex.Replace(cleaned, string.Empty);
                cleaned = DecodeNamedEntitiesForXml(cleaned);
                XmlReaderSettings settings = new XmlReaderSettings();
                settings.DtdProcessing = DtdProcessing.Ignore;
                settings.XmlResolver = null;
                settings.CheckCharacters = false;
                using (StringReader sr = new StringReader(cleaned))
                using (XmlReader xr = XmlReader.Create(sr, settings))
                {
                    return XDocument.Load(xr, LoadOptions.PreserveWhitespace);
                }
            }
            catch
            {
                return null;
            }
        }

        private static string DecodeNamedEntitiesForXml(string input)
        {
            return NamedEntityRegex.Replace(input, delegate(Match m)
            {
                string name = m.Groups[1].Value;
                if (name == "amp" || name == "lt" || name == "gt" || name == "quot" || name == "apos")
                {
                    return m.Value;
                }
                string rep;
                if (HtmlEntities.TryGetValue(name, out rep))
                {
                    return rep;
                }
                string decoded = WebUtility.HtmlDecode(m.Value);
                return decoded != m.Value ? decoded : " ";
            });
        }

        private static string DecodeEntities(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            string r = DecodeNamedEntitiesForXml(s);
            return WebUtility.HtmlDecode(r);
        }

        private static string StripHtmlTags(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return Regex.Replace(s, "<[^>]+>", " ");
        }

        private static string CleanSingleLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return WhitespaceRegex.Replace(s.Replace(BrMarker, ' '), " ").Trim();
        }

        /// <summary>Collapses source whitespace but keeps real &lt;br/&gt; line breaks as '\n'.</summary>
        private static string NormalizeParagraph(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            string cleaned = s.Replace('\u00A0', ' ').Replace('\t', ' ');
            cleaned = WhitespaceRegex.Replace(cleaned, " ");
            cleaned = BrSpaceRegex.Replace(cleaned, BrMarker.ToString());
            cleaned = cleaned.Trim(' ', BrMarker);
            while (cleaned.IndexOf("\u2028\u2028\u2028", StringComparison.Ordinal) >= 0)
            {
                cleaned = cleaned.Replace("\u2028\u2028\u2028", "\u2028\u2028");
            }
            cleaned = cleaned.Replace(BrMarker, '\n');
            cleaned = cleaned.TrimStart('\u3000', ' ');
            return cleaned;
        }

        private static void CountTextStats(string text, out int cjkChars, out int latinWords)
        {
            cjkChars = 0;
            latinWords = 0;
            bool inWord = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if ((ch >= 0x4E00 && ch <= 0x9FFF)
                    || (ch >= 0x3040 && ch <= 0x30FF)
                    || (ch >= 0x3400 && ch <= 0x4DBF)
                    || (ch >= 0xFF00 && ch <= 0xFFEF)
                    || (ch >= 0x3000 && ch <= 0x303F)
                    || (ch >= 0xAC00 && ch <= 0xD7AF))
                {
                    cjkChars++;
                    if (inWord)
                    {
                        latinWords++;
                        inWord = false;
                    }
                }
                else if (char.IsLetterOrDigit(ch))
                {
                    inWord = true;
                }
                else if (inWord)
                {
                    latinWords++;
                    inWord = false;
                }
            }
            if (inWord) latinWords++;
        }

        private static string GetAttr(XElement el, string localName)
        {
            foreach (XAttribute a in el.Attributes())
            {
                if (a.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase))
                {
                    return a.Value ?? string.Empty;
                }
            }
            return string.Empty;
        }

        private static string ReadEntryText(Dictionary<string, ZipArchiveEntry> entryMap, string path)
        {
            byte[] bytes = ReadEntryBytes(entryMap, path);
            if (bytes == null) return null;
            return DecodeTextBytes(bytes);
        }

        /// <summary>BOM / XML-declaration / meta-charset aware decoding (GBK, Big5, Shift_JIS, UTF-16 EPUBs).</summary>
        private static string DecodeTextBytes(byte[] bytes)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }

            string head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 1024));
            Match m = EncodingDeclRegex.Match(head);
            if (m.Success)
            {
                string encName = m.Groups[1].Value;
                if (!encName.Equals("utf-8", StringComparison.OrdinalIgnoreCase) && !encName.Equals("utf8", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        Encoding enc = Encoding.GetEncoding(encName);
                        return enc.GetString(bytes);
                    }
                    catch
                    {
                    }
                }
            }
            return Encoding.UTF8.GetString(bytes);
        }

        private static byte[] ReadEntryBytes(Dictionary<string, ZipArchiveEntry> entryMap, string path)
        {
            string key = NormalizeZipKey(path);
            ZipArchiveEntry entry;
            if (!entryMap.TryGetValue(key, out entry))
            {
                return null;
            }
            using (Stream s = entry.Open())
            using (MemoryStream ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static string GuessMediaType(string path)
        {
            string ext = Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
            if (ext == ".png") return "image/png";
            if (ext == ".gif") return "image/gif";
            if (ext == ".webp") return "image/webp";
            if (ext == ".bmp") return "image/bmp";
            return "image/jpeg";
        }

        /// <summary>Picks the cover file extension from the real image signature (not the declared media type).</summary>
        public static string SniffImageExtension(byte[] b, string mediaType)
        {
            if (b != null && b.Length >= 12)
            {
                if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return ".png";
                if (b[0] == 0xFF && b[1] == 0xD8) return ".jpg";
                if (b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46) return ".gif";
                if (b[0] == 0x42 && b[1] == 0x4D) return ".bmp";
                if (b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46 && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50) return ".webp";
            }
            if (!string.IsNullOrEmpty(mediaType))
            {
                if (mediaType.IndexOf("png", StringComparison.OrdinalIgnoreCase) >= 0) return ".png";
                if (mediaType.IndexOf("webp", StringComparison.OrdinalIgnoreCase) >= 0) return ".webp";
                if (mediaType.IndexOf("gif", StringComparison.OrdinalIgnoreCase) >= 0) return ".gif";
            }
            return ".jpg";
        }

        #endregion

        /// <summary>
        /// Samples the cover art (via WIC, so WebP / CMYK JPEG etc. work) to produce a harmonious spine palette.
        /// Thread-safe: only frozen imaging objects are used.
        /// </summary>
        public static SpinePalette ExtractSpinePalette(byte[] coverBytes, string titleSeed)
        {
            if (coverBytes != null && coverBytes.Length > 0)
            {
                try
                {
                    BitmapSource src = BookTextureFactory.DecodeBitmapFromBytes(coverBytes, 56);
                    if (src != null)
                    {
                        FormatConvertedBitmap fc = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                        int w = fc.PixelWidth;
                        int h = fc.PixelHeight;
                        byte[] px = new byte[w * h * 4];
                        fc.CopyPixels(px, w * 4, 0);

                        long sumR = 0, sumG = 0, sumB = 0, count = 0;
                        int bestSatScore = -1;
                        Color accent = Color.FromRgb(228, 178, 84);

                        for (int y = 0; y < h; y++)
                        {
                            for (int x = 0; x < w; x++)
                            {
                                int o = (y * w + x) * 4;
                                byte bb = px[o], gg = px[o + 1], rr = px[o + 2], aa = px[o + 3];
                                if (aa < 180) continue;

                                int weight = (x < w / 4) ? 2 : 1;
                                sumR += rr * weight;
                                sumG += gg * weight;
                                sumB += bb * weight;
                                count += weight;

                                int max = Math.Max(rr, Math.Max(gg, bb));
                                int min = Math.Min(rr, Math.Min(gg, bb));
                                int sat = max - min;
                                int lum = (rr * 299 + gg * 587 + bb * 114) / 1000;
                                if (sat > 45 && lum > 55 && lum < 225)
                                {
                                    int score = sat * 2 - Math.Abs(lum - 140);
                                    if (score > bestSatScore)
                                    {
                                        bestSatScore = score;
                                        accent = Color.FromRgb(rr, gg, bb);
                                    }
                                }
                            }
                        }

                        if (count > 0)
                        {
                            Color bg = Color.FromRgb((byte)(sumR / count), (byte)(sumG / count), (byte)(sumB / count));
                            double lumBg = ColorUtil.RelativeLuminance(bg);
                            Color textCol = lumBg > 0.58 ? Color.FromRgb(36, 38, 44) : Color.FromRgb(250, 248, 242);
                            return new SpinePalette
                            {
                                BgHex = ColorUtil.ToHex(bg),
                                AccentHex = ColorUtil.ToHex(accent),
                                TextHex = ColorUtil.ToHex(textCol)
                            };
                        }
                    }
                }
                catch
                {
                }
            }

            string[][] presets = new[]
            {
                new[] { "#304878", "#E6B655", "#FAF8F3" },
                new[] { "#B83B3B", "#F3D37A", "#FFFDF8" },
                new[] { "#1D6B4F", "#E8C568", "#F9FAF7" },
                new[] { "#F5F2EA", "#D85C4A", "#26282E" },
                new[] { "#4C3B6E", "#F0A8B8", "#FAF8FD" },
                new[] { "#2E5E73", "#E9A96B", "#F9FBFD" }
            };
            int hash = Math.Abs((titleSeed ?? "book").GetHashCode());
            string[] p = presets[hash % presets.Length];
            return new SpinePalette { BgHex = p[0], AccentHex = p[1], TextHex = p[2] };
        }
    }
}
