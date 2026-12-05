using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace BunkoShelf
{
    /// <summary>
    /// Native pure-C# parser for DRM-free Kindle MOBI / AZW / AZW3 / KF8 / PRC e-books.
    /// Supports PalmDB record tables, PalmDOC LZ77 decompression, KF8 BOUNDARY sections,
    /// EXTH metadata &amp; cover extraction, and recindex embedded illustrations.
    /// </summary>
    public static class MobiParser
    {
        public static ParsedEpub Parse(string path, bool metadataOnly)
        {
            byte[] file = File.ReadAllBytes(path);
            if (file.Length < 86)
            {
                throw new InvalidDataException("无效的 MOBI/AZW3 文件（文件头过短）。");
            }

            string ext = Path.GetExtension(path ?? string.Empty).TrimStart('.').ToUpperInvariant();
            ParsedEpub book = new ParsedEpub
            {
                FilePath = path,
                Format = string.IsNullOrEmpty(ext) ? "MOBI" : ext,
                Publisher = "Kindle 文库"
            };
            TextAndDocParsers.ExtractFilenameHints(Path.GetFileNameWithoutExtension(path), book);

            // 1. Parse PalmDB record table
            int recordCount = ReadUInt16BE(file, 76);
            if (recordCount < 2 || 78 + recordCount * 8 > file.Length)
            {
                throw new InvalidDataException("无效的 PalmDB 记录表结构。");
            }

            int[] offsets = new int[recordCount];
            for (int i = 0; i < recordCount; i++)
            {
                offsets[i] = (int)ReadUInt32BE(file, 78 + i * 8);
            }

            Func<int, byte[]> getRecord = delegate(int idx)
            {
                if (idx < 0 || idx >= recordCount) return null;
                int start = offsets[idx];
                int end = (idx + 1 < recordCount) ? offsets[idx + 1] : file.Length;
                if (start < 0 || start >= file.Length || end <= start) return new byte[0];
                if (end > file.Length) end = file.Length;
                int len = end - start;
                byte[] rec = new byte[len];
                Buffer.BlockCopy(file, start, rec, 0, len);
                return rec;
            };

            // 2. Check for KF8 BOUNDARY record in dual-format AZW3/MOBI files
            int headerRecIndex = 0;
            for (int i = 1; i < recordCount - 1; i++)
            {
                int start = offsets[i];
                int end = offsets[i + 1];
                if (end - start == 8 && start + 8 <= file.Length
                    && file[start] == 'B' && file[start + 1] == 'O' && file[start + 2] == 'U' && file[start + 3] == 'N'
                    && file[start + 4] == 'D' && file[start + 5] == 'A' && file[start + 6] == 'R' && file[start + 7] == 'Y')
                {
                    byte[] cand = getRecord(i + 1);
                    if (cand != null && cand.Length >= 32)
                    {
                        int comp = ReadUInt16BE(cand, 0);
                        if (comp == 1 || comp == 2)
                        {
                            headerRecIndex = i + 1;
                            break;
                        }
                    }
                }
            }

            byte[] hdr = getRecord(headerRecIndex);
            if (hdr == null || hdr.Length < 16)
            {
                throw new InvalidDataException("无法读取 MOBI/AZW3 头部记录。");
            }

            int compression = ReadUInt16BE(hdr, 0);
            int textRecordCount = ReadUInt16BE(hdr, 8);
            int encryptionType = ReadUInt16BE(hdr, 12);

            if (encryptionType != 0)
            {
                throw new InvalidDataException("该书籍带有 Kindle DRM 加密保护，暂无法直接读取未解密的加密文件。");
            }

            if (compression != 1 && compression != 2)
            {
                throw new NotSupportedException(string.Format("暂不支持该 MOBI 压缩编码（类型 {0}，如 Huff/CDIC），建议转为 EPUB 或未压缩 MOBI 后导入。", compression));
            }

            // Default PDB name fallback
            string pdbName = Encoding.ASCII.GetString(file, 0, 32).TrimEnd('\0', ' ').Replace('_', ' ');
            if (!string.IsNullOrEmpty(pdbName) && book.Title == Path.GetFileNameWithoutExtension(path))
            {
                // Keep Chinese filename if PDB name is pure ASCII slug
                if (HasNonAscii(pdbName)) book.Title = pdbName;
            }

            Encoding textEnc = Encoding.UTF8;
            int firstImageIndex = -1;
            int extraFlags = 0;
            int coverOffset = -1;
            int thumbOffset = -1;

            // Parse MOBI extended header if present
            if (hdr.Length >= 32 && hdr[16] == 'M' && hdr[17] == 'O' && hdr[18] == 'B' && hdr[19] == 'I')
            {
                uint mobiHdrLen = ReadUInt32BE(hdr, 20);
                uint encCode = ReadUInt32BE(hdr, 28);
                if (encCode == 1252)
                {
                    try { textEnc = Encoding.GetEncoding(1252); } catch { textEnc = Encoding.UTF8; }
                }
                else
                {
                    textEnc = Encoding.UTF8;
                }

                if (hdr.Length >= 92)
                {
                    int fnOff = (int)ReadUInt32BE(hdr, 84);
                    int fnLen = (int)ReadUInt32BE(hdr, 88);
                    if (fnOff > 0 && fnLen > 0 && fnOff + fnLen <= hdr.Length)
                    {
                        string fullTitle = textEnc.GetString(hdr, fnOff, fnLen).Trim('\0', ' ');
                        if (!string.IsNullOrEmpty(fullTitle)) book.Title = fullTitle;
                    }
                }

                if (hdr.Length >= 112)
                {
                    uint fi = ReadUInt32BE(hdr, 108);
                    if (fi < (uint)recordCount) firstImageIndex = (int)fi;
                }

                if (mobiHdrLen >= 228 && hdr.Length >= 244)
                {
                    extraFlags = ReadUInt16BE(hdr, 242);
                }

                // Parse EXTH metadata block
                if (hdr.Length >= 132)
                {
                    uint exthFlags = ReadUInt32BE(hdr, 128);
                    int exthPos = 16 + (int)mobiHdrLen;
                    if ((exthFlags & 0x40) != 0 && exthPos + 12 <= hdr.Length
                        && hdr[exthPos] == 'E' && hdr[exthPos + 1] == 'X' && hdr[exthPos + 2] == 'T' && hdr[exthPos + 3] == 'H')
                    {
                        uint exthCount = ReadUInt32BE(hdr, exthPos + 8);
                        int cur = exthPos + 12;
                        for (uint e = 0; e < exthCount && cur + 8 <= hdr.Length; e++)
                        {
                            uint rType = ReadUInt32BE(hdr, cur);
                            uint rLen = ReadUInt32BE(hdr, cur + 4);
                            if (rLen < 8 || cur + (int)rLen > hdr.Length) break;
                            int pLen = (int)rLen - 8;
                            int pStart = cur + 8;

                            if (rType == 100 && pLen > 0) // Author
                            {
                                string a = textEnc.GetString(hdr, pStart, pLen).Trim('\0', ' ');
                                if (!string.IsNullOrEmpty(a)) book.Author = a;
                            }
                            else if (rType == 101 && pLen > 0) // Publisher
                            {
                                string p = textEnc.GetString(hdr, pStart, pLen).Trim('\0', ' ');
                                if (!string.IsNullOrEmpty(p)) book.Publisher = p;
                            }
                            else if (rType == 103 && pLen > 0) // Description
                            {
                                string d = textEnc.GetString(hdr, pStart, pLen);
                                d = WebUtility.HtmlDecode(Regex.Replace(d, "<[^>]+>", " ")).Trim();
                                if (!string.IsNullOrEmpty(d)) book.Description = Regex.Replace(d, @"\s+", " ");
                            }
                            else if (rType == 503 && pLen > 0) // Updated Title
                            {
                                string ut = textEnc.GetString(hdr, pStart, pLen).Trim('\0', ' ');
                                if (!string.IsNullOrEmpty(ut)) book.Title = ut;
                            }
                            else if (rType == 201 && pLen >= 4) // CoverOffset
                            {
                                coverOffset = (int)ReadUInt32BE(hdr, pStart);
                            }
                            else if (rType == 202 && pLen >= 4) // ThumbOffset
                            {
                                thumbOffset = (int)ReadUInt32BE(hdr, pStart);
                            }

                            cur += (int)rLen;
                        }
                    }
                }
            }

            // If KF8 section lacked firstImageIndex, inspect record 0 MOBI header for shared image table!
            if (firstImageIndex < 0 && headerRecIndex > 0)
            {
                byte[] rec0 = getRecord(0);
                if (rec0 != null && rec0.Length >= 112 && rec0[16] == 'M' && rec0[17] == 'O' && rec0[18] == 'B' && rec0[19] == 'I')
                {
                    uint fi = ReadUInt32BE(rec0, 108);
                    if (fi < (uint)recordCount) firstImageIndex = (int)fi;
                }
            }

            // 3. Extract cover image from image records
            if (firstImageIndex >= 0)
            {
                int covRec = coverOffset >= 0 ? (firstImageIndex + coverOffset)
                    : (thumbOffset >= 0 ? (firstImageIndex + thumbOffset) : -1);
                if (covRec >= 0 && covRec < recordCount)
                {
                    byte[] cb = getRecord(covRec);
                    if (IsImageRecord(cb))
                    {
                        book.CoverBytes = cb;
                        book.CoverMediaType = TextAndDocParsers.GuessImageMimeFromBytes(cb);
                    }
                }
                if (book.CoverBytes == null)
                {
                    for (int r = firstImageIndex; r < Math.Min(recordCount, firstImageIndex + 12); r++)
                    {
                        byte[] cb = getRecord(r);
                        if (IsImageRecord(cb) && cb.Length > 2000)
                        {
                            book.CoverBytes = cb;
                            book.CoverMediaType = TextAndDocParsers.GuessImageMimeFromBytes(cb);
                            break;
                        }
                    }
                }
            }

            // 4. Decompress text records
            using (MemoryStream textStream = new MemoryStream())
            {
                int maxRec = Math.Min(recordCount - 1, headerRecIndex + textRecordCount);
                for (int r = headerRecIndex + 1; r <= maxRec; r++)
                {
                    byte[] rec = getRecord(r);
                    if (rec == null || rec.Length == 0) continue;

                    int usableLen = TrimTrailingExtraData(rec, extraFlags);
                    if (usableLen <= 0) continue;

                    if (compression == 1)
                    {
                        textStream.Write(rec, 0, usableLen);
                    }
                    else
                    {
                        DecompressPalmDoc(rec, usableLen, textStream);
                    }
                }

                byte[] allTextBytes = textStream.ToArray();
                string htmlText = (textEnc == Encoding.UTF8)
                    ? TextAndDocParsers.DecodeTextSmart(allTextBytes)
                    : textEnc.GetString(allTextBytes);

                // Custom resolver for MOBI6 <img recindex="00001"> & KF8/AZW3 <img src="kindle:embed:0001?mime=...">
                Func<string, byte[]> imageResolver = delegate(string src)
                {
                    if (firstImageIndex < 0 || string.IsNullOrEmpty(src)) return null;
                    if (src.StartsWith("recindex:", StringComparison.OrdinalIgnoreCase))
                    {
                        int n;
                        if (int.TryParse(src.Substring(9), out n) && n >= 1)
                        {
                            byte[] img = getRecord(firstImageIndex + n - 1);
                            if (IsImageRecord(img)) return img;
                        }
                    }
                    else if (src.StartsWith("kindle:embed:", StringComparison.OrdinalIgnoreCase))
                    {
                        string token = src.Substring("kindle:embed:".Length);
                        int qIdx = token.IndexOf('?');
                        if (qIdx >= 0) token = token.Substring(0, qIdx);
                        int n = ParseBase32(token.Trim());
                        if (n >= 1)
                        {
                            byte[] img = getRecord(firstImageIndex + n - 1);
                            if (IsImageRecord(img)) return img;
                        }
                    }
                    return null;
                };

                List<ChapterData> chapters = TextAndDocParsers.ParseHtmlToChapters(htmlText, string.Empty, imageResolver, book, metadataOnly);
                TextAndDocParsers.FinalizeChapters(book, chapters, metadataOnly);
            }

            return book;
        }

        private static int TrimTrailingExtraData(byte[] rec, int extraFlags)
        {
            int len = rec.Length;
            if (extraFlags == 0 || len == 0) return len;

            // Bits 1..15: backwards variable-length encoded trailing sizes
            for (int bit = 15; bit >= 1; bit--)
            {
                if ((extraFlags & (1 << bit)) == 0) continue;
                int size = 0;
                int shift = 0;
                int pos = len - 1;
                while (pos >= 0 && shift < 28)
                {
                    byte b = rec[pos--];
                    size |= (b & 0x7F) << shift;
                    shift += 7;
                    if ((b & 0x80) != 0) break;
                }
                if (size > 0 && size <= len)
                {
                    len -= size;
                }
            }

            // Bit 0: multibyte overlap indicator
            if ((extraFlags & 1) != 0 && len > 0)
            {
                int overlap = (rec[len - 1] & 0x03) + 1;
                if (overlap < len) len -= overlap;
            }

            return Math.Max(0, len);
        }

        private static void DecompressPalmDoc(byte[] src, int len, MemoryStream dst)
        {
            // Keep a local sliding buffer for fast back-reference copies
            List<byte> outBuf = new List<byte>(len * 2);
            int i = 0;
            while (i < len)
            {
                byte b = src[i++];
                if (b == 0x00 || (b >= 0x09 && b <= 0x7F))
                {
                    outBuf.Add(b);
                }
                else if (b >= 0x01 && b <= 0x08)
                {
                    int count = Math.Min(b, len - i);
                    for (int k = 0; k < count; k++) outBuf.Add(src[i++]);
                }
                else if (b >= 0x80 && b <= 0xBF)
                {
                    if (i >= len) break;
                    int next = src[i++];
                    int pair = ((b << 8) | next) & 0x3FFF;
                    int dist = pair >> 3;
                    int copyLen = (pair & 0x07) + 3;
                    if (dist > 0 && dist <= outBuf.Count)
                    {
                        int srcPos = outBuf.Count - dist;
                        for (int k = 0; k < copyLen; k++)
                        {
                            outBuf.Add(outBuf[srcPos + k]);
                        }
                    }
                }
                else // 0xC0..0xFF -> space + (b ^ 0x80)
                {
                    outBuf.Add(0x20);
                    outBuf.Add((byte)(b ^ 0x80));
                }
            }

            byte[] arr = outBuf.ToArray();
            dst.Write(arr, 0, arr.Length);
        }

        private static bool IsImageRecord(byte[] b)
        {
            if (b == null || b.Length < 12) return false;
            if (b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return true; // JPEG
            if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return true; // PNG
            if (b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x38) return true; // GIF
            if (b[0] == 0x42 && b[1] == 0x4D) return true; // BMP
            return false;
        }

        private static bool HasNonAscii(string s)
        {
            foreach (char c in s)
            {
                if (c >= 128) return true;
            }
            return false;
        }

        private static int ReadUInt16BE(byte[] b, int off)
        {
            return (b[off] << 8) | b[off + 1];
        }

        private static uint ReadUInt32BE(byte[] b, int off)
        {
            return ((uint)b[off] << 24) | ((uint)b[off + 1] << 16) | ((uint)b[off + 2] << 8) | b[off + 3];
        }

        private static int ParseBase32(string s)
        {
            if (string.IsNullOrEmpty(s)) return -1;
            int val = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = char.ToUpperInvariant(s[i]);
                int d;
                if (c >= '0' && c <= '9') d = c - '0';
                else if (c >= 'A' && c <= 'V') d = 10 + (c - 'A');
                else return -1;
                val = (val << 5) | d;
            }
            return val;
        }
    }
}
