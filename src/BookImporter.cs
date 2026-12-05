using System;
using System.Collections.Generic;
using System.IO;

namespace BunkoShelf
{
    /// <summary>
    /// Unified multi-format book importer &amp; dispatcher supporting:
    /// EPUB, TXT (UTF-8/GBK/GB18030/Big5/Shift-JIS/UTF-16), PDF (native Windows Direct2D),
    /// MOBI / AZW / AZW3 / KF8 / PRC, DOCX, Markdown (.md), HTML/HTM/XHTML, FB2, CBZ, ZIP.
    /// </summary>
    public static class BookImporter
    {
        public static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".epub",
            ".txt",
            ".pdf",
            ".mobi",
            ".azw",
            ".azw3",
            ".kf8",
            ".prc",
            ".docx",
            ".md",
            ".markdown",
            ".html",
            ".htm",
            ".xhtml",
            ".fb2",
            ".cbz",
            ".zip"
        };

        public const string OpenFileDialogFilter =
            "所有支持的电子书 (*.epub;*.txt;*.pdf;*.mobi;*.azw3;*.azw;*.docx;*.md;*.html;*.htm;*.fb2;*.cbz;*.zip)|"
            + "*.epub;*.txt;*.pdf;*.mobi;*.azw3;*.azw;*.kf8;*.prc;*.docx;*.md;*.markdown;*.html;*.htm;*.xhtml;*.fb2;*.cbz;*.zip|"
            + "EPUB 电子书 (*.epub)|*.epub|"
            + "TXT 纯文本轻小说 (*.txt)|*.txt|"
            + "PDF 文档 (*.pdf)|*.pdf|"
            + "Kindle 电子书 (*.mobi;*.azw3;*.azw;*.kf8;*.prc)|*.mobi;*.azw3;*.azw;*.kf8;*.prc|"
            + "Word 文档 (*.docx)|*.docx|"
            + "Markdown / HTML / FB2 (*.md;*.markdown;*.html;*.htm;*.fb2)|*.md;*.markdown;*.html;*.htm;*.xhtml;*.fb2|"
            + "漫画 / 图集压缩包 (*.cbz;*.zip)|*.cbz;*.zip|"
            + "所有文件 (*.*)|*.*";

        public static bool IsSupportedFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path);
            return !string.IsNullOrEmpty(ext) && SupportedExtensions.Contains(ext);
        }

        public static ParsedEpub Parse(string path, bool metadataOnly)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                throw new FileNotFoundException("找不到指定的书籍文件。", path);
            }

            string ext = (Path.GetExtension(path) ?? string.Empty).ToLowerInvariant();
            switch (ext)
            {
                case ".epub":
                    ParsedEpub epub = EpubParser.Parse(path, metadataOnly);
                    epub.Format = "EPUB";
                    return epub;

                case ".txt":
                    return TextAndDocParsers.ParseTxt(path, metadataOnly);

                case ".pdf":
                    return PdfBookParser.Parse(path, metadataOnly);

                case ".mobi":
                case ".azw":
                case ".azw3":
                case ".kf8":
                case ".prc":
                    return MobiParser.Parse(path, metadataOnly);

                case ".docx":
                    return TextAndDocParsers.ParseDocx(path, metadataOnly);

                case ".md":
                case ".markdown":
                    return TextAndDocParsers.ParseMarkdown(path, metadataOnly);

                case ".html":
                case ".htm":
                case ".xhtml":
                    return TextAndDocParsers.ParseHtmlFile(path, metadataOnly);

                case ".fb2":
                    return TextAndDocParsers.ParseFb2(path, metadataOnly);

                case ".cbz":
                case ".zip":
                    return ArchiveBookParser.Parse(path, metadataOnly);

                default:
                    // Sniff magic bytes as friendly fallback if user picks a file via "All Files"
                    byte[] head = ReadMagicBytes(path);
                    if (head.Length >= 4 && head[0] == '%' && head[1] == 'P' && head[2] == 'D' && head[3] == 'F')
                    {
                        return PdfBookParser.Parse(path, metadataOnly);
                    }
                    if (head.Length >= 4 && head[0] == 'P' && head[1] == 'K' && head[2] == 0x03 && head[3] == 0x04)
                    {
                        try { return EpubParser.Parse(path, metadataOnly); }
                        catch { return ArchiveBookParser.Parse(path, metadataOnly); }
                    }
                    return TextAndDocParsers.ParseTxt(path, metadataOnly);
            }
        }

        private static byte[] ReadMagicBytes(string path)
        {
            byte[] buf = new byte[8];
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int n = fs.Read(buf, 0, buf.Length);
                    if (n < buf.Length) Array.Resize(ref buf, Math.Max(0, n));
                }
            }
            catch
            {
                return new byte[0];
            }
            return buf;
        }
    }
}
