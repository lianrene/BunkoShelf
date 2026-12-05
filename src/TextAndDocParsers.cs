using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace BunkoShelf
{
    public static class TextAndDocParsers
    {
        private static readonly Regex ChapterHeadingRegex = new Regex(
            @"^(?:第[零一二三四五六七八九十百千万〇两兩0-9０-９]{1,9}[章话話节節卷部篇幕回集](?:[\s　:：·\-—\.、].*)?|"
            + @"(?:序章|序幕|序言|楔子|引子|前言|终章|終章|尾声|尾聲|后记|後記|番外|外传|外傳|间章|間章|幕间|幕間|断章|斷章|插话|插話|プロローグ|エピローグ|あとがき|インタールード)(?:[\s　:：·\-—\.、].*)?|"
            + @"(?:Chapter|CHAPTER|Part|PART|Volume|VOLUME|Prologue|PROLOGUE|Epilogue|EPILOGUE|Interlude|INTERLUDE|Act|ACT)\b.*)$",
            RegexOptions.Compiled);

        private static readonly Regex SeparatorRegex = new Regex(
            @"^[\s　]*(?:[\*\-=—─━~～◇◈◆✦★☆・·•●○■□]{3,}|(?:\*\s+){2,}\*|(?:\-\s+){2,}\-)[\s　]*$",
            RegexOptions.Compiled);

        private static readonly Regex NarouBarRubyRegex = new Regex(
            @"[｜|]([^｜|《》\r\n]{1,18})《([^《》\r\n]{1,24})》",
            RegexOptions.Compiled);

        private static readonly Regex NarouKanjiRubyRegex = new Regex(
            @"([\u4E00-\u9FFF々ヶ〆]{1,10})《([\u3040-\u30FF・ー]{1,20})》",
            RegexOptions.Compiled);

        private static readonly Regex FilenameAuthorBracketRegex = new Regex(
            @"^[\[【\(（]([^\]】\)）]{1,24})[\]】\)）]\s*(.+)$",
            RegexOptions.Compiled);

        private static readonly Regex FilenameBookTitleAuthorRegex = new Regex(
            @"《([^》]+)》.*?(?:作者|著)[：:\s]*(.+)$",
            RegexOptions.Compiled);

        #region Smart CJK Encoding Detection

        public static string DecodeTextSmart(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return string.Empty;

            // 1. BOM check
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

            // 2. Strict UTF-8 validation on sample (up to 64 KB, trimming partial trailing multibyte sequence)
            int sampleLen = Math.Min(bytes.Length, 65536);
            int safeUtf8Len = sampleLen;
            if (sampleLen < bytes.Length)
            {
                while (safeUtf8Len > 0 && (bytes[safeUtf8Len - 1] & 0xC0) == 0x80) safeUtf8Len--;
                if (safeUtf8Len > 0 && bytes[safeUtf8Len - 1] >= 0xC0) safeUtf8Len--;
            }

            if (safeUtf8Len > 0)
            {
                try
                {
                    UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
                    strictUtf8.GetString(bytes, 0, safeUtf8Len);
                    return Encoding.UTF8.GetString(bytes);
                }
                catch
                {
                }
            }

            // 3. Score CJK legacy encodings: GB18030 (54936) vs Shift-JIS (932) vs Big5 (950)
            int[] codePages = new[] { 54936, 932, 950 };
            Encoding bestEnc = null;
            double bestScore = double.MinValue;
            int probeLen = Math.Min(bytes.Length, 16384);

            foreach (int cp in codePages)
            {
                try
                {
                    Encoding enc = Encoding.GetEncoding(cp);
                    string decoded = enc.GetString(bytes, 0, probeLen);
                    double score = ScoreDecodedCjk(decoded, cp);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestEnc = enc;
                    }
                }
                catch
                {
                }
            }

            if (bestEnc != null) return bestEnc.GetString(bytes);
            return Encoding.UTF8.GetString(bytes);
        }

        private static double ScoreDecodedCjk(string s, int codePage)
        {
            if (string.IsNullOrEmpty(s)) return -1e9;
            double score = 0;
            const string scFreq = "的一是不了在人我有他这为之大来以个中上们到说国和地也子时道出而要于就下得可你年生自会那后能对着事其里所去行过家十用发天如然作方成者多日都三小军二无同么经法当起与好看学进种将还分此心前面又定见只主没公从";
            const string tcFreq = "的一是不了人我在有他這為之大來以個中上們到說國和地也子時道出而要於就下得可你年生自會那後能對著事其裡所去行過家十用發天如然作方成者多日都三小軍二無同麼經法當起與好看學進種將還分此心前面又定見只主沒公從";

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\uFFFD' || c == '?' || (c < 32 && c != '\r' && c != '\n' && c != '\t'))
                {
                    score -= 18.0;
                }
                else if (c >= 0x3040 && c <= 0x30FF)
                {
                    // Hiragana & Katakana strongly signal Japanese Shift-JIS
                    score += (codePage == 932) ? 6.0 : 1.0;
                }
                else if (c >= 0x4E00 && c <= 0x9FFF)
                {
                    score += 1.5;
                    if (codePage == 54936 && scFreq.IndexOf(c) >= 0) score += 3.2;
                    else if (codePage == 950 && tcFreq.IndexOf(c) >= 0) score += 3.2;
                }
                else if (c == '，' || c == '。' || c == '「' || c == '」' || c == '！' || c == '？' || c == '、')
                {
                    score += 3.0;
                }
                else if (c >= 0xE000 && c <= 0xF8FF)
                {
                    score -= 12.0;
                }
            }
            return score;
        }

        #endregion

        #region TXT Parser

        public static ParsedEpub ParseTxt(string path, bool metadataOnly)
        {
            byte[] raw = File.ReadAllBytes(path);
            string text = DecodeTextSmart(raw);
            return ParseTxtContent(path, text, "TXT", metadataOnly);
        }

        public static ParsedEpub ParseTxtContent(string path, string text, string formatName, bool metadataOnly)
        {
            ParsedEpub book = new ParsedEpub
            {
                FilePath = path,
                Format = formatName,
                Publisher = formatName + " 藏本"
            };
            ExtractFilenameHints(Path.GetFileNameWithoutExtension(path), book);

            string[] rawLines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            // Scan top lines for explicit metadata headers (书名 / 作者 / 简介)
            int bodyStartLine = 0;
            int headerLimit = Math.Min(rawLines.Length, 16);
            for (int i = 0; i < headerLimit; i++)
            {
                string ln = rawLines[i].Trim();
                if (string.IsNullOrEmpty(ln)) continue;
                if (ln.StartsWith("书名：") || ln.StartsWith("书名:") || ln.StartsWith("書名：") || ln.StartsWith("書名:"))
                {
                    string v = ln.Substring(3).Trim(' ', '《', '》', '「', '」');
                    if (!string.IsNullOrEmpty(v)) book.Title = v;
                    bodyStartLine = i + 1;
                }
                else if (ln.StartsWith("作者：") || ln.StartsWith("作者:") || ln.StartsWith("著者：") || ln.StartsWith("著者:"))
                {
                    string v = ln.Substring(3).Trim();
                    if (!string.IsNullOrEmpty(v)) book.Author = v;
                    bodyStartLine = i + 1;
                }
                else if (ln.StartsWith("出版社：") || ln.StartsWith("出版社:") || ln.StartsWith("文库：") || ln.StartsWith("文库:"))
                {
                    int colon = ln.IndexOfAny(new[] { '：', ':' });
                    string v = colon >= 0 ? ln.Substring(colon + 1).Trim() : string.Empty;
                    if (!string.IsNullOrEmpty(v)) book.Publisher = v;
                    bodyStartLine = i + 1;
                }
                else if (ln.StartsWith("简介：") || ln.StartsWith("简介:") || ln.StartsWith("内容简介：") || ln.StartsWith("内容简介:") || ln.StartsWith("簡介："))
                {
                    int colon = ln.IndexOfAny(new[] { '：', ':' });
                    string v = colon >= 0 ? ln.Substring(colon + 1).Trim() : string.Empty;
                    if (!string.IsNullOrEmpty(v)) book.Description = v;
                    bodyStartLine = i + 1;
                }
                else if (i >= 4)
                {
                    break;
                }
            }

            // Look for sidecar cover image next to the TXT file (e.g. book.jpg / cover.jpg)
            TryLoadSidecarCover(path, book);

            List<ChapterData> chapters = SplitLinesIntoChapters(rawLines, bodyStartLine);
            FinalizeChapters(book, chapters, metadataOnly);
            return book;
        }

        private static List<ChapterData> SplitLinesIntoChapters(string[] lines, int startLine)
        {
            List<ChapterData> chapters = new List<ChapterData>();
            ChapterData current = null;

            for (int i = startLine; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                if (SeparatorRegex.IsMatch(trimmed))
                {
                    EnsureChapter(ref current, chapters, "序");
                    current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Separator, Text = "✦  ✦  ✦" });
                    continue;
                }

                bool isHeading = trimmed.Length <= 42 && ChapterHeadingRegex.IsMatch(trimmed);
                if (isHeading)
                {
                    current = new ChapterData
                    {
                        Index = chapters.Count,
                        Title = trimmed
                    };
                    current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = trimmed, Level = 1 });
                    chapters.Add(current);
                    continue;
                }

                EnsureChapter(ref current, chapters, "正文");
                string para = ConvertNarouRuby(trimmed.TrimStart('\u3000', ' '));
                if (!string.IsNullOrEmpty(para))
                {
                    current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Paragraph, Text = para });
                }
            }

            // If there was only 1 giant chapter (> 14,000 chars), split cleanly into ~7,500-char sections
            if (chapters.Count == 1)
            {
                int totalLen = chapters[0].Blocks.Sum(b => (b.Text ?? string.Empty).Length);
                if (totalLen > 14000)
                {
                    List<ChapterData> chunked = new List<ChapterData>();
                    ChapterData sec = new ChapterData { Index = 0, Title = "第 1 节" };
                    int acc = 0;
                    foreach (ContentBlock b in chapters[0].Blocks)
                    {
                        if (acc >= 7500 && b.Type == ContentBlockType.Paragraph)
                        {
                            chunked.Add(sec);
                            sec = new ChapterData
                            {
                                Index = chunked.Count,
                                Title = string.Format("第 {0} 节", chunked.Count + 1)
                            };
                            acc = 0;
                        }
                        sec.Blocks.Add(b);
                        acc += (b.Text ?? string.Empty).Length;
                    }
                    if (sec.Blocks.Count > 0) chunked.Add(sec);
                    chapters = chunked;
                }
            }

            return chapters;
        }

        public static string ConvertNarouRuby(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('《') < 0) return s;
            string r = NarouBarRubyRegex.Replace(s, delegate(Match m)
            {
                return RubyText.Build(m.Groups[1].Value, m.Groups[2].Value);
            });
            r = NarouKanjiRubyRegex.Replace(r, delegate(Match m)
            {
                return RubyText.Build(m.Groups[1].Value, m.Groups[2].Value);
            });
            return r;
        }

        #endregion

        #region Markdown Parser (.md / .markdown)

        public static ParsedEpub ParseMarkdown(string path, bool metadataOnly)
        {
            byte[] raw = File.ReadAllBytes(path);
            string text = DecodeTextSmart(raw);
            string baseDir = Path.GetDirectoryName(path) ?? string.Empty;

            ParsedEpub book = new ParsedEpub
            {
                FilePath = path,
                Format = "MD",
                Publisher = "Markdown 藏本"
            };
            ExtractFilenameHints(Path.GetFileNameWithoutExtension(path), book);

            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int startIdx = 0;

            // Optional YAML frontmatter
            if (lines.Length > 2 && lines[0].Trim() == "---")
            {
                for (int i = 1; i < Math.Min(lines.Length, 40); i++)
                {
                    string ln = lines[i].Trim();
                    if (ln == "---" || ln == "...")
                    {
                        startIdx = i + 1;
                        break;
                    }
                    int colon = ln.IndexOf(':');
                    if (colon > 0)
                    {
                        string k = ln.Substring(0, colon).Trim().ToLowerInvariant();
                        string v = ln.Substring(colon + 1).Trim().Trim('"', '\'');
                        if (k == "title" && !string.IsNullOrEmpty(v)) book.Title = v;
                        else if ((k == "author" || k == "creator") && !string.IsNullOrEmpty(v)) book.Author = v;
                        else if (k == "publisher" && !string.IsNullOrEmpty(v)) book.Publisher = v;
                        else if ((k == "description" || k == "summary") && !string.IsNullOrEmpty(v)) book.Description = v;
                        else if (k == "cover" && !string.IsNullOrEmpty(v))
                        {
                            TryLoadLocalImageAsCover(baseDir, v, book);
                        }
                    }
                }
            }

            List<ChapterData> chapters = new List<ChapterData>();
            ChapterData current = null;
            Regex mdImgRegex = new Regex(@"!\[[^\]]*\]\(([^)\s]+)(?:\s+""[^""]*"")?\)", RegexOptions.Compiled);
            Regex mdLinkRegex = new Regex(@"\[([^\]]+)\]\([^)]+\)", RegexOptions.Compiled);
            Regex mdInlineRegex = new Regex(@"(\*\*|__|~~|`|\*|_)", RegexOptions.Compiled);
            bool inCodeFence = false;
            int imgIdx = 0;

            for (int i = startIdx; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.StartsWith("```"))
                {
                    inCodeFence = !inCodeFence;
                    continue;
                }
                if (string.IsNullOrEmpty(trimmed)) continue;

                if (!inCodeFence && SeparatorRegex.IsMatch(trimmed))
                {
                    EnsureChapter(ref current, chapters, "正文");
                    current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Separator, Text = "✦  ✦  ✦" });
                    continue;
                }

                if (!inCodeFence && trimmed.StartsWith("#"))
                {
                    int hashes = 0;
                    while (hashes < trimmed.Length && trimmed[hashes] == '#') hashes++;
                    string hText = trimmed.Substring(hashes).Trim().TrimEnd('#').Trim();
                    if (!string.IsNullOrEmpty(hText))
                    {
                        if (hashes <= 2)
                        {
                            current = new ChapterData { Index = chapters.Count, Title = hText };
                            current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = hText, Level = hashes });
                            chapters.Add(current);
                        }
                        else
                        {
                            EnsureChapter(ref current, chapters, hText);
                            current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = hText, Level = hashes });
                        }
                        continue;
                    }
                }

                // Images
                Match imgMatch = mdImgRegex.Match(trimmed);
                if (!inCodeFence && imgMatch.Success)
                {
                    string imgTarget = Uri.UnescapeDataString(imgMatch.Groups[1].Value.Trim('<', '>'));
                    string fullImg = ResolveLocalFile(baseDir, imgTarget);
                    if (!string.IsNullOrEmpty(fullImg) && File.Exists(fullImg))
                    {
                        string key = string.Format("md_img_{0}", ++imgIdx);
                        byte[] imgBytes = File.ReadAllBytes(fullImg);
                        if (book.CoverBytes == null && imgBytes.Length > 2000)
                        {
                            book.CoverBytes = imgBytes;
                            book.CoverMediaType = GuessImageMime(fullImg);
                        }
                        if (!metadataOnly) book.Images[key] = imgBytes;
                        EnsureChapter(ref current, chapters, "正文");
                        current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Illustration, ImageKey = key });
                        continue;
                    }
                }

                string clean = trimmed;
                if (clean.StartsWith(">")) clean = clean.TrimStart('>', ' ');
                clean = mdLinkRegex.Replace(clean, "$1");
                clean = mdInlineRegex.Replace(clean, string.Empty);
                clean = ConvertNarouRuby(clean.TrimStart('\u3000', ' '));
                if (!string.IsNullOrEmpty(clean))
                {
                    EnsureChapter(ref current, chapters, "正文");
                    current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Paragraph, Text = clean });
                }
            }

            if (book.CoverBytes == null) TryLoadSidecarCover(path, book);
            FinalizeChapters(book, chapters, metadataOnly);
            return book;
        }

        #endregion

        #region Standalone HTML / HTM / XHTML Parser

        public static ParsedEpub ParseHtmlFile(string path, bool metadataOnly)
        {
            byte[] raw = File.ReadAllBytes(path);
            string html = DecodeTextSmart(raw);
            string baseDir = Path.GetDirectoryName(path) ?? string.Empty;

            ParsedEpub book = new ParsedEpub
            {
                FilePath = path,
                Format = "HTML",
                Publisher = "网页文库"
            };
            ExtractFilenameHints(Path.GetFileNameWithoutExtension(path), book);

            // Extract <title>, <meta name="author|description">
            Match titleM = Regex.Match(html, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (titleM.Success)
            {
                string t = CleanInlineText(WebUtility.HtmlDecode(Regex.Replace(titleM.Groups[1].Value, "<[^>]+>", "")));
                if (!string.IsNullOrEmpty(t)) book.Title = t;
            }
            Match authorM = Regex.Match(html, @"<meta[^>]+name\s*=\s*[""']author[""'][^>]+content\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
            if (authorM.Success && !string.IsNullOrWhiteSpace(authorM.Groups[1].Value))
            {
                book.Author = CleanInlineText(WebUtility.HtmlDecode(authorM.Groups[1].Value));
            }
            Match descM = Regex.Match(html, @"<meta[^>]+name\s*=\s*[""']description[""'][^>]+content\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
            if (descM.Success && !string.IsNullOrWhiteSpace(descM.Groups[1].Value))
            {
                book.Description = CleanInlineText(WebUtility.HtmlDecode(descM.Groups[1].Value));
            }

            List<ChapterData> chapters = ParseHtmlToChapters(html, baseDir, null, book, metadataOnly);
            if (book.CoverBytes == null) TryLoadSidecarCover(path, book);
            FinalizeChapters(book, chapters, metadataOnly);
            return book;
        }

        /// <summary>
        /// Shared HTML-to-Chapters converter used by standalone HTML, MOBI/AZW3 decoded HTML, and ZIP HTML bundles.
        /// Supports embedded base64 data URIs, local relative files, and custom image resolvers (like MOBI recindex).
        /// </summary>
        public static List<ChapterData> ParseHtmlToChapters(
            string html,
            string localBaseDir,
            Func<string, byte[]> customImageResolver,
            ParsedEpub book,
            bool metadataOnly)
        {
            List<ChapterData> chapters = new List<ChapterData>();
            ChapterData current = null;

            string body = html ?? string.Empty;
            Match bodyM = Regex.Match(body, @"<body[^>]*>(.*?)</body>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (bodyM.Success) body = bodyM.Groups[1].Value;

            // Remove scripts, styles, comments
            body = Regex.Replace(body, @"<!--.*?-->", "", RegexOptions.Singleline);
            body = Regex.Replace(body, @"<(script|style|noscript|nav)[^>]*>.*?</\1>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);

            // Convert <ruby>base<rt>ruby</rt></ruby> into RubyText markers before stripping inline tags!
            body = Regex.Replace(body, @"<ruby[^>]*>(.*?)</ruby>", delegate(Match m)
            {
                string inner = m.Groups[1].Value;
                inner = Regex.Replace(inner, @"<rp[^>]*>.*?</rp>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                Match rtM = Regex.Match(inner, @"<rt[^>]*>(.*?)</rt>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                string rt = rtM.Success ? Regex.Replace(rtM.Groups[1].Value, "<[^>]+>", "").Trim() : string.Empty;
                string rb = Regex.Replace(Regex.Replace(inner, @"<rt[^>]*>.*?</rt>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline), "<[^>]+>", "").Trim();
                return RubyText.Build(WebUtility.HtmlDecode(rb), WebUtility.HtmlDecode(rt));
            }, RegexOptions.IgnoreCase | RegexOptions.Singleline);

            // Tokenize structural elements: pagebreaks, headings, hr, images, paragraphs/divs/br
            Regex tokenRx = new Regex(
                @"<mbp:pagebreak[^>]*/?>|"
                + @"<(h[1-4])[^>]*>(.*?)</\1>|"
                + @"<hr[^>]*/?>|"
                + @"<img[^>]+>|"
                + @"<image[^>]+>|"
                + @"<(?:p|div|blockquote|li)[^>]*>(.*?)</(?:p|div|blockquote|li)>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);

            int imgCounter = book.Images.Count;
            MatchCollection matches = tokenRx.Matches(body);

            foreach (Match m in matches)
            {
                string rawTag = m.Value;
                if (rawTag.StartsWith("<mbp:pagebreak", StringComparison.OrdinalIgnoreCase))
                {
                    if (current != null && current.Blocks.Count > 0)
                    {
                        current = null;
                    }
                    continue;
                }

                if (rawTag.StartsWith("<hr", StringComparison.OrdinalIgnoreCase))
                {
                    EnsureChapter(ref current, chapters, "正文");
                    current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Separator, Text = "✦  ✦  ✦" });
                    continue;
                }

                if (m.Groups[1].Success)
                {
                    string hTag = m.Groups[1].Value.ToLowerInvariant();
                    string hTxt = CleanInlineText(WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ")));
                    if (!string.IsNullOrEmpty(hTxt))
                    {
                        int lvl = hTag[1] - '0';
                        if (lvl <= 2 || current == null)
                        {
                            current = new ChapterData { Index = chapters.Count, Title = hTxt };
                            chapters.Add(current);
                        }
                        current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = hTxt, Level = lvl });
                    }
                    continue;
                }

                if (rawTag.StartsWith("<img", StringComparison.OrdinalIgnoreCase) || rawTag.StartsWith("<image", StringComparison.OrdinalIgnoreCase))
                {
                    TryResolveHtmlImageTag(rawTag, localBaseDir, customImageResolver, book, metadataOnly, ref imgCounter, ref current, chapters);
                    continue;
                }

                if (m.Groups[3].Success)
                {
                    string inner = m.Groups[3].Value;
                    // Check for embedded images inside <p> / <div>
                    foreach (Match im in Regex.Matches(inner, @"<(?:img|image)[^>]+>", RegexOptions.IgnoreCase))
                    {
                        TryResolveHtmlImageTag(im.Value, localBaseDir, customImageResolver, book, metadataOnly, ref imgCounter, ref current, chapters);
                    }

                    // Split on <br> inside block
                    string[] subLines = Regex.Split(inner, @"<br\s*/?>", RegexOptions.IgnoreCase);
                    foreach (string sub in subLines)
                    {
                        string plain = CleanInlineText(WebUtility.HtmlDecode(Regex.Replace(sub, "<[^>]+>", "")));
                        plain = ConvertNarouRuby(plain.TrimStart('\u3000', ' '));
                        if (string.IsNullOrEmpty(plain)) continue;

                        if (SeparatorRegex.IsMatch(plain))
                        {
                            EnsureChapter(ref current, chapters, "正文");
                            current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Separator, Text = "✦  ✦  ✦" });
                        }
                        else if (plain.Length <= 42 && ChapterHeadingRegex.IsMatch(plain))
                        {
                            current = new ChapterData { Index = chapters.Count, Title = plain };
                            current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = plain, Level = 2 });
                            chapters.Add(current);
                        }
                        else
                        {
                            EnsureChapter(ref current, chapters, "正文");
                            current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Paragraph, Text = plain });
                        }
                    }
                }
            }

            // Fallback if body had bare text with <br> and no <p>/<div>
            if (chapters.Count == 0)
            {
                string bare = Regex.Replace(body, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
                bare = WebUtility.HtmlDecode(Regex.Replace(bare, "<[^>]+>", ""));
                chapters = SplitLinesIntoChapters(bare.Split('\n'), 0);
            }

            // Chunk single massive chapter if needed
            if (chapters.Count == 1)
            {
                int totalLen = chapters[0].Blocks.Sum(b => (b.Text ?? string.Empty).Length);
                if (totalLen > 16000)
                {
                    List<ChapterData> chunked = new List<ChapterData>();
                    ChapterData sec = new ChapterData { Index = 0, Title = chapters[0].Title ?? "第 1 节" };
                    int acc = 0;
                    foreach (ContentBlock b in chapters[0].Blocks)
                    {
                        if (acc >= 8000 && b.Type == ContentBlockType.Paragraph)
                        {
                            chunked.Add(sec);
                            sec = new ChapterData { Index = chunked.Count, Title = string.Format("第 {0} 节", chunked.Count + 1) };
                            acc = 0;
                        }
                        sec.Blocks.Add(b);
                        acc += (b.Text ?? string.Empty).Length;
                    }
                    if (sec.Blocks.Count > 0) chunked.Add(sec);
                    chapters = chunked;
                }
            }

            return chapters;
        }

        private static void TryResolveHtmlImageTag(
            string imgTag,
            string localBaseDir,
            Func<string, byte[]> customResolver,
            ParsedEpub book,
            bool metadataOnly,
            ref int imgCounter,
            ref ChapterData current,
            List<ChapterData> chapters)
        {
            string src = null;
            Match mRec = Regex.Match(imgTag, @"recindex\s*=\s*[""']?(\d+)[""']?", RegexOptions.IgnoreCase);
            if (mRec.Success)
            {
                src = "recindex:" + mRec.Groups[1].Value;
            }
            else
            {
                Match mSrc = Regex.Match(imgTag, @"(?:src|href)\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                if (mSrc.Success) src = mSrc.Groups[1].Value;
            }
            if (string.IsNullOrEmpty(src)) return;

            byte[] imgBytes = null;
            if (src.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                int comma = src.IndexOf(',');
                if (comma > 0)
                {
                    try { imgBytes = Convert.FromBase64String(src.Substring(comma + 1)); } catch { }
                }
            }
            else if (customResolver != null)
            {
                imgBytes = customResolver(src);
            }
            else if (!string.IsNullOrEmpty(localBaseDir))
            {
                string full = ResolveLocalFile(localBaseDir, Uri.UnescapeDataString(src));
                if (!string.IsNullOrEmpty(full) && File.Exists(full))
                {
                    try { imgBytes = File.ReadAllBytes(full); } catch { }
                }
            }

            if (imgBytes == null || imgBytes.Length < 128) return;

            if (book.CoverBytes == null && imgBytes.Length > 2000)
            {
                book.CoverBytes = imgBytes;
                book.CoverMediaType = GuessImageMimeFromBytes(imgBytes);
            }

            string key = string.Format("html_img_{0}", ++imgCounter);
            if (!metadataOnly) book.Images[key] = imgBytes;
            EnsureChapter(ref current, chapters, "插画");
            current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Illustration, ImageKey = key });
        }

        #endregion

        #region DOCX Parser (Native OpenXML ZIP)

        public static ParsedEpub ParseDocx(string path, bool metadataOnly)
        {
            ParsedEpub book = new ParsedEpub
            {
                FilePath = path,
                Format = "DOCX",
                Publisher = "Word 藏本"
            };
            ExtractFilenameHints(Path.GetFileNameWithoutExtension(path), book);

            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                Dictionary<string, ZipArchiveEntry> entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    entries[e.FullName.Replace('\\', '/')] = e;
                }

                // 1. Metadata from docProps/core.xml
                ZipArchiveEntry coreEntry;
                if (entries.TryGetValue("docProps/core.xml", out coreEntry))
                {
                    XDocument coreDoc = LoadXmlEntry(coreEntry);
                    if (coreDoc != null && coreDoc.Root != null)
                    {
                        foreach (XElement el in coreDoc.Root.Elements())
                        {
                            string loc = el.Name.LocalName.ToLowerInvariant();
                            string val = CleanInlineText(el.Value);
                            if (string.IsNullOrEmpty(val)) continue;
                            if (loc == "title") book.Title = val;
                            else if (loc == "creator") book.Author = val;
                            else if (loc == "description" || loc == "subject") book.Description = val;
                        }
                    }
                }

                // 2. Relationships word/_rels/document.xml.rels (rId -> word/media/...)
                Dictionary<string, string> relMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                ZipArchiveEntry relEntry;
                if (entries.TryGetValue("word/_rels/document.xml.rels", out relEntry))
                {
                    XDocument relDoc = LoadXmlEntry(relEntry);
                    if (relDoc != null && relDoc.Root != null)
                    {
                        foreach (XElement rel in relDoc.Root.Elements())
                        {
                            string id = GetAttr(rel, "Id");
                            string target = GetAttr(rel, "Target").Replace('\\', '/');
                            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(target))
                            {
                                string full = target.StartsWith("word/", StringComparison.OrdinalIgnoreCase)
                                    ? target
                                    : ("word/" + target.TrimStart('/'));
                                relMap[id] = full;
                            }
                        }
                    }
                }

                // 3. Body paragraphs & illustrations from word/document.xml
                ZipArchiveEntry docEntry;
                if (!entries.TryGetValue("word/document.xml", out docEntry))
                {
                    throw new InvalidDataException("无效的 DOCX 文件：缺少 word/document.xml。");
                }
                XDocument docXml = LoadXmlEntry(docEntry);
                if (docXml == null || docXml.Root == null)
                {
                    throw new InvalidDataException("无法解析 DOCX 文档内容。");
                }

                XElement body = docXml.Descendants().FirstOrDefault(e => e.Name.LocalName == "body");
                if (body == null) body = docXml.Root;

                List<ChapterData> chapters = new List<ChapterData>();
                ChapterData current = null;

                foreach (XElement p in body.Descendants().Where(e => e.Name.LocalName == "p"))
                {
                    // Detect Word heading style
                    bool isWordHeading = false;
                    int headingLevel = 1;
                    XElement pStyle = p.Descendants().FirstOrDefault(e => e.Name.LocalName == "pStyle");
                    if (pStyle != null)
                    {
                        string sv = GetAttr(pStyle, "val");
                        if (!string.IsNullOrEmpty(sv))
                        {
                            string sl = sv.ToLowerInvariant();
                            if (sl.StartsWith("heading") || sl == "title" || sl == "1" || sl == "2" || sl.Contains("标题"))
                            {
                                isWordHeading = true;
                                if (sl.EndsWith("2") || sl.EndsWith("3")) headingLevel = 2;
                            }
                        }
                    }

                    // Check embedded drawings / pictures inside paragraph
                    foreach (XElement blip in p.Descendants().Where(e => e.Name.LocalName == "blip" || e.Name.LocalName == "imagedata"))
                    {
                        string rId = GetAttr(blip, "embed");
                        if (string.IsNullOrEmpty(rId)) rId = GetAttr(blip, "id");
                        string imgEntryPath;
                        ZipArchiveEntry imgZip;
                        if (!string.IsNullOrEmpty(rId) && relMap.TryGetValue(rId, out imgEntryPath) && entries.TryGetValue(imgEntryPath, out imgZip))
                        {
                            if (book.CoverBytes == null)
                            {
                                byte[] b = ReadZipBytes(imgZip);
                                if (b != null && b.Length > 2000)
                                {
                                    book.CoverBytes = b;
                                    book.CoverMediaType = GuessImageMimeFromBytes(b);
                                }
                            }
                            EnsureChapter(ref current, chapters, "插画");
                            current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Illustration, ImageKey = imgEntryPath });
                        }
                    }

                    // Extract visible paragraph text (including Word <w:ruby> phonetic guides!)
                    string pText = ExtractDocxParagraphText(p);
                    if (string.IsNullOrEmpty(pText)) continue;

                    if (SeparatorRegex.IsMatch(pText))
                    {
                        EnsureChapter(ref current, chapters, "正文");
                        current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Separator, Text = "✦  ✦  ✦" });
                        continue;
                    }

                    if (isWordHeading || (pText.Length <= 42 && ChapterHeadingRegex.IsMatch(pText)))
                    {
                        current = new ChapterData { Index = chapters.Count, Title = pText };
                        current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = pText, Level = headingLevel });
                        chapters.Add(current);
                    }
                    else
                    {
                        EnsureChapter(ref current, chapters, "正文");
                        current.Blocks.Add(new ContentBlock { Type = ContentBlockType.Paragraph, Text = ConvertNarouRuby(pText) });
                    }
                }

                // Lazy image loader directly from DOCX zip archive!
                if (!metadataOnly)
                {
                    string docxPath = path;
                    book.RawImageLoader = delegate(string key)
                    {
                        return EpubParser.ReadEntryBytesFromFile(docxPath, key);
                    };
                }

                if (book.CoverBytes == null) TryLoadSidecarCover(path, book);
                FinalizeChapters(book, chapters, metadataOnly);
            }

            return book;
        }

        private static string ExtractDocxParagraphText(XElement p)
        {
            StringBuilder sb = new StringBuilder();
            AppendDocxInline(p, sb);
            return CleanInlineText(sb.ToString()).TrimStart('\u3000', ' ');
        }

        private static void AppendDocxInline(XElement container, StringBuilder sb)
        {
            foreach (XElement child in container.Elements())
            {
                string loc = child.Name.LocalName;
                if (loc == "r")
                {
                    foreach (XElement rc in child.Elements())
                    {
                        string rloc = rc.Name.LocalName;
                        if (rloc == "t") sb.Append(rc.Value);
                        else if (rloc == "tab") sb.Append(' ');
                        else if (rloc == "br") sb.Append('\n');
                        else if (rloc == "ruby") AppendDocxRuby(rc, sb);
                    }
                }
                else if (loc == "ruby")
                {
                    AppendDocxRuby(child, sb);
                }
                else if (loc == "hyperlink" || loc == "ins" || loc == "smartTag" || loc == "sdt" || loc == "sdtContent")
                {
                    AppendDocxInline(child, sb);
                }
            }
        }

        private static void AppendDocxRuby(XElement rubyEl, StringBuilder sb)
        {
            XElement rtEl = rubyEl.Elements().FirstOrDefault(e => e.Name.LocalName == "rt");
            XElement rbEl = rubyEl.Elements().FirstOrDefault(e => e.Name.LocalName == "rubyBase");
            string rb = rbEl != null ? rbEl.Value : string.Empty;
            string rt = rtEl != null ? rtEl.Value : string.Empty;
            sb.Append(RubyText.Build(rb, rt));
        }

        #endregion

        #region FictionBook 2 Parser (.fb2)

        public static ParsedEpub ParseFb2(string path, bool metadataOnly)
        {
            byte[] raw = File.ReadAllBytes(path);
            return ParseFb2Bytes(path, raw, metadataOnly);
        }

        public static ParsedEpub ParseFb2Bytes(string path, byte[] rawBytes, bool metadataOnly)
        {
            ParsedEpub book = new ParsedEpub
            {
                FilePath = path,
                Format = "FB2",
                Publisher = "FictionBook"
            };
            ExtractFilenameHints(Path.GetFileNameWithoutExtension(path), book);

            string xmlStr = DecodeTextSmart(rawBytes);
            XDocument doc;
            try
            {
                XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
                using (StringReader sr = new StringReader(xmlStr.TrimStart('\uFEFF')))
                using (XmlReader xr = XmlReader.Create(sr, settings))
                {
                    doc = XDocument.Load(xr);
                }
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("无法解析 FB2 文件：" + ex.Message, ex);
            }

            // 1. Binaries (base64 cover & illustrations)
            Dictionary<string, byte[]> binaries = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (XElement bin in doc.Descendants().Where(e => e.Name.LocalName.Equals("binary", StringComparison.OrdinalIgnoreCase)))
            {
                string id = GetAttr(bin, "id");
                if (string.IsNullOrEmpty(id)) continue;
                try
                {
                    byte[] data = Convert.FromBase64String((bin.Value ?? string.Empty).Trim());
                    if (data.Length > 64) binaries[id] = data;
                }
                catch
                {
                }
            }

            // 2. Metadata (<title-info>)
            string coverId = null;
            XElement titleInfo = doc.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals("title-info", StringComparison.OrdinalIgnoreCase));
            if (titleInfo != null)
            {
                XElement bt = titleInfo.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("book-title", StringComparison.OrdinalIgnoreCase));
                if (bt != null && !string.IsNullOrWhiteSpace(bt.Value)) book.Title = CleanInlineText(bt.Value);

                XElement auth = titleInfo.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("author", StringComparison.OrdinalIgnoreCase));
                if (auth != null)
                {
                    string fn = GetChildVal(auth, "first-name");
                    string ln = GetChildVal(auth, "last-name");
                    string nn = GetChildVal(auth, "nickname");
                    string combined = !string.IsNullOrEmpty(fn) || !string.IsNullOrEmpty(ln) ? (fn + " " + ln).Trim() : nn;
                    if (!string.IsNullOrEmpty(combined)) book.Author = combined;
                }

                XElement ann = titleInfo.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("annotation", StringComparison.OrdinalIgnoreCase));
                if (ann != null && !string.IsNullOrWhiteSpace(ann.Value)) book.Description = CleanInlineText(ann.Value);

                XElement cov = titleInfo.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("coverpage", StringComparison.OrdinalIgnoreCase));
                if (cov != null)
                {
                    XElement img = cov.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals("image", StringComparison.OrdinalIgnoreCase));
                    if (img != null) coverId = GetAttr(img, "href").TrimStart('#');
                }
            }

            byte[] covBytes;
            if (!string.IsNullOrEmpty(coverId) && binaries.TryGetValue(coverId, out covBytes))
            {
                book.CoverBytes = covBytes;
                book.CoverMediaType = GuessImageMimeFromBytes(covBytes);
            }
            else if (binaries.Count > 0)
            {
                byte[] firstBin = binaries.Values.First();
                book.CoverBytes = firstBin;
                book.CoverMediaType = GuessImageMimeFromBytes(firstBin);
            }

            if (!metadataOnly)
            {
                foreach (KeyValuePair<string, byte[]> kv in binaries) book.Images[kv.Key] = kv.Value;
            }

            // 3. Body sections -> Chapters
            List<ChapterData> chapters = new List<ChapterData>();
            XElement body = doc.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals("body", StringComparison.OrdinalIgnoreCase));
            if (body != null)
            {
                foreach (XElement sec in body.Elements().Where(e => e.Name.LocalName.Equals("section", StringComparison.OrdinalIgnoreCase)))
                {
                    ExtractFb2Section(sec, binaries, chapters);
                }
            }

            FinalizeChapters(book, chapters, metadataOnly);
            return book;
        }

        private static void ExtractFb2Section(XElement sec, Dictionary<string, byte[]> binaries, List<ChapterData> chapters)
        {
            XElement titleEl = sec.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("title", StringComparison.OrdinalIgnoreCase));
            string title = titleEl != null ? CleanInlineText(titleEl.Value) : string.Format("第 {0} 章", chapters.Count + 1);

            ChapterData ch = new ChapterData { Index = chapters.Count, Title = title };
            if (!string.IsNullOrEmpty(title))
            {
                ch.Blocks.Add(new ContentBlock { Type = ContentBlockType.Heading, Text = title, Level = 1 });
            }

            foreach (XElement el in sec.Elements())
            {
                string loc = el.Name.LocalName.ToLowerInvariant();
                if (loc == "title") continue;
                if (loc == "section")
                {
                    if (ch.Blocks.Count > 1) { chapters.Add(ch); ch = new ChapterData { Index = chapters.Count, Title = title }; }
                    ExtractFb2Section(el, binaries, chapters);
                }
                else if (loc == "empty-line")
                {
                    ch.Blocks.Add(new ContentBlock { Type = ContentBlockType.Separator, Text = "✦  ✦  ✦" });
                }
                else if (loc == "image")
                {
                    string href = GetAttr(el, "href").TrimStart('#');
                    if (!string.IsNullOrEmpty(href) && binaries.ContainsKey(href))
                    {
                        ch.Blocks.Add(new ContentBlock { Type = ContentBlockType.Illustration, ImageKey = href });
                    }
                }
                else if (loc == "p" || loc == "subtitle" || loc == "cite" || loc == "epigraph")
                {
                    string txt = CleanInlineText(el.Value).TrimStart('\u3000', ' ');
                    if (!string.IsNullOrEmpty(txt))
                    {
                        ch.Blocks.Add(new ContentBlock
                        {
                            Type = loc == "subtitle" ? ContentBlockType.Heading : ContentBlockType.Paragraph,
                            Text = txt,
                            Level = 2
                        });
                    }
                }
            }

            if (ch.Blocks.Count > 0)
            {
                ch.Index = chapters.Count;
                chapters.Add(ch);
            }
        }

        #endregion

        #region Shared Helpers

        public static void ExtractFilenameHints(string fileNameNoExt, ParsedEpub book)
        {
            if (string.IsNullOrWhiteSpace(fileNameNoExt)) return;
            string s = fileNameNoExt.Trim();

            Match m1 = FilenameBookTitleAuthorRegex.Match(s);
            if (m1.Success)
            {
                book.Title = m1.Groups[1].Value.Trim();
                book.Author = m1.Groups[2].Value.Trim();
                return;
            }

            Match m2 = FilenameAuthorBracketRegex.Match(s);
            if (m2.Success)
            {
                book.Author = m2.Groups[1].Value.Trim();
                book.Title = m2.Groups[2].Value.Trim(' ', '-', '_', '《', '》');
                return;
            }

            int dashIdx = s.LastIndexOf(" - ", StringComparison.Ordinal);
            if (dashIdx > 1 && dashIdx < s.Length - 3)
            {
                book.Title = s.Substring(0, dashIdx).Trim(' ', '《', '》');
                book.Author = s.Substring(dashIdx + 3).Trim();
                return;
            }

            book.Title = s.Trim(' ', '《', '》');
        }

        public static void FinalizeChapters(ParsedEpub book, List<ChapterData> chapters, bool metadataOnly)
        {
            int totalCjk = 0;
            int totalWords = 0;
            int totalImages = 0;

            for (int i = 0; i < chapters.Count; i++)
            {
                ChapterData ch = chapters[i];
                ch.Index = i;
                if (string.IsNullOrEmpty(ch.Title)) ch.Title = string.Format("第 {0} 节", i + 1);

                int chChars = 0;
                int chImgs = 0;
                foreach (ContentBlock b in ch.Blocks)
                {
                    if (b.Type == ContentBlockType.Illustration)
                    {
                        chImgs++;
                        totalImages++;
                    }
                    else if (!string.IsNullOrEmpty(b.Text))
                    {
                        string plain = RubyText.Strip(b.Text);
                        int cjk, words;
                        CountStats(plain, out cjk, out words);
                        totalCjk += cjk;
                        totalWords += words;
                        chChars += plain.Length;
                    }
                }
                ch.CharCount = chChars;
                ch.ImageCount = chImgs;
                if (metadataOnly)
                {
                    ch.Blocks = new List<ContentBlock>();
                }
                book.Chapters.Add(ch);
            }

            book.TotalChars = totalCjk + totalWords * 5;
            book.TotalWords = totalWords;
            book.TotalIllustrations = totalImages;

            double textPages = (totalCjk / 450.0) + (totalWords / 250.0);
            double structuralPages = totalImages * 1.0 + book.Chapters.Count * 0.45 + 6.0;
            book.EstimatedPages = Math.Max(24, (int)Math.Round(textPages + structuralPages));

            if (string.IsNullOrEmpty(book.Description) && chapters.Count > 0 && !metadataOnly)
            {
                ContentBlock firstPara = chapters[0].Blocks.FirstOrDefault(b => b.Type == ContentBlockType.Paragraph && !string.IsNullOrWhiteSpace(b.Text));
                if (firstPara != null)
                {
                    string p = RubyText.Strip(firstPara.Text);
                    book.Description = p.Length > 110 ? p.Substring(0, 108) + "…" : p;
                }
            }
        }

        private static void EnsureChapter(ref ChapterData current, List<ChapterData> chapters, string fallbackTitle)
        {
            if (current != null) return;
            current = new ChapterData { Index = chapters.Count, Title = fallbackTitle };
            chapters.Add(current);
        }

        private static void TryLoadSidecarCover(string bookPath, ParsedEpub book)
        {
            if (book.CoverBytes != null || string.IsNullOrEmpty(bookPath)) return;
            string dir = Path.GetDirectoryName(bookPath);
            string stem = Path.GetFileNameWithoutExtension(bookPath);
            if (string.IsNullOrEmpty(dir)) return;

            string[] candidates = new[]
            {
                Path.Combine(dir, stem + ".jpg"),
                Path.Combine(dir, stem + ".png"),
                Path.Combine(dir, stem + ".jpeg"),
                Path.Combine(dir, stem + ".cover.jpg"),
                Path.Combine(dir, stem + ".cover.png")
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c))
                {
                    try
                    {
                        byte[] b = File.ReadAllBytes(c);
                        if (b.Length > 1000)
                        {
                            book.CoverBytes = b;
                            book.CoverMediaType = GuessImageMime(c);
                            return;
                        }
                    }
                    catch { }
                }
            }
        }

        private static void TryLoadLocalImageAsCover(string baseDir, string rel, ParsedEpub book)
        {
            string full = ResolveLocalFile(baseDir, rel);
            if (!string.IsNullOrEmpty(full) && File.Exists(full))
            {
                try
                {
                    byte[] b = File.ReadAllBytes(full);
                    if (b.Length > 1000)
                    {
                        book.CoverBytes = b;
                        book.CoverMediaType = GuessImageMime(full);
                    }
                }
                catch { }
            }
        }

        private static string ResolveLocalFile(string baseDir, string rel)
        {
            if (string.IsNullOrWhiteSpace(rel)) return null;
            if (rel.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            try
            {
                if (Path.IsPathRooted(rel)) return rel;
                return Path.GetFullPath(Path.Combine(baseDir, rel.Replace('/', '\\')));
            }
            catch
            {
                return null;
            }
        }

        private static XDocument LoadXmlEntry(ZipArchiveEntry entry)
        {
            try
            {
                using (Stream s = entry.Open())
                {
                    XmlReaderSettings st = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
                    using (XmlReader xr = XmlReader.Create(s, st))
                    {
                        return XDocument.Load(xr);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static byte[] ReadZipBytes(ZipArchiveEntry entry)
        {
            using (Stream s = entry.Open())
            using (MemoryStream ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static string GetAttr(XElement el, string localName)
        {
            foreach (XAttribute a in el.Attributes())
            {
                if (a.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase)) return a.Value;
            }
            return string.Empty;
        }

        private static string GetChildVal(XElement el, string localName)
        {
            XElement c = el.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase));
            return c != null ? CleanInlineText(c.Value) : string.Empty;
        }

        private static string CleanInlineText(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return Regex.Replace(s.Replace("\u00A0", " "), @"[ \t\r\n]+", " ").Trim();
        }

        private static void CountStats(string text, out int cjkChars, out int latinWords)
        {
            cjkChars = 0;
            latinWords = 0;
            bool inWord = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if ((ch >= 0x4E00 && ch <= 0x9FFF) || (ch >= 0x3040 && ch <= 0x30FF)
                    || (ch >= 0x3400 && ch <= 0x4DBF) || (ch >= 0xFF00 && ch <= 0xFFEF)
                    || (ch >= 0x3000 && ch <= 0x303F))
                {
                    cjkChars++;
                    if (inWord) { latinWords++; inWord = false; }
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

        public static string GuessImageMime(string path)
        {
            string ext = Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
            if (ext == ".png") return "image/png";
            if (ext == ".gif") return "image/gif";
            if (ext == ".webp") return "image/webp";
            if (ext == ".bmp") return "image/bmp";
            return "image/jpeg";
        }

        public static string GuessImageMimeFromBytes(byte[] b)
        {
            if (b != null && b.Length >= 4)
            {
                if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
                if (b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46) return "image/gif";
                if (b[0] == 0x42 && b[1] == 0x4D) return "image/bmp";
            }
            return "image/jpeg";
        }

        #endregion
    }
}
