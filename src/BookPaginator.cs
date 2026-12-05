using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BunkoShelf
{
    public enum PageElementKind
    {
        Heading,
        ChapterOrnament,
        JustifiedLine,
        Separator,
        Illustration,
        VerticalColumn,
        VerticalHeadingColumn,
        VerticalSeparatorColumn
    }

    public enum VerticalTokenKind
    {
        NormalChar,
        CornerPunct,   // 。 ， 、 -> top-right quadrant
        TateChuYoko,   // 2-digit numbers or ！？ upright side-by-side in 1 cell
        RotatedRun,    // Longer Latin/ASCII runs rotated 90 deg CW
        BlankSpace,
        ColumnBreak    // explicit <br/> line break
    }

    public struct PositionedGlyph
    {
        public string Text;
        public double X;
        public double W;
        public int Src;
    }

    public struct VerticalCell
    {
        public VerticalTokenKind Kind;
        public string Text;
        public double Y;
        public double CellSize;
        public int Src;
    }

    /// <summary>Ruby annotation: horizontal → X..X+Extent above the line; vertical → Y..Y+Extent right of the column.</summary>
    public struct RubyMark
    {
        public string Text;
        public double X;
        public double Y;
        public double Extent;
    }

    public class PageElement
    {
        public PageElementKind Kind;
        public string Text;
        public string ImageKey;
        public double X;
        public double Y;
        public double Width;
        public double Height;
        public double FontSize;
        public bool IsBold;
        public List<PositionedGlyph> Glyphs;
        public List<VerticalCell> Cells;
        public List<RubyMark> Rubies;
    }

    public class RenderedPageData
    {
        public int PageIndex;
        public int ChapterIndex;
        public string ChapterTitle;
        public List<PageElement> Elements;
        public bool HasAnchor;
        public int StartBlock;
        public int StartOffset;

        public RenderedPageData()
        {
            ChapterTitle = string.Empty;
            Elements = new List<PageElement>();
        }
    }

    public class PaginatedBook
    {
        public ParsedEpub Epub { get; private set; }
        public List<RenderedPageData> Pages { get; private set; }
        public Dictionary<int, int> ChapterStartPage { get; private set; }
        public double PageWidth { get; private set; }
        public double PageHeight { get; private set; }
        public double FontSize { get; private set; }
        public int FontIndex { get; private set; }
        public bool IsVertical { get; private set; }
        public double PixelsPerDip { get; private set; }

        private readonly Dictionary<char, double> _bodyWidthCache;
        private readonly Dictionary<char, double> _headingWidthCache;
        private readonly Typeface _bodyTypeface;
        private readonly Typeface _headingTypeface;

        private static readonly Typeface MetaTypeface = new Typeface(
            new FontFamily("Segoe UI Variable Text, Noto Sans SC, Microsoft YaHei UI"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        private static readonly Typeface OrnamentTypeface = new Typeface(
            new FontFamily("Georgia, Palatino Linotype, Noto Serif SC"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public PaginatedBook(ParsedEpub epub, double pageWidth, double pageHeight, double fontSize, int fontIndex, bool isVertical, double pixelsPerDip)
        {
            Epub = epub;
            PageWidth = pageWidth;
            PageHeight = pageHeight;
            FontSize = fontSize;
            FontIndex = fontIndex;
            IsVertical = isVertical;
            PixelsPerDip = pixelsPerDip >= 0.75 ? pixelsPerDip : 1.0;

            Pages = new List<RenderedPageData>();
            ChapterStartPage = new Dictionary<int, int>();
            _bodyWidthCache = new Dictionary<char, double>(256);
            _headingWidthCache = new Dictionary<char, double>(128);

            string fam = GetReadingFontFamily(fontIndex);
            _bodyTypeface = new Typeface(new FontFamily(fam), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            _headingTypeface = new Typeface(new FontFamily(fam), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

            if (Epub != null && Epub.IsFixedPageBook && Epub.FixedPageProvider != null)
            {
                PaginateFixedPages();
            }
            else if (IsVertical)
            {
                PaginateVerticalBunko();
            }
            else
            {
                PaginateHorizontalJustified();
            }
        }

        private void PaginateFixedPages()
        {
            int count = Epub.FixedPageProvider.PageCount;
            if (count <= 0)
            {
                Pages.Add(new RenderedPageData { PageIndex = 0, ChapterIndex = 0, ChapterTitle = Epub.Title ?? "正文" });
                ChapterStartPage[0] = 0;
                return;
            }

            // Map fixed-page landmark chapters (stored in ChapterData.Href as 0-based start page index)
            List<int> chStarts = new List<int>();
            if (Epub.Chapters != null && Epub.Chapters.Count > 0)
            {
                for (int c = 0; c < Epub.Chapters.Count; c++)
                {
                    int sp;
                    if (!int.TryParse(Epub.Chapters[c].Href, out sp)) sp = 0;
                    sp = Math.Max(0, Math.Min(count - 1, sp));
                    ChapterStartPage[c] = sp;
                    chStarts.Add(sp);
                }
            }
            else
            {
                ChapterStartPage[0] = 0;
                chStarts.Add(0);
            }

            for (int p = 0; p < count; p++)
            {
                int chIdx = 0;
                for (int c = chStarts.Count - 1; c >= 0; c--)
                {
                    if (p >= chStarts[c]) { chIdx = c; break; }
                }
                string chTitle = (Epub.Chapters != null && chIdx < Epub.Chapters.Count)
                    ? Epub.Chapters[chIdx].Title
                    : Epub.FixedPageProvider.GetPageTitle(p);

                RenderedPageData rp = new RenderedPageData
                {
                    PageIndex = p,
                    ChapterIndex = chIdx,
                    ChapterTitle = chTitle,
                    HasAnchor = true,
                    StartBlock = p,
                    StartOffset = 0
                };
                Pages.Add(rp);
            }
        }

        public static string GetReadingFontFamily(int fontIndex)
        {
            if (fontIndex == 1) return "Noto Sans SC, Segoe UI Variable Text, Microsoft YaHei UI";
            if (fontIndex == 2) return "STKaiti, KaiTi, Noto Serif SC, SimSun";
            return "Noto Serif SC, Georgia, Palatino Linotype, STSong, SimSun";
        }

        public BitmapSource GetImage(string key)
        {
            if (string.IsNullOrEmpty(key) || Epub == null) return null;
            return Epub.GetIllustration(key);
        }

        #region Anchors (position ↔ page mapping)

        private static void MarkAnchor(RenderedPageData page, int block, int offset)
        {
            if (page.HasAnchor) return;
            page.HasAnchor = true;
            page.StartBlock = block;
            page.StartOffset = Math.Max(0, offset);
        }

        public int FindPageForAnchor(ReadingAnchor a)
        {
            if (Pages.Count == 0) return 0;
            int best;
            if (!ChapterStartPage.TryGetValue(a.Chapter, out best))
            {
                // Chapter index beyond this book: clamp to end
                return a.Chapter > 0 ? Pages.Count - 1 : 0;
            }
            for (int i = best; i < Pages.Count; i++)
            {
                RenderedPageData p = Pages[i];
                if (p.ChapterIndex != a.Chapter) break;
                if (!p.HasAnchor) continue;
                if (p.StartBlock < a.Block || (p.StartBlock == a.Block && p.StartOffset <= a.Offset))
                {
                    best = i;
                }
                else
                {
                    break;
                }
            }
            return best;
        }

        public ReadingAnchor GetAnchorForPage(int pageIndex)
        {
            if (Pages.Count == 0) return new ReadingAnchor(0, 0, 0);
            int i = Math.Max(0, Math.Min(Pages.Count - 1, pageIndex));
            for (int k = i; k >= 0; k--)
            {
                RenderedPageData p = Pages[k];
                if (p.HasAnchor) return new ReadingAnchor(p.ChapterIndex, p.StartBlock, p.StartOffset);
                if (p.ChapterIndex != Pages[i].ChapterIndex) break;
            }
            return new ReadingAnchor(Pages[i].ChapterIndex, 0, 0);
        }

        /// <summary>Returns the illustration key under the point (page-local DIPs), or null.</summary>
        public string HitTestIllustration(int pageIndex, Point p)
        {
            if (pageIndex < 0 || pageIndex >= Pages.Count) return null;
            foreach (PageElement el in Pages[pageIndex].Elements)
            {
                if (el.Kind != PageElementKind.Illustration) continue;
                BitmapSource img = GetImage(el.ImageKey);
                if (img == null) continue;
                Rect r = ComputeIllustrationRect(el, img);
                r.Inflate(4, 4);
                if (r.Contains(p)) return el.ImageKey;
            }
            return null;
        }

        private static Rect ComputeIllustrationRect(PageElement el, BitmapSource img)
        {
            double iw = Math.Max(1, img.PixelWidth);
            double ih = Math.Max(1, img.PixelHeight);
            double scale = Math.Min(el.Width / iw, el.Height / ih);
            double dw = iw * scale;
            double dh = ih * scale;
            return new Rect(el.X + (el.Width - dw) * 0.5, el.Y + (el.Height - dh) * 0.5, dw, dh);
        }

        #endregion

        private double MeasureBodyChar(char c)
        {
            double w;
            if (_bodyWidthCache.TryGetValue(c, out w)) return w;
            FormattedText ft = new FormattedText(
                c.ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                _bodyTypeface, FontSize, Brushes.Black, PixelsPerDip);
            w = ft.WidthIncludingTrailingWhitespace;
            _bodyWidthCache[c] = w;
            return w;
        }

        private double MeasureHeadingChar(char c, double headingFont)
        {
            double w;
            if (_headingWidthCache.TryGetValue(c, out w)) return w;
            FormattedText ft = new FormattedText(
                c.ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                _headingTypeface, headingFont, Brushes.Black, PixelsPerDip);
            w = ft.WidthIncludingTrailingWhitespace;
            _headingWidthCache[c] = w;
            return w;
        }

        private static bool IsClosingPunct(char c)
        {
            return c == '。' || c == '，' || c == '、' || c == '！' || c == '？'
                || c == '：' || c == '；' || c == '」' || c == '』' || c == '）'
                || c == '》' || c == '】' || c == '”' || c == '’' || c == '〉'
                || c == '﹂' || c == '﹄' || c == '︶' || c == '︾' || c == '︼';
        }

        private static bool IsOpeningPunct(char c)
        {
            return c == '「' || c == '『' || c == '（' || c == '《' || c == '【'
                || c == '“' || c == '‘' || c == '〈'
                || c == '﹁' || c == '﹃' || c == '︵' || c == '︽' || c == '︻';
        }

        /// <summary>
        /// Full-height centred marks (！？：；) have no half-em of built-in white space,
        /// so they must NOT be squeezed against a following bracket (fixes 「…决定的？」 collisions).
        /// </summary>
        private static bool IsFullBodyPunct(char c)
        {
            return c == '！' || c == '？' || c == '：' || c == '；' || c == '!' || c == '?' || c == '︰' || c == '︔';
        }

        private static bool IsNoLineStartChar(char c)
        {
            return IsClosingPunct(c) || c == ',' || c == '.' || c == '!' || c == '?' || c == ';' || c == ':' || c == ')' || c == '…' || c == '—';
        }

        private static bool IsLatinWordChar(char c)
        {
            if (c < 0x2000 && char.IsLetterOrDigit(c)) return true;
            return c == '\'' || c == '-' || c == '_' || c == '.' || c == '’';
        }

        private static bool IsDialogueStart(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            char c = s[0];
            return c == '「' || c == '『' || c == '“' || c == '"';
        }

        private static double GetPunctuationCompression(char prev, char curr, double emSize)
        {
            if (IsFullBodyPunct(prev)) return 0.0;

            bool prevClose = IsClosingPunct(prev);
            bool currClose = IsClosingPunct(curr) && !IsFullBodyPunct(curr);
            bool prevOpen = IsOpeningPunct(prev);
            bool currOpen = IsOpeningPunct(curr);

            if (prevClose && currClose) return -emSize * 0.44;
            if (prevClose && currOpen) return -emSize * 0.46;
            if (prevOpen && currOpen) return -emSize * 0.38;
            if ((prev == '—' || prev == '…') && (currClose || currOpen)) return -emSize * 0.28;
            return 0.0;
        }

        private static string SliceRuby(string ruby, int baseLen, int a, int b)
        {
            if (a <= 0 && b >= baseLen) return ruby;
            int ra = (int)Math.Round((double)ruby.Length * a / Math.Max(1, baseLen));
            int rb = (int)Math.Round((double)ruby.Length * b / Math.Max(1, baseLen));
            ra = Math.Max(0, Math.Min(ruby.Length, ra));
            rb = Math.Max(0, Math.Min(ruby.Length, rb));
            if (rb <= ra) return string.Empty;
            return ruby.Substring(ra, rb - ra);
        }

        #region Japanese Bunkobon Vertical Layout (縦書き · 右開き · 标点挤压 · 竖栏两端对齐 · ルビ)

        private void PaginateVerticalBunko()
        {
            double padOuterX = Math.Max(38.0, PageWidth * 0.11);
            double padTop = Math.Max(58.0, PageHeight * 0.105);
            double padBottom = Math.Max(46.0, PageHeight * 0.088);

            double leftLimitX = padOuterX;
            double startColCenterX = PageWidth - padOuterX - FontSize * 0.5;
            double colStep = Math.Round(FontSize * 1.90, 1);
            double cellStep = Math.Round(FontSize * 1.07, 1);
            double contentBottom = Math.Max(padTop + 140.0, PageHeight - padBottom);
            double colUsableH = contentBottom - padTop;

            if (Epub == null || Epub.Chapters.Count == 0)
            {
                Pages.Add(new RenderedPageData { PageIndex = 0, ChapterIndex = 0, ChapterTitle = "正文" });
                ChapterStartPage[0] = 0;
                return;
            }

            for (int cIdx = 0; cIdx < Epub.Chapters.Count; cIdx++)
            {
                ChapterData ch = Epub.Chapters[cIdx];
                string chTitle = string.IsNullOrEmpty(ch.Title) ? string.Format("第 {0} 章", cIdx + 1) : ch.Title;
                RenderedPageData currentPage = new RenderedPageData
                {
                    PageIndex = Pages.Count,
                    ChapterIndex = cIdx,
                    ChapterTitle = chTitle
                };
                ChapterStartPage[cIdx] = currentPage.PageIndex;
                Pages.Add(currentPage);

                double colX = startColCenterX;

                Action startNewPage = delegate
                {
                    currentPage = new RenderedPageData
                    {
                        PageIndex = Pages.Count,
                        ChapterIndex = cIdx,
                        ChapterTitle = chTitle
                    };
                    Pages.Add(currentPage);
                    colX = startColCenterX;
                };

                Action advanceColumn = delegate
                {
                    colX -= colStep;
                    if (colX - FontSize * 0.5 < leftLimitX) startNewPage();
                };

                for (int bIdx = 0; bIdx < ch.Blocks.Count; bIdx++)
                {
                    ContentBlock block = ch.Blocks[bIdx];

                    if (block.Type == ContentBlockType.Heading)
                    {
                        if (bIdx == 0 && Math.Abs(colX - startColCenterX) < 1.0)
                        {
                            colX -= colStep * 0.75;
                        }
                        else if (currentPage.Elements.Count > 0)
                        {
                            advanceColumn();
                        }

                        if (colX - FontSize * 1.4 < leftLimitX)
                        {
                            startNewPage();
                            colX -= colStep * 0.75;
                        }

                        double hFont = Math.Round(FontSize * 1.26, 1);
                        double hStep = Math.Round(hFont * 1.15, 1);
                        double sinkTop = Math.Max(padTop + cellStep * 2.5, PageHeight * 0.21);

                        MarkAnchor(currentPage, bIdx, 0);
                        currentPage.Elements.Add(new PageElement
                        {
                            Kind = PageElementKind.ChapterOrnament,
                            Text = "❦",
                            X = colX,
                            Y = sinkTop - 28.0,
                            FontSize = 13.0
                        });

                        string htext = RubyText.Strip(block.Text ?? string.Empty).Replace('\n', ' ');
                        List<VerticalToken> hTokens = TokenizeVertical(htext, false);
                        int pos = 0;
                        while (pos < hTokens.Count)
                        {
                            if (colX - hFont * 0.5 < leftLimitX)
                            {
                                startNewPage();
                                MarkAnchor(currentPage, bIdx, hTokens[pos].Src);
                            }
                            PageElement hCol = new PageElement
                            {
                                Kind = PageElementKind.VerticalHeadingColumn,
                                X = colX,
                                Y = sinkTop,
                                FontSize = hFont,
                                IsBold = true,
                                Cells = new List<VerticalCell>()
                            };

                            double y = sinkTop;
                            while (pos < hTokens.Count)
                            {
                                VerticalToken tk = hTokens[pos];
                                if (tk.Kind == VerticalTokenKind.ColumnBreak) { pos++; continue; }
                                double adv = tk.Kind == VerticalTokenKind.RotatedRun
                                    ? Math.Max(hStep, MeasureRotatedRunLength(tk.Text, _headingTypeface, hFont * 0.88) + 6.0)
                                    : hStep;
                                if (y + adv > contentBottom + hStep && hCol.Cells.Count > 0) break;
                                hCol.Cells.Add(new VerticalCell { Kind = tk.Kind, Text = tk.Text, Y = y, CellSize = adv, Src = tk.Src });
                                y += adv;
                                pos++;
                            }
                            hCol.Height = y - sinkTop;
                            currentPage.Elements.Add(hCol);
                            colX -= colStep * 1.45;
                        }
                    }
                    else if (block.Type == ContentBlockType.Separator)
                    {
                        if (colX - FontSize * 0.5 < leftLimitX) startNewPage();
                        MarkAnchor(currentPage, bIdx, 0);
                        double midY = (padTop + contentBottom) * 0.5 - cellStep * 1.5;
                        currentPage.Elements.Add(new PageElement
                        {
                            Kind = PageElementKind.VerticalSeparatorColumn,
                            X = colX,
                            Y = midY,
                            FontSize = FontSize * 0.80,
                            Cells = new List<VerticalCell>
                            {
                                new VerticalCell { Kind = VerticalTokenKind.NormalChar, Text = "✦", Y = midY, CellSize = cellStep, Src = -1 },
                                new VerticalCell { Kind = VerticalTokenKind.NormalChar, Text = "✦", Y = midY + cellStep * 1.5, CellSize = cellStep, Src = -1 },
                                new VerticalCell { Kind = VerticalTokenKind.NormalChar, Text = "✦", Y = midY + cellStep * 3.0, CellSize = cellStep, Src = -1 }
                            }
                        });
                        advanceColumn();
                    }
                    else if (block.Type == ContentBlockType.Illustration)
                    {
                        double usedRatio = (startColCenterX - colX) / Math.Max(1.0, startColCenterX - leftLimitX);
                        if (usedRatio > 0.32 && currentPage.Elements.Count > 0) startNewPage();
                        usedRatio = (startColCenterX - colX) / Math.Max(1.0, startColCenterX - leftLimitX);

                        double availW = Math.Max(110.0, (colX + FontSize * 0.5) - leftLimitX);
                        double fullW = PageWidth - padOuterX * 2.0;
                        double boxW = usedRatio <= 0.05 ? fullW : availW;
                        double boxX = usedRatio <= 0.05 ? padOuterX : leftLimitX;

                        MarkAnchor(currentPage, bIdx, 0);
                        currentPage.Elements.Add(new PageElement
                        {
                            Kind = PageElementKind.Illustration,
                            ImageKey = block.ImageKey,
                            X = boxX,
                            Y = padTop,
                            Width = boxW,
                            Height = colUsableH
                        });
                        colX = leftLimitX - colStep;
                    }
                    else
                    {
                        List<RubySpan> spans;
                        string plain = RubyText.Parse(block.Text ?? string.Empty, out spans);
                        if (string.IsNullOrWhiteSpace(plain)) continue;
                        if (colX - FontSize * 0.5 < leftLimitX) startNewPage();

                        bool isDialogue = IsDialogueStart(plain);
                        List<VerticalToken> tokens = TokenizeVertical(plain, !isDialogue);

                        int idx = 0;
                        bool firstColOfPara = true;
                        while (idx < tokens.Count)
                        {
                            if (colX - FontSize * 0.5 < leftLimitX) startNewPage();

                            PageElement colEl = new PageElement
                            {
                                Kind = PageElementKind.VerticalColumn,
                                X = colX,
                                Y = padTop,
                                FontSize = FontSize,
                                Cells = new List<VerticalCell>(32)
                            };

                            double startY = (firstColOfPara && isDialogue) ? (padTop - FontSize * 0.30) : padTop;
                            double y = startY;
                            char prevChar = '\0';
                            bool brokeByNewline = false;

                            while (idx < tokens.Count)
                            {
                                VerticalToken tk = tokens[idx];
                                if (tk.Kind == VerticalTokenKind.ColumnBreak)
                                {
                                    idx++;
                                    brokeByNewline = true;
                                    break;
                                }

                                char curChar = !string.IsNullOrEmpty(tk.Text) ? tk.Text[0] : '\0';
                                double kern = (prevChar != '\0' && curChar != '\0' && tk.Kind != VerticalTokenKind.RotatedRun)
                                    ? GetPunctuationCompression(prevChar, curChar, FontSize)
                                    : 0.0;

                                double adv = tk.Kind == VerticalTokenKind.RotatedRun
                                    ? Math.Max(cellStep, MeasureRotatedRunLength(tk.Text, _bodyTypeface, FontSize * 0.88) + 4.0)
                                    : cellStep;

                                double nextY = y + kern;
                                if (nextY + adv > contentBottom && colEl.Cells.Count > 0)
                                {
                                    if (IsNoColumnStartToken(tk) && nextY <= contentBottom + cellStep * 0.45)
                                    {
                                        colEl.Cells.Add(new VerticalCell { Kind = tk.Kind, Text = tk.Text, Y = nextY, CellSize = adv, Src = tk.Src });
                                        y = nextY + adv;
                                        idx++;
                                    }
                                    break;
                                }

                                if (IsNoColumnEndToken(tk) && (nextY + adv * 1.85 > contentBottom) && colEl.Cells.Count > 0)
                                {
                                    break;
                                }

                                colEl.Cells.Add(new VerticalCell { Kind = tk.Kind, Text = tk.Text, Y = nextY, CellSize = adv, Src = tk.Src });
                                y = nextY + adv;
                                prevChar = curChar;
                                idx++;
                            }

                            bool isLastColOfPara = (idx >= tokens.Count);
                            if (!isLastColOfPara && !brokeByNewline && colEl.Cells.Count > 2)
                            {
                                double lastBottom = colEl.Cells[colEl.Cells.Count - 1].Y + colEl.Cells[colEl.Cells.Count - 1].CellSize;
                                double slack = contentBottom - lastBottom;
                                if (slack > 0.5 && slack < FontSize * 1.45)
                                {
                                    double delta = slack / (colEl.Cells.Count - 1);
                                    for (int k = 1; k < colEl.Cells.Count; k++)
                                    {
                                        VerticalCell vc = colEl.Cells[k];
                                        vc.Y += delta * k;
                                        colEl.Cells[k] = vc;
                                    }
                                }
                            }

                            if (colEl.Cells.Count > 0)
                            {
                                ComputeVerticalRubies(colEl, spans);
                                int firstSrc = 0;
                                foreach (VerticalCell vc in colEl.Cells)
                                {
                                    if (vc.Src >= 0) { firstSrc = vc.Src; break; }
                                }
                                MarkAnchor(currentPage, bIdx, firstSrc);
                                currentPage.Elements.Add(colEl);
                            }
                            firstColOfPara = false;
                            advanceColumn();
                        }
                    }
                }
            }
        }

        private void ComputeVerticalRubies(PageElement col, List<RubySpan> spans)
        {
            if (spans == null || spans.Count == 0 || col.Cells.Count == 0) return;
            double rfs = col.FontSize * 0.5;
            foreach (RubySpan sp in spans)
            {
                int first = -1, last = -1;
                for (int k = 0; k < col.Cells.Count; k++)
                {
                    int s = col.Cells[k].Src;
                    if (s < 0) continue;
                    if (s >= sp.Start && s < sp.Start + sp.Length)
                    {
                        if (first < 0) first = k;
                        last = k;
                    }
                }
                if (first < 0) continue;
                int a = col.Cells[first].Src - sp.Start;
                int b = Math.Min(sp.Length, col.Cells[last].Src - sp.Start + 1);
                string part = SliceRuby(sp.Ruby, sp.Length, a, b);
                if (string.IsNullOrEmpty(part)) continue;
                double y0 = col.Cells[first].Y;
                double y1 = col.Cells[last].Y + col.Cells[last].CellSize;
                if (col.Rubies == null) col.Rubies = new List<RubyMark>();
                col.Rubies.Add(new RubyMark { Text = part, X = col.X + col.FontSize * 0.5 + rfs * 0.58, Y = y0, Extent = y1 - y0 });
            }
        }

        private struct VerticalToken
        {
            public VerticalTokenKind Kind;
            public string Text;
            public int Src;
        }

        private static List<VerticalToken> TokenizeVertical(string text, bool indentOneCell)
        {
            List<VerticalToken> list = new List<VerticalToken>(text.Length + 2);
            if (indentOneCell) list.Add(new VerticalToken { Kind = VerticalTokenKind.BlankSpace, Text = string.Empty, Src = -1 });

            int n = text.Length;
            int i = 0;
            while (i < n)
            {
                char c = text[i];
                if (c == '\r') { i++; continue; }
                if (c == '\n')
                {
                    list.Add(new VerticalToken { Kind = VerticalTokenKind.ColumnBreak, Text = string.Empty, Src = i });
                    i++;
                    continue;
                }
                if (c == ' ' || c == '\u3000')
                {
                    list.Add(new VerticalToken { Kind = VerticalTokenKind.BlankSpace, Text = string.Empty, Src = i });
                    i++;
                    continue;
                }

                if ((c == '！' || c == '？' || c == '!' || c == '?') && i + 1 < n)
                {
                    char c2 = text[i + 1];
                    if (c2 == '！' || c2 == '？' || c2 == '!' || c2 == '?')
                    {
                        list.Add(new VerticalToken { Kind = VerticalTokenKind.TateChuYoko, Text = NormalizeHalfExcl(c) + NormalizeHalfExcl(c2), Src = i });
                        i += 2;
                        continue;
                    }
                }

                if (c < 128 && char.IsLetterOrDigit(c))
                {
                    int start = i;
                    bool allDigits = true;
                    while (i < n && text[i] < 128 && (char.IsLetterOrDigit(text[i]) || text[i] == '.' || text[i] == '-' || text[i] == ':'))
                    {
                        if (!char.IsDigit(text[i])) allDigits = false;
                        i++;
                    }
                    string run = text.Substring(start, i - start);
                    list.Add(new VerticalToken
                    {
                        Kind = (allDigits && run.Length <= 2) ? VerticalTokenKind.TateChuYoko : VerticalTokenKind.RotatedRun,
                        Text = run,
                        Src = start
                    });
                    continue;
                }

                if (c == '。' || c == '，' || c == '、' || c == '．')
                {
                    list.Add(new VerticalToken { Kind = VerticalTokenKind.CornerPunct, Text = c.ToString(), Src = i });
                    i++;
                    continue;
                }

                if (char.IsHighSurrogate(c) && i + 1 < n && char.IsLowSurrogate(text[i + 1]))
                {
                    list.Add(new VerticalToken { Kind = VerticalTokenKind.NormalChar, Text = text.Substring(i, 2), Src = i });
                    i += 2;
                    continue;
                }

                list.Add(new VerticalToken { Kind = VerticalTokenKind.NormalChar, Text = MapVerticalGlyph(c), Src = i });
                i++;
            }
            return list;
        }

        private static string NormalizeHalfExcl(char c)
        {
            if (c == '!' || c == '！') return "!";
            if (c == '?' || c == '？') return "?";
            return c.ToString();
        }

        public static string MapVerticalGlyph(char c)
        {
            switch (c)
            {
                case '「': case '“': return "﹁";
                case '」': case '”': return "﹂";
                case '『': case '‘': return "﹃";
                case '』': case '’': return "﹄";
                case '（': case '(': return "︵";
                case '）': case ')': return "︶";
                case '《': return "︽";
                case '》': return "︾";
                case '〈': return "︿";
                case '〉': return "﹀";
                case '【': case '[': return "︻";
                case '】': case ']': return "︼";
                case '—': case '–': case '-': case 'ー': return "︱";
                case '…': return "⋮";
                case '～': case '~': return "︴";
                case ':': case '：': return "︰";
                case ';': case '；': return "︔";
                default: return c.ToString();
            }
        }

        private static bool IsNoColumnStartToken(VerticalToken tk)
        {
            if (tk.Kind == VerticalTokenKind.CornerPunct) return true;
            if (tk.Kind == VerticalTokenKind.TateChuYoko && (tk.Text.IndexOf('!') >= 0 || tk.Text.IndexOf('?') >= 0)) return true;
            string s = tk.Text;
            return s == "﹂" || s == "﹄" || s == "︶" || s == "︾" || s == "︼" || s == "﹀"
                || s == "！" || s == "？" || s == "!" || s == "?" || s == "⋮" || s == "︱" || s == "︰";
        }

        private static bool IsNoColumnEndToken(VerticalToken tk)
        {
            string s = tk.Text;
            return s == "﹁" || s == "﹃" || s == "︵" || s == "︽" || s == "︻" || s == "︿";
        }

        private double MeasureRotatedRunLength(string s, Typeface tf, double fontSize)
        {
            FormattedText ft = new FormattedText(
                s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, fontSize, Brushes.Black, PixelsPerDip);
            return ft.WidthIncludingTrailingWhitespace;
        }

        #endregion

        #region Publishing-Grade Horizontal Justified Layout (严格两端对齐 · 标点挤压 · 引号悬挂 · 西文整词换行 · ルビ)

        private void PaginateHorizontalJustified()
        {
            double padX = Math.Max(44.0, PageWidth * 0.135);
            double padTop = Math.Max(56.0, PageHeight * 0.095);
            double padBottom = Math.Max(50.0, PageHeight * 0.09);
            double contentW = Math.Max(160.0, PageWidth - padX * 2.0);
            double contentBottom = Math.Max(padTop + 120.0, PageHeight - padBottom);

            double lineHeight = Math.Round(FontSize * 1.92, 1);
            double paraGap = Math.Round(FontSize * 0.60, 1);
            double headingFont = Math.Round(FontSize * 1.42, 1);
            double headingLineH = Math.Round(headingFont * 1.48, 1);

            if (Epub == null || Epub.Chapters.Count == 0)
            {
                Pages.Add(new RenderedPageData { PageIndex = 0, ChapterIndex = 0, ChapterTitle = "正文" });
                ChapterStartPage[0] = 0;
                return;
            }

            for (int cIdx = 0; cIdx < Epub.Chapters.Count; cIdx++)
            {
                ChapterData ch = Epub.Chapters[cIdx];
                string chTitle = string.IsNullOrEmpty(ch.Title) ? string.Format("第 {0} 章", cIdx + 1) : ch.Title;
                RenderedPageData currentPage = new RenderedPageData
                {
                    PageIndex = Pages.Count,
                    ChapterIndex = cIdx,
                    ChapterTitle = chTitle
                };
                ChapterStartPage[cIdx] = currentPage.PageIndex;
                Pages.Add(currentPage);

                double cursorY = padTop;

                Action startNewPage = delegate
                {
                    currentPage = new RenderedPageData
                    {
                        PageIndex = Pages.Count,
                        ChapterIndex = cIdx,
                        ChapterTitle = chTitle
                    };
                    Pages.Add(currentPage);
                    cursorY = padTop;
                };

                for (int bIdx = 0; bIdx < ch.Blocks.Count; bIdx++)
                {
                    ContentBlock block = ch.Blocks[bIdx];

                    if (block.Type == ContentBlockType.Heading)
                    {
                        if (bIdx == 0 && currentPage.Elements.Count == 0)
                        {
                            cursorY = Math.Max(padTop + 24.0, PageHeight * 0.23);
                            string chTag = cIdx == 0 ? "❦" : string.Format("—  CHAPTER {0:D2}  —", cIdx);
                            MarkAnchor(currentPage, bIdx, 0);
                            currentPage.Elements.Add(new PageElement
                            {
                                Kind = PageElementKind.ChapterOrnament,
                                Text = chTag,
                                X = padX,
                                Y = cursorY - 26.0,
                                Width = contentW,
                                FontSize = cIdx == 0 ? 14.0 : 10.5
                            });
                        }
                        else if (cursorY > padTop + 10.0)
                        {
                            cursorY += FontSize * 0.85;
                        }

                        string htext = RubyText.Strip(block.Text ?? string.Empty).Replace('\n', ' ');
                        List<string> hLines = WrapSimpleLines(htext, contentW * 0.94, headingFont);
                        double needed = hLines.Count * headingLineH + FontSize * 1.4;
                        if (cursorY + needed > contentBottom && currentPage.Elements.Count > 0)
                        {
                            startNewPage();
                        }

                        MarkAnchor(currentPage, bIdx, 0);
                        foreach (string hl in hLines)
                        {
                            currentPage.Elements.Add(new PageElement
                            {
                                Kind = PageElementKind.Heading,
                                Text = hl,
                                X = padX,
                                Y = cursorY,
                                Width = contentW,
                                Height = headingLineH,
                                FontSize = headingFont,
                                IsBold = true
                            });
                            cursorY += headingLineH;
                        }
                        cursorY += FontSize * 1.45;
                    }
                    else if (block.Type == ContentBlockType.Separator)
                    {
                        if (cursorY + lineHeight * 1.4 > contentBottom && currentPage.Elements.Count > 0) startNewPage();
                        cursorY += FontSize * 0.35;
                        MarkAnchor(currentPage, bIdx, 0);
                        currentPage.Elements.Add(new PageElement
                        {
                            Kind = PageElementKind.Separator,
                            Text = string.IsNullOrEmpty(block.Text) ? "✦  ✦  ✦" : block.Text,
                            X = padX,
                            Y = cursorY,
                            Width = contentW,
                            Height = lineHeight,
                            FontSize = FontSize * 0.85
                        });
                        cursorY += lineHeight + FontSize * 0.45;
                    }
                    else if (block.Type == ContentBlockType.Illustration)
                    {
                        double availH = contentBottom - cursorY;
                        double fullH = contentBottom - padTop;
                        if (availH < fullH * 0.52 && currentPage.Elements.Count > 0)
                        {
                            startNewPage();
                            availH = fullH;
                        }

                        double boxH = Math.Min(availH - 12.0, fullH * 0.84);
                        double boxY = cursorY + (availH > fullH * 0.85 ? (fullH - boxH) * 0.42 : 8.0);
                        MarkAnchor(currentPage, bIdx, 0);
                        currentPage.Elements.Add(new PageElement
                        {
                            Kind = PageElementKind.Illustration,
                            ImageKey = block.ImageKey,
                            X = padX,
                            Y = boxY,
                            Width = contentW,
                            Height = Math.Max(80.0, boxH)
                        });
                        cursorY = boxY + Math.Max(80.0, boxH) + paraGap * 1.5;
                        if (cursorY + lineHeight * 2.5 > contentBottom) cursorY = contentBottom + 1.0;
                    }
                    else
                    {
                        List<RubySpan> spans;
                        string plain = RubyText.Parse(block.Text ?? string.Empty, out spans);
                        if (string.IsNullOrWhiteSpace(plain)) continue;

                        bool isDialogue = IsDialogueStart(plain);
                        string prefix = isDialogue ? string.Empty : "\u3000\u3000";
                        string formatted = prefix + plain;
                        List<List<PositionedGlyph>> justifiedLines = LayoutJustifiedParagraph(formatted, padX, contentW, isDialogue);

                        for (int li = 0; li < justifiedLines.Count; li++)
                        {
                            if (cursorY + lineHeight > contentBottom) startNewPage();
                            List<PositionedGlyph> line = justifiedLines[li];
                            int firstSrc = 0;
                            if (line.Count > 0) firstSrc = Math.Max(0, line[0].Src - prefix.Length);
                            MarkAnchor(currentPage, bIdx, firstSrc);
                            currentPage.Elements.Add(new PageElement
                            {
                                Kind = PageElementKind.JustifiedLine,
                                X = padX,
                                Y = cursorY,
                                Width = contentW,
                                Height = lineHeight,
                                FontSize = FontSize,
                                Glyphs = line,
                                Rubies = ComputeLineRubies(line, spans, prefix.Length)
                            });
                            cursorY += lineHeight;
                        }
                        cursorY += paraGap;
                    }
                }
            }
        }

        private static List<RubyMark> ComputeLineRubies(List<PositionedGlyph> line, List<RubySpan> spans, int prefixLen)
        {
            if (spans == null || spans.Count == 0 || line.Count == 0) return null;
            List<RubyMark> result = null;
            foreach (RubySpan sp in spans)
            {
                int start = sp.Start + prefixLen;
                int end = start + sp.Length;
                int first = -1, last = -1;
                for (int k = 0; k < line.Count; k++)
                {
                    int s = line[k].Src;
                    if (s >= start && s < end)
                    {
                        if (first < 0) first = k;
                        last = k;
                    }
                }
                if (first < 0) continue;
                string part = SliceRuby(sp.Ruby, sp.Length, line[first].Src - start, Math.Min(sp.Length, line[last].Src - start + 1));
                if (string.IsNullOrEmpty(part)) continue;
                double x0 = line[first].X;
                double x1 = line[last].X + line[last].W;
                if (result == null) result = new List<RubyMark>();
                result.Add(new RubyMark { Text = part, X = x0, Extent = x1 - x0 });
            }
            return result;
        }

        private List<List<PositionedGlyph>> LayoutJustifiedParagraph(string text, double padX, double contentW, bool hangLeadingQuote)
        {
            List<List<PositionedGlyph>> result = new List<List<PositionedGlyph>>();
            if (string.IsNullOrEmpty(text)) return result;

            int n = text.Length;
            int idx = 0;
            bool firstLine = true;
            double emW = MeasureBodyChar('汉');

            while (idx < n)
            {
                // Lines produced by soft wraps never start with a space
                if (!firstLine)
                {
                    while (idx < n && text[idx] == ' ') idx++;
                    if (idx >= n) break;
                }

                List<char> lineChars = new List<char>(36);
                List<double> lineXs = new List<double>(36);
                List<double> lineWs = new List<double>(36);
                List<int> lineSrc = new List<int>(36);
                bool endedByNewline = false;

                double startX = (firstLine && hangLeadingQuote && IsOpeningPunct(text[idx]))
                    ? (padX - emW * 0.45)
                    : padX;
                double x = startX;
                double rightLimit = padX + contentW;
                char prev = '\0';

                while (idx < n)
                {
                    char c = text[idx];
                    if (c == '\n')
                    {
                        idx++;
                        endedByNewline = true;
                        break;
                    }

                    double cw = MeasureBodyChar(c);
                    double kern = prev != '\0' ? GetPunctuationCompression(prev, c, emW) : 0.0;
                    double gx = x + kern;

                    if (gx + cw > rightLimit && lineChars.Count > 0)
                    {
                        if (IsNoLineStartChar(c))
                        {
                            if (gx + cw <= rightLimit + emW * 0.55)
                            {
                                lineChars.Add(c);
                                lineXs.Add(gx);
                                lineWs.Add(cw);
                                lineSrc.Add(idx);
                                x = gx + cw;
                                idx++;
                            }
                            else if (lineChars.Count > 2)
                            {
                                lineChars.RemoveAt(lineChars.Count - 1);
                                lineXs.RemoveAt(lineXs.Count - 1);
                                lineWs.RemoveAt(lineWs.Count - 1);
                                lineSrc.RemoveAt(lineSrc.Count - 1);
                                idx--;
                            }
                        }
                        else if (c != ' ' && IsLatinWordChar(c) && IsLatinWordChar(lineChars[lineChars.Count - 1]))
                        {
                            // Keep Latin words / numbers ("Lv.99", "2026") intact: move the whole word down.
                            int k = lineChars.Count - 1;
                            while (k > 0 && IsLatinWordChar(lineChars[k - 1])) k--;
                            if (k > 0)
                            {
                                int remove = lineChars.Count - k;
                                lineChars.RemoveRange(k, remove);
                                lineXs.RemoveRange(k, remove);
                                lineWs.RemoveRange(k, remove);
                                idx = lineSrc[k];
                                lineSrc.RemoveRange(k, remove);
                            }
                        }
                        break;
                    }

                    if (IsOpeningPunct(c) && (gx + cw + emW * 0.9 > rightLimit) && lineChars.Count > 1)
                    {
                        break;
                    }

                    lineChars.Add(c);
                    lineXs.Add(gx);
                    lineWs.Add(cw);
                    lineSrc.Add(idx);
                    x = gx + cw;
                    prev = c;
                    idx++;
                }

                if (lineChars.Count == 0)
                {
                    if (endedByNewline)
                    {
                        result.Add(new List<PositionedGlyph>());
                        firstLine = false;
                    }
                    continue;
                }

                // Trailing spaces never take part in justification
                while (lineChars.Count > 1 && lineChars[lineChars.Count - 1] == ' ')
                {
                    lineChars.RemoveAt(lineChars.Count - 1);
                    lineXs.RemoveAt(lineXs.Count - 1);
                    lineWs.RemoveAt(lineWs.Count - 1);
                    lineSrc.RemoveAt(lineSrc.Count - 1);
                }

                bool isLastLine = (idx >= n) || endedByNewline;
                if (!isLastLine && lineChars.Count > 2)
                {
                    double lineEnd = lineXs[lineXs.Count - 1] + lineWs[lineWs.Count - 1];
                    double slack = rightLimit - lineEnd;
                    if (slack > 0.3 && slack < emW * 2.2)
                    {
                        int startStretch = 0;
                        while (startStretch < lineChars.Count - 2 && lineChars[startStretch] == '\u3000')
                        {
                            startStretch++;
                        }
                        int gaps = (lineChars.Count - 1) - startStretch;
                        if (gaps > 0)
                        {
                            double step = slack / gaps;
                            for (int k = startStretch + 1; k < lineChars.Count; k++)
                            {
                                lineXs[k] += step * (k - startStretch);
                            }
                        }
                    }
                }

                List<PositionedGlyph> glyphs = new List<PositionedGlyph>(lineChars.Count);
                for (int k = 0; k < lineChars.Count; k++)
                {
                    if (lineChars[k] == '\u3000' || lineChars[k] == ' ') continue;
                    glyphs.Add(new PositionedGlyph { Text = lineChars[k].ToString(), X = lineXs[k], W = lineWs[k], Src = lineSrc[k] });
                }
                result.Add(glyphs);
                firstLine = false;
            }

            return result;
        }

        private List<string> WrapSimpleLines(string text, double maxW, double headingFont)
        {
            List<string> lines = new List<string>();
            if (string.IsNullOrEmpty(text)) return lines;
            int start = 0;
            double acc = 0;
            for (int i = 0; i < text.Length; i++)
            {
                double w = MeasureHeadingChar(text[i], headingFont);
                if (acc + w > maxW && i > start)
                {
                    lines.Add(text.Substring(start, i - start));
                    start = i;
                    acc = w;
                }
                else
                {
                    acc += w;
                }
            }
            if (start < text.Length) lines.Add(text.Substring(start));
            return lines;
        }

        #endregion

        #region Shared Publishing-Grade Page Renderer

        public void DrawPage(
            DrawingContext dc,
            int pageIndex,
            ReaderTheme theme,
            bool isLeftPage,
            bool drawGutterShadow)
        {
            Color paper = BookTextureFactory.GetPaperColor(theme);
            Color ink = BookTextureFactory.GetInkColor(theme);
            Color muted = BookTextureFactory.GetMutedColor(theme);
            bool night = theme == ReaderTheme.QuietNight;

            Rect pageRect = new Rect(0, 0, PageWidth, PageHeight);
            dc.DrawRectangle(ColorUtil.FrozenBrush(paper), null, pageRect);
            dc.DrawRectangle(BookTextureFactory.GetPaperGrainBrush(night), null, pageRect);

            if (drawGutterShadow)
            {
                LinearGradientBrush gutter = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                byte maxDark = night ? (byte)64 : (byte)28;
                byte crestLight = night ? (byte)8 : (byte)16;
                if (isLeftPage)
                {
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(crestLight, 255, 252, 246), 0.84));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(maxDark * 0.25), 24, 18, 12), 0.92));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(maxDark * 0.65), 24, 18, 12), 0.975));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(maxDark, 24, 18, 12), 1.0));
                }
                else
                {
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(maxDark, 24, 18, 12), 0.0));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(maxDark * 0.65), 24, 18, 12), 0.025));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(maxDark * 0.25), 24, 18, 12), 0.08));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(crestLight, 255, 252, 246), 0.16));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
                }
                gutter.Freeze();
                dc.DrawRectangle(gutter, null, pageRect);
            }

            if (pageIndex < 0 || pageIndex >= Pages.Count) return;

            // Fixed-page books (PDF / CBZ / Image ZIP): render crisp page image fitted cleanly into physical spread!
            if (Epub != null && Epub.IsFixedPageBook && Epub.FixedPageProvider != null)
            {
                int targetPx = (int)Math.Ceiling(PageWidth * Math.Max(1.6, PixelsPerDip * 1.5));
                BitmapSource pageBmp = Epub.FixedPageProvider.RenderPage(pageIndex, targetPx);
                if (pageBmp != null)
                {
                    double padSide = 16.0;
                    double padTopBot = 20.0;
                    double availW = Math.Max(60.0, PageWidth - padSide * 2.0);
                    double availH = Math.Max(60.0, PageHeight - padTopBot * 2.0 - 16.0);
                    double scale = Math.Min(availW / Math.Max(1, pageBmp.PixelWidth), availH / Math.Max(1, pageBmp.PixelHeight));
                    double dw = pageBmp.PixelWidth * scale;
                    double dh = pageBmp.PixelHeight * scale;
                    double dx = (PageWidth - dw) * 0.5;
                    double dy = padTopBot + (availH - dh) * 0.5;
                    dc.DrawImage(pageBmp, new Rect(dx, dy, dw, dh));
                }

                // Re-apply subtle spine gutter shadow softly over the inner binding edge for physical book realism
                if (drawGutterShadow)
                {
                    LinearGradientBrush overGutter = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                    byte peak = night ? (byte)54 : (byte)24;
                    if (isLeftPage)
                    {
                        overGutter.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.88));
                        overGutter.GradientStops.Add(new GradientStop(Color.FromArgb(peak, 20, 16, 12), 1.0));
                    }
                    else
                    {
                        overGutter.GradientStops.Add(new GradientStop(Color.FromArgb(peak, 20, 16, 12), 0.0));
                        overGutter.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.12));
                    }
                    overGutter.Freeze();
                    dc.DrawRectangle(overGutter, null, pageRect);
                }

                Brush mutedFix = ColorUtil.FrozenBrush(Color.FromArgb(165, muted.R, muted.G, muted.B));
                FormattedText pftFix = new FormattedText(
                    (pageIndex + 1).ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, OrnamentTypeface, 10.2, mutedFix, PixelsPerDip);
                double pxf = isLeftPage ? 20.0 : (PageWidth - 20.0 - pftFix.Width);
                dc.DrawText(pftFix, new Point(pxf, PageHeight - 24.0));
                return;
            }

            RenderedPageData page = Pages[pageIndex];
            Brush inkBrush = ColorUtil.FrozenBrush(ink);
            Brush rubyBrush = ColorUtil.FrozenBrush(Color.FromArgb(225, ink.R, ink.G, ink.B));
            Brush mutedBrush = ColorUtil.FrozenBrush(Color.FromArgb(165, muted.R, muted.G, muted.B));
            Pen rulePen = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(42, muted.R, muted.G, muted.B)), 0.75);
            rulePen.Freeze();

            double padX = IsVertical ? Math.Max(38.0, PageWidth * 0.11) : Math.Max(44.0, PageWidth * 0.135);

            string headerText = isLeftPage
                ? (IsVertical ? (page.ChapterTitle ?? string.Empty) : (Epub != null ? Epub.Title : string.Empty))
                : (IsVertical ? (Epub != null ? Epub.Title : string.Empty) : (page.ChapterTitle ?? string.Empty));

            if (!string.IsNullOrEmpty(headerText))
            {
                if (headerText.Length > 26) headerText = headerText.Substring(0, 25) + "…";
                FormattedText hdr = new FormattedText(
                    headerText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, MetaTypeface, 10.2, mutedBrush, PixelsPerDip);
                double hx = isLeftPage ? padX : (PageWidth - padX - hdr.Width);
                dc.DrawText(hdr, new Point(hx, 20.0));
            }

            if (IsVertical)
            {
                double ruleY = Math.Max(58.0, PageHeight * 0.105) - 13.0;
                dc.DrawLine(rulePen, new Point(padX, ruleY), new Point(PageWidth - padX, ruleY));
            }

            foreach (PageElement el in page.Elements)
            {
                if (el.Kind == PageElementKind.VerticalColumn || el.Kind == PageElementKind.VerticalHeadingColumn || el.Kind == PageElementKind.VerticalSeparatorColumn)
                {
                    DrawVerticalColumnElement(dc, el, inkBrush, mutedBrush, rubyBrush, rulePen);
                }
                else if (el.Kind == PageElementKind.ChapterOrnament)
                {
                    FormattedText oft = new FormattedText(
                        el.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, OrnamentTypeface, el.FontSize, mutedBrush, PixelsPerDip);
                    double ox = IsVertical ? (el.X - oft.Width * 0.5) : el.X;
                    dc.DrawText(oft, new Point(ox, el.Y));
                }
                else if (el.Kind == PageElementKind.Heading)
                {
                    FormattedText ft = new FormattedText(
                        el.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _headingTypeface, el.FontSize, inkBrush, PixelsPerDip);
                    dc.DrawText(ft, new Point(el.X, el.Y));
                    dc.DrawLine(rulePen, new Point(el.X, el.Y + el.Height + 6.0), new Point(el.X + 36.0, el.Y + el.Height + 6.0));
                }
                else if (el.Kind == PageElementKind.JustifiedLine && el.Glyphs != null)
                {
                    for (int g = 0; g < el.Glyphs.Count; g++)
                    {
                        PositionedGlyph pg = el.Glyphs[g];
                        FormattedText gft = new FormattedText(
                            pg.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _bodyTypeface, el.FontSize, inkBrush, PixelsPerDip);
                        dc.DrawText(gft, new Point(pg.X, el.Y));
                    }
                    if (el.Rubies != null)
                    {
                        double rfs = el.FontSize * 0.5;
                        foreach (RubyMark rm in el.Rubies)
                        {
                            FormattedText rft = new FormattedText(
                                rm.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _bodyTypeface, rfs, rubyBrush, PixelsPerDip);
                            double rw = rft.WidthIncludingTrailingWhitespace;
                            double rx = rm.X + (rm.Extent - rw) * 0.5;
                            dc.DrawText(rft, new Point(rx, el.Y - el.FontSize * 0.52));
                        }
                    }
                }
                else if (el.Kind == PageElementKind.Separator)
                {
                    FormattedText ft = new FormattedText(
                        el.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, MetaTypeface, el.FontSize, mutedBrush, PixelsPerDip);
                    dc.DrawText(ft, new Point(el.X + (el.Width - ft.Width) * 0.5, el.Y));
                }
                else if (el.Kind == PageElementKind.Illustration)
                {
                    BitmapSource img = GetImage(el.ImageKey);
                    if (img != null)
                    {
                        Rect imgRect = ComputeIllustrationRect(el, img);
                        dc.PushClip(new RectangleGeometry(imgRect, 2.0, 2.0));
                        dc.DrawImage(img, imgRect);
                        dc.Pop();
                    }
                }
            }

            string pageLabel = (pageIndex + 1).ToString();
            FormattedText pft = new FormattedText(
                pageLabel, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, OrnamentTypeface, 10.5, mutedBrush, PixelsPerDip);
            double px = isLeftPage ? padX : (PageWidth - padX - pft.Width);
            dc.DrawText(pft, new Point(px, PageHeight - 28.0));
        }

        private void DrawVerticalColumnElement(DrawingContext dc, PageElement el, Brush inkBrush, Brush mutedBrush, Brush rubyBrush, Pen rulePen)
        {
            if (el.Cells == null || el.Cells.Count == 0) return;

            bool isHeading = el.Kind == PageElementKind.VerticalHeadingColumn;
            bool isSep = el.Kind == PageElementKind.VerticalSeparatorColumn;
            Typeface tf = isHeading ? _headingTypeface : _bodyTypeface;
            Brush fg = isSep ? mutedBrush : inkBrush;
            double fs = el.FontSize;

            if (isHeading)
            {
                double rx = el.X + fs * 0.78;
                dc.DrawLine(rulePen, new Point(rx, el.Y + 2.0), new Point(rx, Math.Min(el.Y + el.Height, el.Y + 60.0)));
            }

            for (int i = 0; i < el.Cells.Count; i++)
            {
                VerticalCell cell = el.Cells[i];
                if (cell.Kind == VerticalTokenKind.BlankSpace || string.IsNullOrEmpty(cell.Text)) continue;

                if (cell.Kind == VerticalTokenKind.CornerPunct)
                {
                    FormattedText ft = new FormattedText(
                        cell.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, fs, fg, PixelsPerDip);
                    double dx = el.X - ft.Width * 0.5 + fs * 0.34;
                    double dy = cell.Y - fs * 0.30;
                    dc.DrawText(ft, new Point(dx, dy));
                }
                else if (cell.Kind == VerticalTokenKind.TateChuYoko)
                {
                    FormattedText ft = new FormattedText(
                        cell.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, fs * 0.72, fg, PixelsPerDip);
                    double dx = el.X - ft.WidthIncludingTrailingWhitespace * 0.5;
                    double dy = cell.Y + (cell.CellSize - ft.Height) * 0.5;
                    dc.DrawText(ft, new Point(dx, dy));
                }
                else if (cell.Kind == VerticalTokenKind.RotatedRun)
                {
                    FormattedText ft = new FormattedText(
                        cell.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, fs * 0.88, fg, PixelsPerDip);
                    double midY = cell.Y + cell.CellSize * 0.5;
                    dc.PushTransform(new RotateTransform(90.0, el.X, midY));
                    dc.DrawText(ft, new Point(el.X - ft.WidthIncludingTrailingWhitespace * 0.5, midY - ft.Height * 0.5));
                    dc.Pop();
                }
                else
                {
                    FormattedText ft = new FormattedText(
                        cell.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, fs, fg, PixelsPerDip);
                    double dx = el.X - ft.Width * 0.5;
                    double dy = cell.Y + (cell.CellSize - ft.Height) * 0.5;
                    dc.DrawText(ft, new Point(dx, dy));
                }
            }

            if (el.Rubies != null)
            {
                double rfs = fs * 0.5;
                foreach (RubyMark rm in el.Rubies)
                {
                    int n = rm.Text.Length;
                    if (n == 0) continue;
                    double step = Math.Max(rfs * 1.04, Math.Min(rm.Extent / n, rfs * 2.4));
                    double total = step * n;
                    double y = rm.Y + (rm.Extent - total) * 0.5;
                    for (int k = 0; k < n; k++)
                    {
                        FormattedText rft = new FormattedText(
                            MapVerticalGlyph(rm.Text[k]), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, rfs, rubyBrush, PixelsPerDip);
                        dc.DrawText(rft, new Point(rm.X - rft.Width * 0.5, y + (step - rft.Height) * 0.5));
                        y += step;
                    }
                }
            }
        }

        public BitmapSource RenderPageToBitmap(int pageIndex, ReaderTheme theme, bool isLeftPage, double supersample)
        {
            double s = Math.Max(1.5, supersample);
            int pxW = Math.Max(64, (int)Math.Ceiling(PageWidth * s));
            int pxH = Math.Max(64, (int)Math.Ceiling(PageHeight * s));

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                DrawPage(dc, pageIndex, theme, isLeftPage, true);
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, 96 * s, 96 * s, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        #endregion
    }
}
