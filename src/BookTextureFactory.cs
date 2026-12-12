using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BunkoShelf
{
    public static class BookTextureFactory
    {
        private static readonly Typeface SerifBoldTypeface = new Typeface(
            new FontFamily("Noto Serif SC, STZhongsong, SimSun"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        private static readonly Typeface SerifTypeface = new Typeface(
            new FontFamily("Noto Serif SC, STSong, SimSun"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        private static readonly Typeface LatinSerifTypeface = new Typeface(
            new FontFamily("Georgia, Palatino Linotype, Times New Roman"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        private static readonly Typeface UiTypeface = new Typeface(
            new FontFamily("Segoe UI Variable Text, Noto Sans SC, Microsoft YaHei UI"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        private static ImageBrush _dayGrainBrush;
        private static ImageBrush _nightGrainBrush;

        /// <summary>
        /// Generates a subtle 1.5% monochrome procedural washi paper grain TileBrush
        /// so global mineral canvases never look like flat digital plastic.
        /// </summary>
        public static Brush GetPaperGrainBrush(bool isDark)
        {
            if (isDark && _nightGrainBrush != null) return _nightGrainBrush;
            if (!isDark && _dayGrainBrush != null) return _dayGrainBrush;

            const int size = 128;
            byte[] pixels = new byte[size * size * 4];
            Random rnd = new Random(isDark ? 9187 : 4219);

            for (int i = 0; i < size * size; i++)
            {
                int v = rnd.Next(2) == 0 ? 255 : 0;
                byte a = (byte)(rnd.Next(100) < 42 ? rnd.Next(2, isDark ? 8 : 6) : 0);
                int idx = i * 4;
                pixels[idx] = (byte)v;
                pixels[idx + 1] = (byte)v;
                pixels[idx + 2] = (byte)v;
                pixels[idx + 3] = a;
            }

            BitmapSource bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
            bmp.Freeze();

            ImageBrush tile = new ImageBrush(bmp)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, size, size),
                ViewportUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.None
            };
            tile.Freeze();

            if (isDark) _nightGrainBrush = tile;
            else _dayGrainBrush = tile;
            return tile;
        }

        public static BitmapSource LoadCoverImage(string path, int decodeWidth)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                return DecodeBitmapFromBytes(bytes, decodeWidth);
            }
            catch
            {
                return null;
            }
        }

        public static BitmapSource DecodeBitmapFromBytes(byte[] bytes, int decodeWidth)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Decodes an illustration capping the longer edge to maxDim so huge 4K+ images stay lean in RAM
        /// while remaining razor sharp in the reader and full-screen lightbox.
        /// </summary>
        public static BitmapSource DecodeBitmapCapped(byte[] bytes, int maxDim)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                int origW = 0, origH = 0;
                using (MemoryStream probe = new MemoryStream(bytes))
                {
                    BitmapDecoder dec = BitmapDecoder.Create(probe, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (dec.Frames.Count > 0)
                    {
                        origW = dec.Frames[0].PixelWidth;
                        origH = dec.Frames[0].PixelHeight;
                    }
                }

                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    if (maxDim > 0 && (origW > maxDim || origH > maxDim))
                    {
                        if (origW >= origH) bmp.DecodePixelWidth = maxDim;
                        else bmp.DecodePixelHeight = maxDim;
                    }
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return DecodeBitmapFromBytes(bytes, maxDim);
            }
        }

        /// <summary>
        /// Renders a refined Japanese Bunkobon flat-back spine with full-bleed solid edges (zero white-halo artifact in 3D!)
        /// and 3 curated editorial SpineStyles (0: 经典文库书腰, 1: 典藏双线精装, 2: 现代色标文库).
        /// </summary>
        public static BitmapSource RenderSpineTexture(BookItem book, double widthDip, double heightDip, int catalogNumber, bool for3D)
        {
            double scale = for3D ? 2.5 : 2.0;
            int pxW = Math.Max(40, (int)Math.Ceiling(widthDip * scale));
            int pxH = Math.Max(160, (int)Math.Ceiling(heightDip * scale));

            Color baseCol = ColorUtil.ParseHex(book.SpineBgHex, Color.FromRgb(48, 62, 82));
            Color accentCol = ColorUtil.ParseHex(book.SpineAccentHex, Color.FromRgb(186, 152, 102));
            if (book.IsMissing)
            {
                baseCol = ColorUtil.Lerp(baseCol, Color.FromRgb(128, 124, 118), 0.55);
            }
            bool baseIsLight = ColorUtil.RelativeLuminance(baseCol) > 0.62;
            Color inkCol = baseIsLight ? Color.FromRgb(35, 33, 30) : Color.FromRgb(246, 243, 236);

            int style = ((book.SpineStyle % 3) + 3) % 3;
            bool hasObi = (style != 1); // Style 1 = classic linen clothbound without paper Obi band
            Color obiPaperCol = baseIsLight ? Color.FromRgb(228, 221, 212) : Color.FromRgb(247, 244, 236);
            Color obiInkCol = Color.FromRgb(56, 51, 46);

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                Rect full = new Rect(0, 0, widthDip, heightDip);
                double obiH = Math.Round(heightDip * 0.22);
                double obiTop = heightDip - obiH;

                // 1. Flat-back mineral paper base + subtle cotton fiber grain
                dc.DrawRectangle(ColorUtil.FrozenBrush(baseCol), null, full);
                dc.DrawRectangle(GetPaperGrainBrush(!baseIsLight), null, full);

                LinearGradientBrush softFlatLight = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0),
                    EndPoint = new Point(0.5, 1)
                };
                softFlatLight.GradientStops.Add(new GradientStop(Color.FromArgb(18, 255, 253, 248), 0.0));
                softFlatLight.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 253, 248), 0.14));
                softFlatLight.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.90));
                softFlatLight.GradientStops.Add(new GradientStop(Color.FromArgb(16, 0, 0, 0), 1.0));
                softFlatLight.Freeze();
                dc.DrawRectangle(softFlatLight, null, full);

                // 2. Head ornament per SpineStyle
                double marginX = Math.Max(4.0, widthDip * 0.18);
                Pen headRule = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(125, accentCol.R, accentCol.G, accentCol.B)), 0.8);
                headRule.Freeze();

                if (style == 2)
                {
                    // Modern Bunko: crisp top color accent bar
                    dc.DrawRectangle(ColorUtil.FrozenBrush(Color.FromArgb(180, accentCol.R, accentCol.G, accentCol.B)), null, new Rect(0, 0, widthDip, 5.5));
                }
                else if (style == 1)
                {
                    // Collector Hardcover: double gold/accent rules at head and foot
                    dc.DrawLine(headRule, new Point(marginX, 9.0), new Point(widthDip - marginX, 9.0));
                    dc.DrawLine(headRule, new Point(marginX, 11.8), new Point(widthDip - marginX, 11.8));
                    dc.DrawLine(headRule, new Point(marginX, heightDip - 12.0), new Point(widthDip - marginX, heightDip - 12.0));
                    dc.DrawLine(headRule, new Point(marginX, heightDip - 9.2), new Point(widthDip - marginX, heightDip - 9.2));
                }
                else
                {
                    // Classic Bunko: single delicate hairline
                    dc.DrawLine(headRule, new Point(marginX, 10.0), new Point(widthDip - marginX, 10.0));
                }

                string catCode = book.IsMissing ? "缺失" : string.Format("B-{0:D2}", Math.Max(1, catalogNumber));
                FormattedText catFt = CreateText(catCode, book.IsMissing ? UiTypeface : LatinSerifTypeface, widthDip < 28 ? 6.8 : 7.6,
                    ColorUtil.FrozenBrush(Color.FromArgb(155, inkCol.R, inkCol.G, inkCol.B)));
                dc.DrawText(catFt, new Point((widthDip - catFt.Width) * 0.5, style == 2 ? 10.5 : 14.2));

                // 3. Body: Restrained Noto Serif SC SemiBold vertical title
                double titleTop = 29.0;
                double titleBottom = obiTop - 12.0;
                double availH = Math.Max(60.0, titleBottom - titleTop);

                string rawTitle = (book.Title ?? "无题").Replace(" ", "").Trim();
                string authorClean = (book.Author ?? string.Empty).Replace(" ", "").Trim();
                bool sideAuthor = widthDip >= 46.0 && !string.IsNullOrEmpty(authorClean);
                bool inlineBottomAuthor = !sideAuthor && !string.IsNullOrEmpty(authorClean) && widthDip >= 24.0;

                double maxFontByWidth = Math.Max(9.5, Math.Min(18.0, widthDip * 0.45));
                int effectiveCharCount = rawTitle.Length + (inlineBottomAuthor ? Math.Min(2, authorClean.Length) + 1 : 0);
                double maxFontByHeight = availH / Math.Max(4.0, effectiveCharCount * 1.18);
                double fontSize = Math.Max(9.5, Math.Min(maxFontByWidth, maxFontByHeight));
                double charStep = fontSize * 1.18;

                int maxTitleChars = Math.Max(3, (int)Math.Floor((availH - (inlineBottomAuthor ? fontSize * 2.5 : 0)) / charStep));
                string dispTitle = rawTitle.Length > maxTitleChars
                    ? rawTitle.Substring(0, Math.Max(1, maxTitleChars - 1)) + "…"
                    : rawTitle;

                double titleBlockH = dispTitle.Length * charStep;
                if (inlineBottomAuthor) titleBlockH += fontSize * 2.2;
                double startY = titleTop + Math.Max(0.0, (availH - titleBlockH) * 0.28);
                double titleCenterX = sideAuthor ? (widthDip * 0.58) : (widthDip * 0.50);

                Brush titleBrush = ColorUtil.FrozenBrush(inkCol);

                for (int i = 0; i < dispTitle.Length; i++)
                {
                    char ch = dispTitle[i];
                    string glyph = MapVerticalChar(ch);
                    FormattedText ft = CreateText(glyph, SerifBoldTypeface, fontSize, titleBrush);
                    double cy = startY + i * charStep;
                    bool rot = (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9');
                    if (rot)
                    {
                        dc.PushTransform(new RotateTransform(90, titleCenterX, cy + charStep * 0.44));
                        dc.DrawText(ft, new Point(titleCenterX - ft.Width * 0.5, cy + charStep * 0.44 - ft.Height * 0.5));
                        dc.Pop();
                    }
                    else
                    {
                        dc.DrawText(ft, new Point(titleCenterX - ft.Width * 0.5, cy));
                    }
                }

                Brush authorBrush = ColorUtil.FrozenBrush(Color.FromArgb(185, inkCol.R, inkCol.G, inkCol.B));
                if (sideAuthor)
                {
                    double aFont = Math.Max(8.5, Math.Min(10.5, widthDip * 0.16));
                    double aStep = aFont * 1.22;
                    int aCount = Math.Min(authorClean.Length, 6);
                    double ax = widthDip * 0.25;
                    double ay = titleBottom - aCount * aStep - 4.0;
                    for (int i = 0; i < aCount; i++)
                    {
                        FormattedText aft = CreateText(authorClean[i].ToString(), SerifTypeface, aFont, authorBrush);
                        dc.DrawText(aft, new Point(ax - aft.Width * 0.5, ay + i * aStep));
                    }
                }
                else if (inlineBottomAuthor)
                {
                    double dotY = startY + dispTitle.Length * charStep + 1.0;
                    if (dotY + fontSize * 1.8 < titleBottom)
                    {
                        FormattedText dotFt = CreateText("·", SerifTypeface, fontSize * 0.85,
                            ColorUtil.FrozenBrush(Color.FromArgb(165, accentCol.R, accentCol.G, accentCol.B)));
                        dc.DrawText(dotFt, new Point(titleCenterX - dotFt.Width * 0.5, dotY));

                        double aFont = Math.Max(8.0, fontSize * 0.72);
                        string surname = authorClean.Length > 2 ? authorClean.Substring(0, 2) : authorClean;
                        for (int i = 0; i < surname.Length; i++)
                        {
                            double ay = dotY + fontSize * 0.95 + i * (aFont * 1.16);
                            if (ay + aFont > titleBottom) break;
                            FormattedText aft = CreateText(surname[i].ToString(), SerifTypeface, aFont, authorBrush);
                            dc.DrawText(aft, new Point(titleCenterX - aft.Width * 0.5, ay));
                        }
                    }
                }

                // 4. Foot: Physical Obi Paper Band (styles 0 & 2, or whenever user wrote a custom ObiQuote!)
                bool customObi = !string.IsNullOrWhiteSpace(book.ObiQuote);
                bool showObi = hasObi || customObi;
                if (showObi)
                {
                    LinearGradientBrush obiCast = new LinearGradientBrush
                    {
                        StartPoint = new Point(0.5, 0),
                        EndPoint = new Point(0.5, 1)
                    };
                    obiCast.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0));
                    obiCast.GradientStops.Add(new GradientStop(Color.FromArgb(38, 0, 0, 0), 1.0));
                    obiCast.Freeze();
                    dc.DrawRectangle(obiCast, null, new Rect(0, obiTop - 3.0, widthDip, 3.0));

                    dc.DrawRectangle(ColorUtil.FrozenBrush(obiPaperCol), null, new Rect(0, obiTop, widthDip, obiH));
                    dc.DrawRectangle(GetPaperGrainBrush(false), null, new Rect(0, obiTop, widthDip, obiH));
                    Pen obiRule = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(95, accentCol.R, accentCol.G, accentCol.B)), 0.9);
                    obiRule.Freeze();
                    dc.DrawLine(obiRule, new Point(0, obiTop + 0.5), new Point(widthDip, obiTop + 0.5));
                }
                else
                {
                    dc.DrawLine(headRule, new Point(marginX, obiTop + 2.0), new Point(widthDip - marginX, obiTop + 2.0));
                }

                // Adaptive Obi Typography: custom ObiQuote takes stage when set, else publisher imprint
                string obiText = customObi ? book.ObiQuote.Trim() : (string.IsNullOrWhiteSpace(book.Publisher) ? "轻文库" : book.Publisher.Trim());
                if (obiText.Length > 7) obiText = obiText.Substring(0, 6) + "…";
                double pubAvailH = obiH - (showObi ? 9.0 : 18.0);
                double pubFontByWidth = Math.Max(6.6, Math.Min(9.2, widthDip * 0.30));
                double pubFontByHeight = pubAvailH / Math.Max(1.0, obiText.Length * 1.08);
                double pubFont = Math.Max(6.2, Math.Min(pubFontByWidth, pubFontByHeight));
                double pubStep = pubFont * 1.08;
                double pubTotalH = obiText.Length * pubStep;
                double pubStartY = obiTop + Math.Max(3.5, (obiH - pubTotalH) * 0.48) - (showObi ? 0.0 : 2.0);
                Color obiTextCol = customObi ? Color.FromRgb(158, 72, 50) : (showObi ? obiInkCol : Color.FromArgb(205, inkCol.R, inkCol.G, inkCol.B));
                Brush imprintBrush = ColorUtil.FrozenBrush(obiTextCol);
                for (int i = 0; i < obiText.Length; i++)
                {
                    FormattedText pft = CreateText(obiText[i].ToString(), SerifTypeface, pubFont, imprintBrush);
                    dc.DrawText(pft, new Point(widthDip * 0.5 - pft.Width * 0.5, pubStartY + i * pubStep));
                }

                // 5. Delicate bookmark ribbon OR carved vermilion "阅毕" seal on finished volumes!
                if (book.IsFinished || book.ReadingProgress >= 0.985)
                {
                    double sealS = Math.Max(10.0, Math.Min(13.5, widthDip * 0.36));
                    ExcerptPostcardRenderer.DrawVermilionSeal(dc, new Rect((widthDip - sealS) * 0.5, obiTop - sealS - 5.0, sealS, sealS), "阅毕", true);
                }
                else if (book.ReadingProgress > 0.005)
                {
                    dc.DrawRectangle(ColorUtil.FrozenBrush(Color.FromRgb(158, 74, 62)), null,
                        new Rect(widthDip - 5.5, obiTop - 10.0, 2.5, 11.0));
                }

                // 6. Flat-Back French Groove edge creases
                Pen grooveDark = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(22, 0, 0, 0)), 0.85);
                Pen grooveLight = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(18, 255, 255, 255)), 0.85);
                grooveDark.Freeze();
                grooveLight.Freeze();

                dc.DrawLine(grooveDark, new Point(2.0, 0), new Point(2.0, heightDip));
                dc.DrawLine(grooveLight, new Point(2.9, 0), new Point(2.9, heightDip));
                dc.DrawLine(grooveDark, new Point(widthDip - 2.0, 0), new Point(widthDip - 2.0, heightDip));
                dc.DrawLine(grooveLight, new Point(widthDip - 2.9, 0), new Point(widthDip - 2.9, heightDip));

                Pen borderPen = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(20, 0, 0, 0)), 0.6);
                borderPen.Freeze();
                dc.DrawRectangle(null, borderPen, full);
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        /// <summary>
        /// Renders a full-bleed solid front cover texture (ZERO transparent border padding, eliminating
        /// the dark-mode 3D white halo!) with binding crease placed on the hinge side (left or right).
        /// </summary>
        public static BitmapSource RenderFrontCoverTexture(BookItem book, int pxWidth, int pxHeight, bool creaseOnRight)
        {
            BitmapSource rawCover = LoadCoverImage(book.CoverCachePath, pxWidth);
            Color baseCol = ColorUtil.ParseHex(book.SpineBgHex, Color.FromRgb(48, 62, 82));
            Color accentCol = ColorUtil.ParseHex(book.SpineAccentHex, Color.FromRgb(186, 152, 102));
            bool baseIsLight = ColorUtil.RelativeLuminance(baseCol) > 0.62;
            Color inkCol = baseIsLight ? Color.FromRgb(35, 33, 30) : Color.FromRgb(246, 243, 236);

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                Rect rect = new Rect(0, 0, pxWidth, pxHeight);

                if (rawCover != null)
                {
                    dc.DrawRectangle(ColorUtil.FrozenBrush(baseCol), null, rect);
                    double srcRatio = (double)rawCover.PixelWidth / Math.Max(1, rawCover.PixelHeight);
                    double dstRatio = (double)pxWidth / Math.Max(1, pxHeight);
                    double drawW = pxWidth;
                    double drawH = pxHeight;
                    double drawX = 0;
                    double drawY = 0;

                    if (srcRatio > dstRatio)
                    {
                        drawW = pxHeight * srcRatio;
                        drawX = (pxWidth - drawW) * 0.5;
                    }
                    else
                    {
                        drawH = pxWidth / srcRatio;
                        drawY = (pxHeight - drawH) * 0.5;
                    }

                    dc.PushClip(new RectangleGeometry(rect));
                    dc.DrawImage(rawCover, new Rect(drawX, drawY, drawW, drawH));
                    dc.Pop();
                }
                else
                {
                    double obiH = pxHeight * 0.22;
                    double obiTop = pxHeight - obiH;
                    dc.DrawRectangle(ColorUtil.FrozenBrush(baseCol), null, rect);
                    dc.DrawRectangle(GetPaperGrainBrush(!baseIsLight), null, rect);

                    Pen framePen = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(75, accentCol.R, accentCol.G, accentCol.B)), 1.5);
                    framePen.Freeze();
                    dc.DrawRectangle(null, framePen, new Rect(42, 42, pxWidth - 84, obiTop - 64));

                    FormattedText titleFt = CreateWrappedText(book.Title ?? "未命名轻小说", SerifBoldTypeface, 42,
                        ColorUtil.FrozenBrush(inkCol), pxWidth - 130, TextAlignment.Center);
                    dc.DrawText(titleFt, new Point(65, obiTop * 0.36));

                    FormattedText authorFt = CreateText((book.Author ?? "佚名") + "  著", SerifTypeface, 20,
                        ColorUtil.FrozenBrush(Color.FromArgb(195, inkCol.R, inkCol.G, inkCol.B)));
                    dc.DrawText(authorFt, new Point((pxWidth - authorFt.Width) * 0.5, obiTop * 0.62));

                    dc.DrawRectangle(ColorUtil.FrozenBrush(Color.FromRgb(247, 244, 236)), null, new Rect(0, obiTop, pxWidth, obiH));
                    FormattedText pubFt = CreateText("—  " + (book.Publisher ?? "轻文库") + "  —", SerifTypeface, 16,
                        ColorUtil.FrozenBrush(Color.FromRgb(158, 90, 60)));
                    dc.DrawText(pubFt, new Point((pxWidth - pubFt.Width) * 0.5, obiTop + obiH * 0.45));
                }

                // Custom Physical Paper Obi Band draped across bottom of front cover when user writes ObiQuote!
                if (!string.IsNullOrWhiteSpace(book.ObiQuote))
                {
                    double bandH = pxHeight * 0.175;
                    double bandTop = pxHeight - bandH;
                    LinearGradientBrush cast = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
                    cast.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0));
                    cast.GradientStops.Add(new GradientStop(Color.FromArgb(52, 0, 0, 0), 1.0));
                    cast.Freeze();
                    dc.DrawRectangle(cast, null, new Rect(0, bandTop - 14, pxWidth, 14));

                    dc.DrawRectangle(ColorUtil.FrozenBrush(Color.FromRgb(248, 245, 237)), null, new Rect(0, bandTop, pxWidth, bandH));
                    dc.DrawRectangle(GetPaperGrainBrush(false), null, new Rect(0, bandTop, pxWidth, bandH));
                    Pen topRule = new Pen(ColorUtil.FrozenBrush(Color.FromRgb(158, 90, 60)), 2.2);
                    topRule.Freeze();
                    dc.DrawLine(topRule, new Point(0, bandTop + 1), new Point(pxWidth, bandTop + 1));

                    string quote = book.ObiQuote.Trim();
                    FormattedText qFt = CreateWrappedText("「" + quote + "」", SerifBoldTypeface, quote.Length > 14 ? 22 : 27,
                        ColorUtil.FrozenBrush(Color.FromRgb(40, 36, 32)), pxWidth - 110, TextAlignment.Center);
                    dc.DrawText(qFt, new Point(55, bandTop + Math.Max(22, (bandH - qFt.Height) * 0.44)));

                    FormattedText subPub = CreateText((book.Publisher ?? "轻文库") + (string.IsNullOrWhiteSpace(book.SeriesName) ? "" : ("  ·  " + book.SeriesName)),
                        UiTypeface, 13.5, ColorUtil.FrozenBrush(Color.FromRgb(158, 90, 60)));
                    dc.DrawText(subPub, new Point((pxWidth - subPub.Width) * 0.5, bandTop + bandH - 36));
                }

                // Subtle French Groove crease along hinge edge
                double cx1 = creaseOnRight ? (pxWidth - 16.0) : 16.0;
                double cx2 = creaseOnRight ? (pxWidth - 18.0) : 18.0;
                Pen cd = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(26, 0, 0, 0)), 1.5);
                Pen cl = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(22, 255, 255, 255)), 1.2);
                cd.Freeze();
                cl.Freeze();
                dc.DrawLine(cd, new Point(cx1, 0), new Point(cx1, pxHeight));
                dc.DrawLine(cl, new Point(cx2, 0), new Point(cx2, pxHeight));
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxWidth, pxHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static BitmapSource RenderBackCoverTexture(BookItem book, int pxWidth, int pxHeight)
        {
            Color baseCol = ColorUtil.ParseHex(book.SpineBgHex, Color.FromRgb(48, 62, 82));
            Color accentCol = ColorUtil.ParseHex(book.SpineAccentHex, Color.FromRgb(186, 152, 102));
            bool baseIsLight = ColorUtil.RelativeLuminance(baseCol) > 0.62;
            Color inkCol = baseIsLight ? Color.FromRgb(35, 33, 30) : Color.FromRgb(246, 243, 236);

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                Rect rect = new Rect(0, 0, pxWidth, pxHeight);
                double obiH = pxHeight * 0.22;
                double obiTop = pxHeight - obiH;

                dc.DrawRectangle(ColorUtil.FrozenBrush(ColorUtil.Darken(baseCol, 0.05)), null, rect);
                dc.DrawRectangle(GetPaperGrainBrush(!baseIsLight), null, rect);

                Pen framePen = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(55, accentCol.R, accentCol.G, accentCol.B)), 1.2);
                framePen.Freeze();
                dc.DrawRectangle(null, framePen, new Rect(40, 40, pxWidth - 80, obiTop - 60));

                string desc = string.IsNullOrWhiteSpace(book.Description)
                    ? string.Format("{0} · {1}", book.Title, book.Author)
                    : book.Description;
                if (desc.Length > 130) desc = desc.Substring(0, 128) + "…";

                FormattedText ftDesc = CreateWrappedText(desc, SerifTypeface, 19,
                    ColorUtil.FrozenBrush(Color.FromArgb(205, inkCol.R, inkCol.G, inkCol.B)),
                    pxWidth - 140, TextAlignment.Left);
                dc.DrawText(ftDesc, new Point(70, obiTop * 0.34));

                dc.DrawRectangle(ColorUtil.FrozenBrush(Color.FromRgb(247, 244, 236)), null, new Rect(0, obiTop, pxWidth, obiH));
                string meta = string.Format("{0}   ·   约 {1} 页   ·   纸厚 {2:F1} mm",
                    book.Publisher, book.PageCount, book.ComputePhysicalThicknessMm());
                FormattedText ftMeta = CreateText(meta, UiTypeface, 14,
                    ColorUtil.FrozenBrush(Color.FromRgb(110, 102, 94)));
                dc.DrawText(ftMeta, new Point(66, obiTop + obiH * 0.44));
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxWidth, pxHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static BitmapSource RenderPageEdgeTexture(int pageCount, bool verticalLines)
        {
            int w = verticalLines ? 192 : 256;
            int h = verticalLines ? 256 : 192;

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(ColorUtil.FrozenBrush(Color.FromRgb(245, 240, 230)), null, new Rect(0, 0, w, h));

                int lines = Math.Max(48, Math.Min(150, pageCount / 3));
                Random rnd = new Random(pageCount * 31 + 7);
                if (verticalLines)
                {
                    double step = (double)w / lines;
                    for (int i = 0; i < lines; i++)
                    {
                        byte alpha = (byte)rnd.Next(8, 22);
                        double x = i * step;
                        Pen p = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(alpha, 138, 124, 104)), 0.75);
                        p.Freeze();
                        dc.DrawLine(p, new Point(x, 0), new Point(x, h));
                    }
                    LinearGradientBrush edge = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                    edge.GradientStops.Add(new GradientStop(Color.FromArgb(30, 88, 76, 62), 0.0));
                    edge.GradientStops.Add(new GradientStop(Color.FromArgb(0, 88, 76, 62), 0.10));
                    edge.GradientStops.Add(new GradientStop(Color.FromArgb(0, 88, 76, 62), 0.90));
                    edge.GradientStops.Add(new GradientStop(Color.FromArgb(30, 88, 76, 62), 1.0));
                    edge.Freeze();
                    dc.DrawRectangle(edge, null, new Rect(0, 0, w, h));
                }
                else
                {
                    double step = (double)h / lines;
                    for (int i = 0; i < lines; i++)
                    {
                        byte alpha = (byte)rnd.Next(8, 22);
                        double y = i * step;
                        Pen p = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(alpha, 138, 124, 104)), 0.75);
                        p.Freeze();
                        dc.DrawLine(p, new Point(0, y), new Point(w, y));
                    }
                    LinearGradientBrush edge = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
                    edge.GradientStops.Add(new GradientStop(Color.FromArgb(30, 88, 76, 62), 0.0));
                    edge.GradientStops.Add(new GradientStop(Color.FromArgb(0, 88, 76, 62), 0.12));
                    edge.GradientStops.Add(new GradientStop(Color.FromArgb(0, 88, 76, 62), 0.88));
                    edge.GradientStops.Add(new GradientStop(Color.FromArgb(30, 88, 76, 62), 1.0));
                    edge.Freeze();
                    dc.DrawRectangle(edge, null, new Rect(0, 0, w, h));
                }
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static BitmapSource RenderInnerEndpaperTexture(BookItem book, ReaderTheme theme, int pxW, int pxH, bool hingeOnLeft)
        {
            Color paper = theme == ReaderTheme.QuietNight
                ? Color.FromRgb(27, 29, 34)
                : (theme == ReaderTheme.PaperWhite ? Color.FromRgb(248, 245, 238) : Color.FromRgb(239, 231, 218));
            Color muted = GetMutedColor(theme);

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(ColorUtil.FrozenBrush(paper), null, new Rect(0, 0, pxW, pxH));
                dc.DrawRectangle(GetPaperGrainBrush(theme == ReaderTheme.QuietNight), null, new Rect(0, 0, pxW, pxH));

                Pen border = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(34, muted.R, muted.G, muted.B)), 1.0);
                border.Freeze();
                dc.DrawRectangle(null, border, new Rect(38, 38, pxW - 76, pxH - 76));

                LinearGradientBrush gutter = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                if (hingeOnLeft)
                {
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(36, 0, 0, 0), 0.0));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.14));
                }
                else
                {
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.86));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(36, 0, 0, 0), 1.0));
                }
                gutter.Freeze();
                dc.DrawRectangle(gutter, null, new Rect(0, 0, pxW, pxH));
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static BitmapSource RenderAppIcon()
        {
            const int sz = 64;
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRoundedRectangle(ColorUtil.FrozenBrush(Color.FromRgb(35, 33, 30)),
                    new Pen(ColorUtil.FrozenBrush(Color.FromRgb(158, 90, 60)), 1.5),
                    new Rect(3, 3, sz - 6, sz - 6), 10, 10);

                dc.DrawRoundedRectangle(ColorUtil.FrozenBrush(Color.FromRgb(247, 244, 236)), null,
                    new Rect(19, 13, 26, 38), 2, 2);
                dc.DrawRectangle(ColorUtil.FrozenBrush(Color.FromRgb(158, 90, 60)), null,
                    new Rect(37, 13, 3.5, 14));
                dc.DrawLine(new Pen(ColorUtil.FrozenBrush(Color.FromRgb(185, 178, 166)), 1.0),
                    new Point(24, 13), new Point(24, 51));
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(sz, sz, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static BitmapSource RenderTitlePageTexture(BookItem book, ReaderTheme theme, int pxW, int pxH, bool verticalBunko)
        {
            return RenderTitlePageTexture(book, theme, pxW, pxH, verticalBunko, "藏书");
        }

        public static BitmapSource RenderTitlePageTexture(BookItem book, ReaderTheme theme, int pxW, int pxH, bool verticalBunko, string ownerSealName)
        {
            Color paper = GetPaperColor(theme);
            Color ink = GetInkColor(theme);
            Color muted = GetMutedColor(theme);

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(ColorUtil.FrozenBrush(paper), null, new Rect(0, 0, pxW, pxH));
                dc.DrawRectangle(GetPaperGrainBrush(theme == ReaderTheme.QuietNight), null, new Rect(0, 0, pxW, pxH));

                LinearGradientBrush gutter = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                byte maxG = theme == ReaderTheme.QuietNight ? (byte)46 : (byte)20;
                if (verticalBunko)
                {
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.89));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(maxG, 0, 0, 0), 1.0));
                }
                else
                {
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(maxG, 0, 0, 0), 0.0));
                    gutter.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.11));
                }
                gutter.Freeze();
                dc.DrawRectangle(gutter, null, new Rect(0, 0, pxW, pxH));

                if (verticalBunko)
                {
                    Pen framePen = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(42, muted.R, muted.G, muted.B)), 1.0);
                    framePen.Freeze();
                    dc.DrawRectangle(null, framePen, new Rect(48, 52, pxW - 96, pxH - 104));

                    string t = (book.Title ?? "未命名").Replace(" ", "");
                    double tSize = t.Length > 10 ? 22.0 : 26.0;
                    double tStep = tSize * 1.20;
                    double tx = pxW * 0.64;
                    double ty = pxH * 0.16;
                    Brush inkB = ColorUtil.FrozenBrush(ink);
                    for (int i = 0; i < t.Length && ty + i * tStep < pxH - 100; i++)
                    {
                        FormattedText cft = CreateText(MapVerticalChar(t[i]), SerifBoldTypeface, tSize, inkB);
                        dc.DrawText(cft, new Point(tx - cft.Width * 0.5, ty + i * tStep));
                    }

                    string auth = (book.Author ?? "佚名").Replace(" ", "");
                    double aSize = 15.0;
                    double aStep = aSize * 1.24;
                    double ax = pxW * 0.44;
                    double ay = pxH * 0.44;
                    Brush mutB = ColorUtil.FrozenBrush(muted);
                    for (int i = 0; i < auth.Length && ay + i * aStep < pxH - 100; i++)
                    {
                        FormattedText aft = CreateText(MapVerticalChar(auth[i]), SerifTypeface, aSize, mutB);
                        dc.DrawText(aft, new Point(ax - aft.Width * 0.5, ay + i * aStep));
                    }

                    FormattedText pft = CreateText(book.Publisher ?? "轻文库", SerifTypeface, 11.5, mutB);
                    dc.DrawText(pft, new Point(72, pxH - 84));

                    // Carved Vermilion Ex Libris Seal (朱砂藏书印 / 阅毕章)
                    string sealLabel = (book != null && book.IsFinished) ? "阅毕" : (string.IsNullOrWhiteSpace(ownerSealName) ? "藏书" : ownerSealName);
                    ExcerptPostcardRenderer.DrawVermilionSeal(dc, new Rect(76, pxH - 166, 52, 52), sealLabel, true);
                }
                else
                {
                    Pen rule = new Pen(ColorUtil.FrozenBrush(Color.FromArgb(52, muted.R, muted.G, muted.B)), 1.0);
                    rule.Freeze();
                    dc.DrawLine(rule, new Point(pxW * 0.34, pxH * 0.30), new Point(pxW * 0.66, pxH * 0.30));

                    FormattedText titleFt = CreateWrappedText(book.Title ?? "未命名轻小说", SerifBoldTypeface, 28,
                        ColorUtil.FrozenBrush(ink), pxWidth: pxW - 110, align: TextAlignment.Center);
                    dc.DrawText(titleFt, new Point(55, pxH * 0.36));

                    FormattedText authorFt = CreateText((book.Author ?? "佚名") + "  著", SerifTypeface, 15.5,
                        ColorUtil.FrozenBrush(muted));
                    dc.DrawText(authorFt, new Point((pxW - authorFt.Width) * 0.5, pxH * 0.52));

                    dc.DrawLine(rule, new Point(pxW * 0.42, pxH * 0.60), new Point(pxW * 0.58, pxH * 0.60));

                    FormattedText pubFt = CreateText(book.Publisher ?? "轻文库", SerifTypeface, 12,
                        ColorUtil.FrozenBrush(Color.FromArgb(170, muted.R, muted.G, muted.B)));
                    dc.DrawText(pubFt, new Point((pxW - pubFt.Width) * 0.5, pxH * 0.78));

                    string sealLabel = (book != null && book.IsFinished) ? "阅毕" : (string.IsNullOrWhiteSpace(ownerSealName) ? "藏书" : ownerSealName);
                    ExcerptPostcardRenderer.DrawVermilionSeal(dc, new Rect((pxW - 48) * 0.5, pxH * 0.84, 48, 48), sealLabel, true);
                }
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static Color GetPaperColor(ReaderTheme theme)
        {
            if (theme == ReaderTheme.PaperWhite) return Color.FromRgb(251, 249, 244);
            if (theme == ReaderTheme.QuietNight) return Color.FromRgb(29, 31, 36);
            if (theme == ReaderTheme.SageMist) return Color.FromRgb(229, 236, 228);
            return Color.FromRgb(242, 234, 223);
        }

        public static Color GetInkColor(ReaderTheme theme)
        {
            if (theme == ReaderTheme.QuietNight) return Color.FromRgb(214, 211, 203);
            if (theme == ReaderTheme.SageMist) return Color.FromRgb(33, 40, 35);
            return Color.FromRgb(35, 33, 30);
        }

        public static Color GetMutedColor(ReaderTheme theme)
        {
            if (theme == ReaderTheme.QuietNight) return Color.FromRgb(138, 141, 150);
            if (theme == ReaderTheme.SageMist) return Color.FromRgb(104, 118, 108);
            return Color.FromRgb(122, 116, 107);
        }

        private static string MapVerticalChar(char ch)
        {
            switch (ch)
            {
                case '(': case '（': return "︵";
                case ')': case '）': return "︶";
                case '《': return "︽";
                case '》': return "︾";
                case '「': return "﹁";
                case '」': return "﹂";
                case '『': return "﹃";
                case '』': return "﹄";
                case '—': case '-': return "︱";
                case '…': return "⋮";
                default: return ch.ToString();
            }
        }

        private static FormattedText CreateText(string text, Typeface tf, double size, Brush brush)
        {
            return new FormattedText(
                text ?? string.Empty,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                tf,
                size,
                brush,
                1.0);
        }

        private static FormattedText CreateWrappedText(string text, Typeface tf, double size, Brush brush, double pxWidth, TextAlignment align)
        {
            FormattedText ft = CreateText(text, tf, size, brush);
            ft.MaxTextWidth = Math.Max(40, pxWidth);
            ft.TextAlignment = align;
            ft.LineHeight = size * 1.44;
            return ft;
        }
    }
}
