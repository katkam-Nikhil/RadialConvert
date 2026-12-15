using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace RadialConvert
{
    /// <summary>
    /// Self-contained PDF 1.4 writer for images and rich text/markdown documents.
    /// Produces valid, crisp multi-page PDFs with zero external dependencies.
    /// </summary>
    public static class NativePdfWriter
    {
        private sealed class PdfObject
        {
            public int Id;
            public byte[] Data;
        }

        public static void WriteImagesToPdf(string[] imagePaths, string outputPdfPath, QualityPreset quality)
        {
            var objects = new List<PdfObject>();
            int nextId = 1;

            int catalogId = nextId++;
            int pagesId = nextId++;

            var pageIds = new List<int>();

            foreach (string imgPath in imagePaths)
            {
                using (var src = new Bitmap(imgPath))
                {
                    int targetDpiScale = quality == QualityPreset.Fast ? 1200 : (quality == QualityPreset.Bal ? 2000 : 4000);
                    int w = src.Width;
                    int h = src.Height;
                    if (w > targetDpiScale || h > targetDpiScale)
                    {
                        double ratio = Math.Min((double)targetDpiScale / w, (double)targetDpiScale / h);
                        w = Math.Max(1, (int)Math.Round(w * ratio));
                        h = Math.Max(1, (int)Math.Round(h * ratio));
                    }

                    byte[] jpegBytes;
                    using (var resized = (w == src.Width && h == src.Height) ? new Bitmap(src) : ResizeBitmap(src, w, h, quality))
                    {
                        using (var flattened = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                        {
                            using (var g = Graphics.FromImage(flattened))
                            {
                                g.Clear(Color.White);
                                g.DrawImage(resized, 0, 0, w, h);
                            }
                            jpegBytes = EncodeJpegBytes(flattened, quality == QualityPreset.Fast ? 70L : (quality == QualityPreset.Bal ? 86L : 95L));
                        }
                    }

                    // Page size in PDF points (72 pt/in). Fit neatly to A4 max or 1:1 at 96dpi
                    double ptW = w * 72.0 / 96.0;
                    double ptH = h * 72.0 / 96.0;
                    if (ptW < 200) { double s = 200.0 / ptW; ptW *= s; ptH *= s; }
                    if (ptW > 842) { double s = 842.0 / ptW; ptW *= s; ptH *= s; }

                    int imgObjId = nextId++;
                    int contentObjId = nextId++;
                    int pageObjId = nextId++;
                    pageIds.Add(pageObjId);

                    string imgHeader = string.Format(
                        System.Globalization.CultureInfo.InvariantCulture,
                        "<< /Type /XObject /Subtype /Image /Width {0} /Height {1} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {2} >>\nstream\n",
                        w, h, jpegBytes.Length);
                    byte[] imgBytes = ConcatBytes(Encoding.ASCII.GetBytes(imgHeader), jpegBytes, Encoding.ASCII.GetBytes("\nendstream"));
                    objects.Add(new PdfObject { Id = imgObjId, Data = imgBytes });

                    string contentStr = string.Format(
                        System.Globalization.CultureInfo.InvariantCulture,
                        "q\n{0:F2} 0 0 {1:F2} 0 0 cm\n/Im1 Do\nQ\n",
                        ptW, ptH);
                    byte[] contentData = Encoding.ASCII.GetBytes(
                        string.Format("<< /Length {0} >>\nstream\n{1}endstream", contentStr.Length, contentStr));
                    objects.Add(new PdfObject { Id = contentObjId, Data = contentData });

                    string pageStr = string.Format(
                        System.Globalization.CultureInfo.InvariantCulture,
                        "<< /Type /Page /Parent {0} 0 R /MediaBox [0 0 {1:F2} {2:F2}] /Resources << /XObject << /Im1 {3} 0 R >> >> /Contents {4} 0 R >>",
                        pagesId, ptW, ptH, imgObjId, contentObjId);
                    objects.Add(new PdfObject { Id = pageObjId, Data = Encoding.ASCII.GetBytes(pageStr) });
                }
            }

            WritePdfDocument(outputPdfPath, catalogId, pagesId, pageIds, objects);
        }

        public enum TextLineKind
        {
            H1,
            H2,
            H3,
            Body,
            Bullet,
            Quote,
            Code,
            Hr,
            Blank
        }

        public sealed class StyledBlock
        {
            public TextLineKind Kind;
            public string Text;
        }

        public static void WriteStyledBlocksToPdf(List<StyledBlock> blocks, string outputPdfPath, QualityPreset quality)
        {
            // A4: 595 x 842 pt
            const double pageW = 595.0;
            const double pageH = 842.0;
            double marginX = quality == QualityPreset.Fast ? 42.0 : 54.0;
            double marginY = quality == QualityPreset.Fast ? 46.0 : 56.0;
            double maxTextW = pageW - marginX * 2;

            var objects = new List<PdfObject>();
            int nextId = 1;
            int catalogId = nextId++;
            int pagesId = nextId++;
            int fontRegularId = nextId++;
            int fontBoldId = nextId++;
            int fontMonoId = nextId++;

            objects.Add(new PdfObject { Id = fontRegularId, Data = Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>") });
            objects.Add(new PdfObject { Id = fontBoldId, Data = Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>") });
            objects.Add(new PdfObject { Id = fontMonoId, Data = Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>") });

            var pageStreams = new List<StringBuilder>();
            var current = new StringBuilder();
            double cursorY = pageH - marginY;

            Action newPage = () =>
            {
                if (current.Length > 0) pageStreams.Add(current);
                current = new StringBuilder();
                cursorY = pageH - marginY;
            };

            foreach (var block in blocks)
            {
                if (block.Kind == TextLineKind.Blank)
                {
                    cursorY -= 8;
                    if (cursorY < marginY) newPage();
                    continue;
                }

                if (block.Kind == TextLineKind.Hr)
                {
                    cursorY -= 8;
                    if (cursorY < marginY) newPage();
                    current.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                        "0.82 0.85 0.90 RG 0.8 w {0:F1} {1:F1} m {2:F1} {1:F1} l S\n",
                        marginX, cursorY, pageW - marginX);
                    cursorY -= 10;
                    continue;
                }

                double fontSize = 10.5;
                double lineHeight = 15.0;
                string fontKey = "/F1";
                double indent = 0;
                string colorRgb = "0.10 0.12 0.16";
                bool drawCodeBg = false;
                bool drawQuoteBar = false;

                switch (block.Kind)
                {
                    case TextLineKind.H1:
                        fontSize = 19; lineHeight = 25; fontKey = "/F2"; colorRgb = "0.06 0.09 0.16";
                        cursorY -= 8;
                        break;
                    case TextLineKind.H2:
                        fontSize = 14.5; lineHeight = 20; fontKey = "/F2"; colorRgb = "0.08 0.13 0.22";
                        cursorY -= 6;
                        break;
                    case TextLineKind.H3:
                        fontSize = 12; lineHeight = 17; fontKey = "/F2"; colorRgb = "0.14 0.20 0.30";
                        cursorY -= 4;
                        break;
                    case TextLineKind.Bullet:
                        indent = 16;
                        break;
                    case TextLineKind.Quote:
                        indent = 16; colorRgb = "0.30 0.36 0.45"; drawQuoteBar = true;
                        break;
                    case TextLineKind.Code:
                        fontSize = 9.0; lineHeight = 13.0; fontKey = "/F3"; indent = 10; colorRgb = "0.12 0.16 0.22"; drawCodeBg = true;
                        break;
                }

                double approxCharW = fontSize * (fontKey == "/F3" ? 0.60 : 0.51);
                int maxChars = Math.Max(20, (int)((maxTextW - indent) / approxCharW));
                var wrapped = WrapText(block.Text ?? string.Empty, maxChars);

                foreach (string line in wrapped)
                {
                    if (cursorY - lineHeight < marginY)
                    {
                        newPage();
                    }

                    if (drawCodeBg)
                    {
                        current.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                            "0.95 0.96 0.98 rg {0:F1} {1:F1} {2:F1} {3:F1} re f\n",
                            marginX, cursorY - 3, maxTextW, lineHeight);
                    }
                    if (drawQuoteBar)
                    {
                        current.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                            "0.22 0.65 0.95 rg {0:F1} {1:F1} 2.5 {2:F1} re f\n",
                            marginX + 4, cursorY - 2, lineHeight - 1);
                    }

                    string escaped = EscapePdfText(ToWinAnsiSafe(line));
                    current.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                        "BT {0} {1:F1} Tf {2} rg {3:F1} {4:F1} Td ({5}) Tj ET\n",
                        fontKey, fontSize, colorRgb, marginX + indent, cursorY, escaped);

                    cursorY -= lineHeight;
                }

                if (block.Kind == TextLineKind.H1)
                {
                    current.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                        "0.86 0.89 0.93 RG 0.7 w {0:F1} {1:F1} m {2:F1} {1:F1} l S\n",
                        marginX, cursorY + 4, pageW - marginX);
                    cursorY -= 6;
                }
                else if (block.Kind == TextLineKind.Body || block.Kind == TextLineKind.H2 || block.Kind == TextLineKind.H3)
                {
                    cursorY -= 3;
                }
            }

            if (current.Length > 0 || pageStreams.Count == 0) pageStreams.Add(current);

            var pageIds = new List<int>();
            int totalPages = pageStreams.Count;
            for (int i = 0; i < totalPages; i++)
            {
                var sb = pageStreams[i];
                if (quality != QualityPreset.Fast)
                {
                    string footer = string.Format("Page {0} of {1}", i + 1, totalPages);
                    sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                        "BT /F1 8.5 Tf 0.50 0.55 0.62 rg {0:F1} 26 Td ({1}) Tj ET\n",
                        pageW / 2.0 - 25, EscapePdfText(footer));
                }

                byte[] streamBytes = Encoding.GetEncoding(1252).GetBytes(sb.ToString());
                int contentId = nextId++;
                int pageId = nextId++;
                pageIds.Add(pageId);

                byte[] header = Encoding.ASCII.GetBytes(string.Format("<< /Length {0} >>\nstream\n", streamBytes.Length));
                byte[] footerBytes = Encoding.ASCII.GetBytes("\nendstream");
                objects.Add(new PdfObject { Id = contentId, Data = ConcatBytes(header, streamBytes, footerBytes) });

                string pageDict = string.Format(
                    "<< /Type /Page /Parent {0} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {1} 0 R /F2 {2} 0 R /F3 {3} 0 R >> >> /Contents {4} 0 R >>",
                    pagesId, fontRegularId, fontBoldId, fontMonoId, contentId);
                objects.Add(new PdfObject { Id = pageId, Data = Encoding.ASCII.GetBytes(pageDict) });
            }

            WritePdfDocument(outputPdfPath, catalogId, pagesId, pageIds, objects);
        }

        private static void WritePdfDocument(string outputPdfPath, int catalogId, int pagesId, List<int> pageIds, List<PdfObject> objects)
        {
            var kids = new StringBuilder();
            foreach (int pid in pageIds) kids.Append(pid).Append(" 0 R ");
            objects.Add(new PdfObject { Id = catalogId, Data = Encoding.ASCII.GetBytes(string.Format("<< /Type /Catalog /Pages {0} 0 R >>", pagesId)) });
            objects.Add(new PdfObject { Id = pagesId, Data = Encoding.ASCII.GetBytes(string.Format("<< /Type /Pages /Kids [{0}] /Count {1} >>", kids.ToString().Trim(), pageIds.Count)) });

            objects.Sort((a, b) => a.Id.CompareTo(b.Id));

            using (var fs = new FileStream(outputPdfPath, FileMode.Create, FileAccess.Write))
            {
                byte[] pdfHeader = Encoding.ASCII.GetBytes("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");
                fs.Write(pdfHeader, 0, pdfHeader.Length);

                var offsets = new long[objects.Count + 1];
                foreach (var obj in objects)
                {
                    offsets[obj.Id] = fs.Position;
                    byte[] prefix = Encoding.ASCII.GetBytes(obj.Id + " 0 obj\n");
                    byte[] suffix = Encoding.ASCII.GetBytes("\nendobj\n");
                    fs.Write(prefix, 0, prefix.Length);
                    fs.Write(obj.Data, 0, obj.Data.Length);
                    fs.Write(suffix, 0, suffix.Length);
                }

                long xrefPos = fs.Position;
                var xref = new StringBuilder();
                xref.AppendFormat("xref\n0 {0}\n0000000000 65535 f \n", objects.Count + 1);
                for (int i = 1; i <= objects.Count; i++)
                {
                    xref.AppendFormat("{0:D10} 00000 n \n", offsets[i]);
                }
                xref.AppendFormat("trailer\n<< /Size {0} /Root {1} 0 R >>\nstartxref\n{2}\n%%EOF\n",
                    objects.Count + 1, catalogId, xrefPos);

                byte[] xrefBytes = Encoding.ASCII.GetBytes(xref.ToString());
                fs.Write(xrefBytes, 0, xrefBytes.Length);
            }
        }

        private static Bitmap ResizeBitmap(Bitmap src, int w, int h, QualityPreset quality)
        {
            var dest = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dest))
            {
                g.InterpolationMode = quality == QualityPreset.Fast
                    ? System.Drawing.Drawing2D.InterpolationMode.Bilinear
                    : System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = quality == QualityPreset.Fast
                    ? System.Drawing.Drawing2D.SmoothingMode.HighSpeed
                    : System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, w, h);
            }
            return dest;
        }

        private static byte[] EncodeJpegBytes(Bitmap bmp, long qualityValue)
        {
            ImageCodecInfo jpegCodec = null;
            foreach (var codec in ImageCodecInfo.GetImageEncoders())
            {
                if (codec.FormatID == ImageFormat.Jpeg.Guid)
                {
                    jpegCodec = codec;
                    break;
                }
            }
            using (var ms = new MemoryStream())
            {
                if (jpegCodec != null)
                {
                    using (var ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, qualityValue);
                        bmp.Save(ms, jpegCodec, ep);
                    }
                }
                else
                {
                    bmp.Save(ms, ImageFormat.Jpeg);
                }
                return ms.ToArray();
            }
        }

        private static List<string> WrapText(string text, int maxChars)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text))
            {
                result.Add(string.Empty);
                return result;
            }

            string[] words = text.Split(' ');
            var line = new StringBuilder();
            foreach (string w in words)
            {
                if (w.Length > maxChars)
                {
                    if (line.Length > 0) { result.Add(line.ToString()); line.Clear(); }
                    for (int i = 0; i < w.Length; i += maxChars)
                    {
                        result.Add(w.Substring(i, Math.Min(maxChars, w.Length - i)));
                    }
                    continue;
                }
                if (line.Length + w.Length + (line.Length > 0 ? 1 : 0) > maxChars)
                {
                    result.Add(line.ToString());
                    line.Clear();
                }
                if (line.Length > 0) line.Append(' ');
                line.Append(w);
            }
            if (line.Length > 0) result.Add(line.ToString());
            return result;
        }

        private static string ToWinAnsiSafe(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c == '\t') sb.Append("    ");
                else if (c == '\u2013' || c == '\u2014') sb.Append('-');
                else if (c == '\u2018' || c == '\u2019') sb.Append('\'');
                else if (c == '\u201C' || c == '\u201D') sb.Append('"');
                else if (c == '\u2022') sb.Append('*');
                else if (c == '\u2026') sb.Append("...");
                else if (c >= 32 && c <= 255) sb.Append(c);
                else sb.Append('?');
            }
            return sb.ToString();
        }

        private static string EscapePdfText(string s)
        {
            return s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        }

        private static byte[] ConcatBytes(byte[] a, byte[] b, byte[] c)
        {
            byte[] res = new byte[a.Length + b.Length + c.Length];
            Buffer.BlockCopy(a, 0, res, 0, a.Length);
            Buffer.BlockCopy(b, 0, res, a.Length, b.Length);
            Buffer.BlockCopy(c, 0, res, a.Length + b.Length, c.Length);
            return res;
        }
    }
}
