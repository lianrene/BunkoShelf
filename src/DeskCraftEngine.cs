using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BunkoShelf
{
    #region 1. Zero-Spoiler Term & Character Recall Engine (绝不剧透 · 已读回溯索引)

    public class RecallOccurrence
    {
        public int ChapterIndex;
        public string ChapterTitle;
        public int BlockIndex;
        public int CharOffset;
        public string Snippet;
        public bool IsFirstAppearance;
    }

    public class RecallReport
    {
        public string Term;
        public int ReadHitsCount;
        public int BlockedFutureCount;
        public List<RecallOccurrence> Occurrences;

        public RecallReport()
        {
            Term = string.Empty;
            Occurrences = new List<RecallOccurrence>();
        }
    }

    public static class SpoilerSafeRecallEngine
    {
        /// <summary>
        /// Searches strictly up to and including currentLimit so future chapters NEVER leak spoilers.
        /// Counts unread mentions separately to reassure the reader that the spoiler shield is active.
        /// </summary>
        public static RecallReport Build(ParsedEpub epub, string query, ReadingAnchor currentLimit, int scriptMode, int maxResults)
        {
            RecallReport rep = new RecallReport { Term = (query ?? string.Empty).Trim() };
            if (epub == null || epub.Chapters == null || string.IsNullOrEmpty(rep.Term)) return rep;

            string q = scriptMode == 0 ? rep.Term : ChineseScriptConverter.Convert(rep.Term, scriptMode);
            if (string.IsNullOrEmpty(q)) return rep;

            for (int c = 0; c < epub.Chapters.Count; c++)
            {
                ChapterData ch = epub.Chapters[c];
                string chTitle = scriptMode == 0 ? ch.Title : ChineseScriptConverter.Convert(ch.Title ?? string.Empty, scriptMode);

                for (int b = 0; b < ch.Blocks.Count; b++)
                {
                    ContentBlock blk = ch.Blocks[b];
                    if (blk.Type == ContentBlockType.Illustration || blk.Type == ContentBlockType.Separator || string.IsNullOrEmpty(blk.Text)) continue;

                    string plain = RubyText.Strip(blk.Text).Replace('\n', ' ');
                    if (scriptMode != 0) plain = ChineseScriptConverter.Convert(plain, scriptMode);

                    int pos = 0;
                    while (pos < plain.Length)
                    {
                        int hit = plain.IndexOf(q, pos, StringComparison.OrdinalIgnoreCase);
                        if (hit < 0) break;

                        ReadingAnchor hitAnchor = new ReadingAnchor(c, b, hit);
                        if (hitAnchor.CompareTo(currentLimit) <= 0)
                        {
                            rep.ReadHitsCount++;
                            if (rep.Occurrences.Count < maxResults)
                            {
                                int s0 = Math.Max(0, hit - 24);
                                int sLen = Math.Min(plain.Length - s0, q.Length + 66);
                                string snip = (s0 > 0 ? "…" : "") + plain.Substring(s0, sLen).Trim() + (s0 + sLen < plain.Length ? "…" : "");
                                rep.Occurrences.Add(new RecallOccurrence
                                {
                                    ChapterIndex = c,
                                    ChapterTitle = string.IsNullOrEmpty(chTitle) ? string.Format("第 {0} 章", c + 1) : chTitle,
                                    BlockIndex = b,
                                    CharOffset = hit,
                                    Snippet = snip,
                                    IsFirstAppearance = (rep.ReadHitsCount == 1)
                                });
                            }
                        }
                        else
                        {
                            rep.BlockedFutureCount++;
                        }

                        pos = hit + q.Length;
                    }
                }
            }

            return rep;
        }
    }

    #endregion

    #region 2. Tactile Washi Excerpt Postcard & Vermilion Seal Renderer (书摘明信片 & 朱砂藏书印)

    public static class ExcerptPostcardRenderer
    {
        private static readonly Typeface SerifBold = new Typeface(
            new FontFamily("Noto Serif SC, STZhongsong, SimSun"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface SerifBody = new Typeface(
            new FontFamily("Noto Serif SC, STSong, SimSun"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface UiMeta = new Typeface(
            new FontFamily("Segoe UI Variable Text, Noto Sans SC"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface GeorgiaItalic = new Typeface(
            new FontFamily("Georgia, Palatino Linotype"), FontStyles.Italic, FontWeights.Normal, FontStretches.Normal);

        /// <summary>
        /// Draws an authentic square cinnabar-red carved seal (朱砂藏书印 / 阅毕章) cleanly in vector + stone texture.
        /// </summary>
        public static void DrawVermilionSeal(DrawingContext dc, Rect bounds, string sealText, bool solidCarved)
        {
            string txt = string.IsNullOrWhiteSpace(sealText) ? "藏书" : sealText.Trim();
            if (txt.Length > 4) txt = txt.Substring(0, 4);

            Color vermilion = Color.FromArgb(220, 168, 56, 44);
            Color paperCream = Color.FromRgb(251, 248, 242);

            if (solidCarved)
            {
                dc.DrawRoundedRectangle(ColorUtil.FrozenBrush(vermilion), null, bounds, 3.0, 3.0);
                Rect inner = bounds;
                inner.Inflate(-2.5, -2.5);
                Pen innerPen = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(170, 251, 248, 242)), 1.0);
                innerPen.Freeze();
                dc.DrawRoundedRectangle(null, innerPen, inner, 1.5, 1.5);
            }
            else
            {
                Pen outerPen = new Pen(ColorUtil.FrozenBrush(vermilion), Math.Max(1.4, bounds.Width * 0.048));
                outerPen.Freeze();
                dc.DrawRoundedRectangle(ColorUtil.FrozenBrush(Color.FromArgb(14, 168, 56, 44)), outerPen, bounds, 2.5, 2.5);
            }

            Brush fg = ColorUtil.FrozenBrush(solidCarved ? paperCream : vermilion);
            if (txt.Length <= 2)
            {
                // Classic 1-column vertical 2-char seal (e.g. 阅 / 毕) with symmetric optical margins
                double fs = bounds.Width * (txt.Length == 1 ? 0.52 : 0.325);
                if (txt.Length == 1)
                {
                    FormattedText ft = new FormattedText(txt[0].ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, SerifBold, fs, fg, 1.0);
                    dc.DrawText(ft, new Point(bounds.X + (bounds.Width - ft.Width) * 0.5, bounds.Y + (bounds.Height - ft.Height) * 0.5));
                }
                else
                {
                    FormattedText ft0 = new FormattedText(txt[0].ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, SerifBold, fs, fg, 1.0);
                    FormattedText ft1 = new FormattedText(txt[1].ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, SerifBold, fs, fg, 1.0);
                    double gap = -bounds.Height * 0.04;
                    double totalH = ft0.Height + ft1.Height + gap;
                    double startY = bounds.Y + (bounds.Height - totalH) * 0.5;
                    dc.DrawText(ft0, new Point(bounds.X + (bounds.Width - ft0.Width) * 0.5, startY));
                    dc.DrawText(ft1, new Point(bounds.X + (bounds.Width - ft1.Width) * 0.5, startY + ft0.Height + gap));
                }
            }
            else
            {
                // Classic 2x2 Chinese seal order: top-right, bottom-right, top-left, bottom-left
                double fs = bounds.Width * 0.285;
                double padX = bounds.Width * 0.14;
                double padY = bounds.Height * 0.11;
                double colW = (bounds.Width - padX * 2.0) * 0.5;
                double rowH = (bounds.Height - padY * 2.0) * 0.5;
                double[] cols = new[] { bounds.X + padX + colW, bounds.X + padX + colW, bounds.X + padX, bounds.X + padX };
                double[] rows = new[] { bounds.Y + padY, bounds.Y + padY + rowH, bounds.Y + padY, bounds.Y + padY + rowH };
                for (int i = 0; i < Math.Min(4, txt.Length); i++)
                {
                    FormattedText ft = new FormattedText(txt[i].ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, SerifBold, fs, fg, 1.0);
                    dc.DrawText(ft, new Point(cols[i] + (colW - ft.Width) * 0.5, rows[i] + (rowH - ft.Height) * 0.5));
                }
            }
        }

        /// <summary>
        /// Renders a shareable 1080x1440 Washi literary excerpt postcard matching the book's physical spine &amp; obi palette.
        /// </summary>
        public static BitmapSource RenderPostcard(BookItem book, HighlightEntry hl, string ownerSealName, bool darkCard)
        {
            const int pxW = 1080;
            const int pxH = 1440;
            Color paper = darkCard ? Color.FromRgb(26, 28, 32) : Color.FromRgb(248, 245, 238);
            Color ink = darkCard ? Color.FromRgb(220, 217, 209) : Color.FromRgb(34, 32, 29);
            Color muted = darkCard ? Color.FromRgb(142, 144, 152) : Color.FromRgb(118, 112, 103);
            Color spineBg = ColorUtil.ParseHex(book != null ? book.SpineBgHex : "#2E4057", Color.FromRgb(46, 64, 87));
            Color accent = ColorUtil.ParseHex(book != null ? book.SpineAccentHex : "#9E5A3C", Color.FromRgb(158, 90, 60));
            if (ColorUtil.RelativeLuminance(accent) > 0.78 && !darkCard) accent = Color.FromRgb(158, 90, 60);

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                // 1. Washi paper base + fine mineral grain
                dc.DrawRectangle(ColorUtil.FrozenBrush(paper), null, new Rect(0, 0, pxW, pxH));
                dc.DrawRectangle(BookTextureFactory.GetPaperGrainBrush(darkCard), null, new Rect(0, 0, pxW, pxH));

                // 2. Refined double architectural frame
                Pen framePen = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(darkCard ? (byte)42 : (byte)55, muted.R, muted.G, muted.B)), 1.5);
                framePen.Freeze();
                dc.DrawRectangle(null, framePen, new Rect(52, 52, pxW - 104, pxH - 104));

                // Subtle top color ribbon referencing the book's spine cloth
                dc.DrawRectangle(ColorUtil.FrozenBrush(spineBg), null, new Rect(52, 52, pxW - 104, 10));

                // 3. Top micro-label (BunkoShelf Excerpt Card + date)
                string dateStr = DateTime.Now.ToString("yyyy · MM · dd", CultureInfo.InvariantCulture);
                FormattedText topLeft = new FormattedText("EXCERPT  ·  轻书柜案头笺", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiMeta, 20, ColorUtil.FrozenBrush(muted), 1.0);
                FormattedText topRight = new FormattedText(dateStr, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, GeorgiaItalic, 21, ColorUtil.FrozenBrush(muted), 1.0);
                dc.DrawText(topLeft, new Point(108, 112));
                dc.DrawText(topRight, new Point(pxW - 108 - topRight.Width, 110));

                // Opening decorative fleuron
                FormattedText quoteGlyph = new FormattedText("“", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, GeorgiaItalic, 92, ColorUtil.FrozenBrush(Color.FromArgb(145, accent.R, accent.G, accent.B)), 1.0);
                dc.DrawText(quoteGlyph, new Point(100, 198));

                // 4. Main Excerpt Quote (scaled cleanly for short vs long quotes)
                string quote = (hl != null && !string.IsNullOrWhiteSpace(hl.Quote)) ? hl.Quote.Trim() : "在字句停顿之处，留下一枚安静的折痕。";
                double qFont = quote.Length <= 50 ? 44.0 : (quote.Length <= 115 ? 36.0 : 30.0);
                FormattedText quoteFt = new FormattedText(quote, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, SerifBody, qFont, ColorUtil.FrozenBrush(ink), 1.0);
                quoteFt.MaxTextWidth = pxW - 216;
                quoteFt.LineHeight = qFont * 1.72;
                double qY = 292.0;
                dc.DrawText(quoteFt, new Point(108, qY));

                double cursorY = qY + quoteFt.Height + 56.0;

                // 5. Personal Annotation Note (if present)
                if (hl != null && !string.IsNullOrWhiteSpace(hl.Note))
                {
                    Pen accentRule = new Pen(ColorUtil.FrozenBrush(accent), 3.0);
                    accentRule.Freeze();
                    double noteMaxH = Math.Max(120, 1030 - cursorY);
                    FormattedText noteFt = new FormattedText(hl.Note.Trim(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiMeta, 26.0, ColorUtil.FrozenBrush(muted), 1.0);
                    noteFt.MaxTextWidth = pxW - 252;
                    noteFt.MaxTextHeight = noteMaxH;
                    noteFt.LineHeight = 42.0;
                    dc.DrawLine(accentRule, new Point(110, cursorY + 4), new Point(110, cursorY + noteFt.Height - 4));
                    dc.DrawText(noteFt, new Point(136, cursorY));
                }

                // 6. Bottom Obi Footer Strip (echoing physical book obi band!)
                double obiY = pxH - 310;
                Color obiFill = darkCard ? Color.FromRgb(34, 36, 42) : Color.FromRgb(241, 236, 226);
                dc.DrawRectangle(ColorUtil.FrozenBrush(obiFill), null, new Rect(54, obiY, pxW - 108, 256));
                dc.DrawLine(framePen, new Point(54, obiY), new Point(pxW - 54, obiY));

                // Book title + author + chapter
                string titleStr = book != null ? ("《" + book.Title + "》") : "《轻书柜藏书》";
                FormattedText titleFt = new FormattedText(titleStr, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, SerifBold, 34, ColorUtil.FrozenBrush(ink), 1.0);
                titleFt.MaxTextWidth = pxW - 310;
                titleFt.MaxLineCount = 1;
                dc.DrawText(titleFt, new Point(92, obiY + 52));

                string metaLine = string.Format("{0} 著{1}",
                    book != null && !string.IsNullOrWhiteSpace(book.Author) ? book.Author : "佚名",
                    hl != null && !string.IsNullOrWhiteSpace(hl.ChapterTitle) ? ("  ·  " + hl.ChapterTitle) : "");
                FormattedText metaFt = new FormattedText(metaLine, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiMeta, 22, ColorUtil.FrozenBrush(muted), 1.0);
                metaFt.MaxTextWidth = pxW - 310;
                metaFt.MaxLineCount = 1;
                dc.DrawText(metaFt, new Point(108, obiY + 114));

                if (book != null && !string.IsNullOrWhiteSpace(book.ObiQuote))
                {
                    FormattedText obiFt = new FormattedText("“" + book.ObiQuote.Trim() + "”", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, SerifBody, 20, ColorUtil.FrozenBrush(accent), 1.0);
                    obiFt.MaxTextWidth = pxW - 310;
                    obiFt.MaxLineCount = 1;
                    dc.DrawText(obiFt, new Point(108, obiY + 166));
                }

                // Carved Vermilion Ex Libris Seal in bottom-right corner
                string sealLabel = (book != null && book.IsFinished) ? "阅毕" : (string.IsNullOrWhiteSpace(ownerSealName) ? "藏书" : ownerSealName);
                DrawVermilionSeal(dc, new Rect(pxW - 188, obiY + 78, 84, 84), sealLabel, true);
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }
    }

    #endregion

    #region 3. Zero-Dependency Procedural Study Audio Engine (翻页纸声 & 细雨/书斋白噪音)

    public sealed class StudyAudioEngine : IDisposable
    {
        private const uint SndAsync = 0x0001;
        private const uint SndNoDefault = 0x0002;
        private const uint SndMemory = 0x0004;

        [DllImport("winmm.dll", SetLastError = true)]
        private static extern bool PlaySound(byte[] pszSound, IntPtr hmod, uint fdwSound);

        private byte[] _pageTurnWav;
        private byte[] _dogEarWav;
        private byte[] _sealStampWav;
        private SoundPlayer _ambientPlayer;
        private MemoryStream _ambientStream;
        private int _mode; // 0=silent, 1=page sound only, 2=rain + page, 3=warm study + page

        public int Mode { get { return _mode; } }

        public void SetMode(int mode)
        {
            _mode = Math.Max(0, Math.Min(3, mode));
            StopAmbient();
            if (_mode == 2) StartAmbientLoop(BuildRainLoopWav());
            else if (_mode == 3) StartAmbientLoop(BuildWarmStudyLoopWav());
        }

        public void PlayPageTurn()
        {
            if (_mode == 0) return;
            try
            {
                if (_pageTurnWav == null) _pageTurnWav = BuildPaperRustleWav(0.24, 16, 0.22);
                // If looping ambient SoundPlayer is active, PlaySound would interrupt SoundPlayer on same process —
                // only fire PlaySound when ambient loop is not active so rain stays seamless!
                if (_ambientPlayer == null) PlaySound(_pageTurnWav, IntPtr.Zero, SndMemory | SndAsync | SndNoDefault);
            }
            catch { }
        }

        public void PlayDogEarCrease()
        {
            if (_mode == 0 || _ambientPlayer != null) return;
            try
            {
                if (_dogEarWav == null) _dogEarWav = BuildPaperRustleWav(0.14, 9, 0.26);
                PlaySound(_dogEarWav, IntPtr.Zero, SndMemory | SndAsync | SndNoDefault);
            }
            catch { }
        }

        public void PlaySealStamp()
        {
            if (_mode == 0 || _ambientPlayer != null) return;
            try
            {
                if (_sealStampWav == null) _sealStampWav = BuildStoneStampWav();
                PlaySound(_sealStampWav, IntPtr.Zero, SndMemory | SndAsync | SndNoDefault);
            }
            catch { }
        }

        private void StartAmbientLoop(byte[] wav)
        {
            try
            {
                _ambientStream = new MemoryStream(wav);
                _ambientPlayer = new SoundPlayer(_ambientStream);
                _ambientPlayer.PlayLooping();
            }
            catch
            {
                StopAmbient();
            }
        }

        public void StopAmbient()
        {
            if (_ambientPlayer != null)
            {
                try { _ambientPlayer.Stop(); _ambientPlayer.Dispose(); } catch { }
                _ambientPlayer = null;
            }
            if (_ambientStream != null)
            {
                try { _ambientStream.Dispose(); } catch { }
                _ambientStream = null;
            }
        }

        private static byte[] BuildPaperRustleWav(double durSec, int smoothTaps, double volume)
        {
            const int sr = 22050;
            int n = (int)(sr * durSec);
            short[] pcm = new short[n];
            Random rnd = new Random(1337);
            double[] raw = new double[n];
            for (int i = 0; i < n; i++) raw[i] = rnd.NextDouble() * 2.0 - 1.0;

            for (int i = 0; i < n; i++)
            {
                // Band-shaped papery rustle (difference of two moving averages)
                double fast = 0, slow = 0;
                int c1 = Math.Min(smoothTaps, i + 1);
                int c2 = Math.Min(smoothTaps * 3, i + 1);
                for (int k = 0; k < c1; k++) fast += raw[i - k];
                for (int k = 0; k < c2; k++) slow += raw[i - k];
                double val = (fast / c1) - (slow / c2) * 0.85;
                double t = (double)i / n;
                double env = Math.Sin(t * Math.PI) * Math.Pow(1.0 - t, 0.55);
                pcm[i] = (short)Math.Max(-32000, Math.Min(32000, (int)(val * env * volume * 32767.0)));
            }
            return EncodeMonoWav(pcm, sr);
        }

        private static byte[] BuildStoneStampWav()
        {
            const int sr = 22050;
            int n = (int)(sr * 0.16);
            short[] pcm = new short[n];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / sr;
                double thud = Math.Sin(2.0 * Math.PI * (145.0 - t * 280.0) * t) * Math.Exp(-t / 0.028);
                pcm[i] = (short)Math.Max(-32000, Math.Min(32000, (int)(thud * 0.35 * 32767.0)));
            }
            return EncodeMonoWav(pcm, sr);
        }

        private static byte[] BuildRainLoopWav()
        {
            const int sr = 22050;
            int n = sr * 4; // 4-second seamless crossfaded gentle window rain
            double[] buf = new double[n];
            Random rnd = new Random(4096);
            double lp1 = 0, lp2 = 0;
            for (int i = 0; i < n; i++)
            {
                double w = rnd.NextDouble() * 2.0 - 1.0;
                lp1 = lp1 * 0.86 + w * 0.14;
                lp2 = lp2 * 0.965 + lp1 * 0.035;
                double drop = (rnd.NextDouble() < 0.0014) ? (rnd.NextDouble() * 0.25) : 0.0;
                buf[i] = (lp1 * 0.55 + lp2 * 0.95 + drop) * 0.16;
            }
            return CrossfadeAndEncode(buf, sr);
        }

        private static byte[] BuildWarmStudyLoopWav()
        {
            const int sr = 22050;
            int n = sr * 4; // Ultra-soft warm brown-noise hearth ambience
            double[] buf = new double[n];
            Random rnd = new Random(8192);
            double lp = 0;
            for (int i = 0; i < n; i++)
            {
                double w = rnd.NextDouble() * 2.0 - 1.0;
                lp = lp * 0.978 + w * 0.022;
                double breathe = 0.82 + 0.18 * Math.Sin(2.0 * Math.PI * i / n);
                buf[i] = lp * breathe * 0.24;
            }
            return CrossfadeAndEncode(buf, sr);
        }

        private static byte[] CrossfadeAndEncode(double[] buf, int sr)
        {
            int n = buf.Length;
            int xf = sr / 4;
            short[] pcm = new short[n - xf];
            for (int i = 0; i < pcm.Length; i++)
            {
                double v = buf[i];
                if (i < xf)
                {
                    double a = (double)i / xf;
                    v = buf[i] * a + buf[n - xf + i] * (1.0 - a);
                }
                pcm[i] = (short)Math.Max(-32000, Math.Min(32000, (int)(v * 32767.0)));
            }
            return EncodeMonoWav(pcm, sr);
        }

        private static byte[] EncodeMonoWav(short[] pcm, int sr)
        {
            int dataLen = pcm.Length * 2;
            using (MemoryStream ms = new MemoryStream(44 + dataLen))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(new[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataLen);
                bw.Write(new[] { 'W', 'A', 'V', 'E' });
                bw.Write(new[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(sr);
                bw.Write(sr * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(new[] { 'd', 'a', 't', 'a' });
                bw.Write(dataLen);
                for (int i = 0; i < pcm.Length; i++) bw.Write(pcm[i]);
                return ms.ToArray();
            }
        }

        public void Dispose()
        {
            StopAmbient();
        }
    }

    #endregion

    #region 4. Series Slipcase Auto-Detection Helper (系列书盒识别)

    public static class SeriesHelper
    {
        private static readonly Regex VolumeSuffixRegex = new Regex(
            @"[\s　\-·_]*?(?:第[零一二三四五六七八九十百0-9０-９]+[卷册冊部集]|[Vv]ol\.?\s*\d+|[Bb]ook\s*\d+|[\(（\[【]?(?:上|中|下|前篇|后篇|後篇|完结篇|完結篇|\d{1,2})[\)）\]】]?)$",
            RegexOptions.Compiled);

        public static string InferSeriesName(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return string.Empty;
            string t = title.Trim();
            Match m = VolumeSuffixRegex.Match(t);
            if (m.Success && m.Index >= 2)
            {
                string prefix = t.Substring(0, m.Index).Trim(' ', '　', '-', '·', ':', '：');
                if (prefix.Length >= 2) return prefix;
            }
            return string.Empty;
        }
    }

    #endregion
}
