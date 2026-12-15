using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Streams;

namespace RadialConvert
{
    public static class PdfInputConverter
    {
        private static Task<T> AwaitOp<T>(IAsyncOperation<T> op)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus status)
            {
                if (status == AsyncStatus.Completed) tcs.TrySetResult(asyncInfo.GetResults());
                else if (status == AsyncStatus.Canceled) tcs.TrySetCanceled();
                else tcs.TrySetException(asyncInfo.ErrorCode ?? new Exception("WinRT operation failed"));
            };
            return tcs.Task;
        }

        private static Task AwaitAction(IAsyncAction action)
        {
            var tcs = new TaskCompletionSource<bool>();
            action.Completed = delegate(IAsyncAction asyncInfo, AsyncStatus status)
            {
                if (status == AsyncStatus.Completed) tcs.TrySetResult(true);
                else if (status == AsyncStatus.Canceled) tcs.TrySetCanceled();
                else tcs.TrySetException(asyncInfo.ErrorCode ?? new Exception("WinRT action failed"));
            };
            return tcs.Task;
        }

        private static Task<uint> AwaitLoad(DataReaderLoadOperation op)
        {
            var tcs = new TaskCompletionSource<uint>();
            op.Completed = delegate(IAsyncOperation<uint> asyncInfo, AsyncStatus status)
            {
                if (status == AsyncStatus.Completed) tcs.TrySetResult(asyncInfo.GetResults());
                else if (status == AsyncStatus.Canceled) tcs.TrySetCanceled();
                else tcs.TrySetException(asyncInfo.ErrorCode ?? new Exception("WinRT load failed"));
            };
            return tcs.Task;
        }

        private static Task<uint> AwaitStore(DataWriterStoreOperation op)
        {
            var tcs = new TaskCompletionSource<uint>();
            op.Completed = delegate(IAsyncOperation<uint> asyncInfo, AsyncStatus status)
            {
                if (status == AsyncStatus.Completed) tcs.TrySetResult(asyncInfo.GetResults());
                else if (status == AsyncStatus.Canceled) tcs.TrySetCanceled();
                else tcs.TrySetException(asyncInfo.ErrorCode ?? new Exception("WinRT store failed"));
            };
            return tcs.Task;
        }

        public static async Task<string[]> RenderPdfToImagesAsync(string pdfPath, string firstOutputPath, string formatId, QualityPreset quality)
        {
            byte[] pdfBytes = File.ReadAllBytes(pdfPath);
            using (var pdfRas = new InMemoryRandomAccessStream())
            {
                using (var outStream = pdfRas.GetOutputStreamAt(0))
                using (var writer = new DataWriter(outStream))
                {
                    writer.WriteBytes(pdfBytes);
                    await AwaitStore(writer.StoreAsync());
                    await AwaitOp(outStream.FlushAsync());
                    writer.DetachStream();
                }
                pdfRas.Seek(0);
                PdfDocument doc = await AwaitOp(PdfDocument.LoadFromStreamAsync(pdfRas));
                uint count = doc.PageCount;
                if (count == 0) throw new InvalidDataException("PDF contains no pages.");

                string dir = Path.GetDirectoryName(firstOutputPath) ?? Environment.CurrentDirectory;
                string stem = Path.GetFileNameWithoutExtension(pdfPath);
                string ext = formatId == "jpg" ? ".jpg" : ".png";

                var outputs = new List<string>();
                for (uint i = 0; i < count; i++)
                {
                    string targetPath = count == 1
                        ? firstOutputPath
                        : ConversionEngine.GetUniqueFilePath(Path.Combine(dir, string.Format("{0}_page{1}{2}", stem, i + 1, ext)));

                    using (PdfPage page = doc.GetPage(i))
                    using (var ras = new InMemoryRandomAccessStream())
                    {
                        if (quality == QualityPreset.Fast)
                        {
                            await AwaitAction(page.RenderToStreamAsync(ras));
                        }
                        else
                        {
                            var opts = new PdfPageRenderOptions
                            {
                                DestinationWidth = (uint)(quality == QualityPreset.Bal ? 1654 : 2480)
                            };
                            await AwaitAction(page.RenderToStreamAsync(ras, opts));
                        }

                        uint size = (uint)ras.Size;
                        byte[] imgBytes = new byte[size];
                        using (var inputStream = ras.GetInputStreamAt(0))
                        using (var reader = new DataReader(inputStream))
                        {
                            await AwaitLoad(reader.LoadAsync(size));
                            reader.ReadBytes(imgBytes);
                        }

                        using (var netStream = new MemoryStream(imgBytes))
                        using (var bmp = new Bitmap(netStream))
                        {
                            if (formatId == "jpg")
                            {
                                long qVal = quality == QualityPreset.Fast ? 70L : (quality == QualityPreset.Bal ? 86L : 95L);
                                var jpegCodec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
                                if (jpegCodec != null)
                                {
                                    using (var ep = new EncoderParameters(1))
                                    {
                                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, qVal);
                                        bmp.Save(targetPath, jpegCodec, ep);
                                    }
                                }
                                else bmp.Save(targetPath, ImageFormat.Jpeg);
                            }
                            else
                            {
                                bmp.Save(targetPath, ImageFormat.Png);
                            }
                        }
                    }
                    outputs.Add(targetPath);
                }
                return outputs.ToArray();
            }
        }

        public static string ExtractTextFromPdf(string pdfPath)
        {
            byte[] data = File.ReadAllBytes(pdfPath);
            string latin1 = Encoding.GetEncoding(1252).GetString(data);

            var sb = new StringBuilder();
            int pos = 0;
            while (true)
            {
                int streamIdx = latin1.IndexOf("stream", pos, StringComparison.Ordinal);
                if (streamIdx < 0) break;

                int dictStart = latin1.LastIndexOf("<<", streamIdx, StringComparison.Ordinal);
                string dict = dictStart >= 0 ? latin1.Substring(dictStart, streamIdx - dictStart) : "";

                int dataStart = streamIdx + 6;
                if (dataStart < data.Length && data[dataStart] == '\r') dataStart++;
                if (dataStart < data.Length && data[dataStart] == '\n') dataStart++;

                int endIdx = latin1.IndexOf("endstream", dataStart, StringComparison.Ordinal);
                if (endIdx < 0) break;

                int rawLen = endIdx - dataStart;
                if (rawLen > 0 && dict.IndexOf("/Subtype /Image", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    byte[] rawSlice = new byte[rawLen];
                    System.Buffer.BlockCopy(data, dataStart, rawSlice, 0, rawLen);
                    string content = null;
                    if (dict.IndexOf("/FlateDecode", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        content = TryDecompressZlib(rawSlice);
                    }
                    else
                    {
                        content = Encoding.GetEncoding(1252).GetString(rawSlice);
                    }

                    if (!string.IsNullOrEmpty(content) && (content.Contains("Tj") || content.Contains("TJ")))
                    {
                        ExtractTextOperators(content, sb);
                    }
                }

                pos = endIdx + 9;
            }

            string result = sb.ToString().Trim();
            if (string.IsNullOrEmpty(result))
            {
                return "(No extractable text found — this PDF may contain scanned images. Try converting it to PNG or JPG instead.)" + Environment.NewLine;
            }
            return result + Environment.NewLine;
        }

        private static string TryDecompressZlib(byte[] compressed)
        {
            try
            {
                int offset = (compressed.Length > 2 && compressed[0] == 0x78) ? 2 : 0;
                using (var ms = new MemoryStream(compressed, offset, compressed.Length - offset))
                using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
                using (var outMs = new MemoryStream())
                {
                    ds.CopyTo(outMs);
                    return Encoding.GetEncoding(1252).GetString(outMs.ToArray());
                }
            }
            catch { return null; }
        }

        private static void ExtractTextOperators(string streamText, StringBuilder sb)
        {
            var btMatches = Regex.Matches(streamText, @"BT\b([\s\S]*?)\bET");
            foreach (Match m in btMatches)
            {
                string block = m.Groups[1].Value;
                var lineBuf = new StringBuilder();

                var opMatches = Regex.Matches(block, @"(\((?:\\.|[^\\()])*\)|\[(?:\\.|[^\[\]])*\])\s*(Tj|TJ|')|T[dDm*]|\r?\n");
                foreach (Match om in opMatches)
                {
                    string tok = om.Value.Trim();
                    if (tok == "Td" || tok == "TD" || tok == "T*" || tok == "Tm")
                    {
                        if (lineBuf.Length > 0)
                        {
                            sb.AppendLine(lineBuf.ToString());
                            lineBuf.Clear();
                        }
                        continue;
                    }
                    if (om.Groups[1].Success)
                    {
                        string arg = om.Groups[1].Value;
                        if (arg.StartsWith("["))
                        {
                            foreach (Match pm in Regex.Matches(arg, @"\((?:\\.|[^\\()])*\)"))
                            {
                                lineBuf.Append(UnescapePdfLiteral(pm.Value));
                            }
                        }
                        else
                        {
                            lineBuf.Append(UnescapePdfLiteral(arg));
                        }
                    }
                }
                if (lineBuf.Length > 0) sb.AppendLine(lineBuf.ToString());
            }
        }

        private static string UnescapePdfLiteral(string parenText)
        {
            if (parenText.Length < 2) return "";
            string inner = parenText.Substring(1, parenText.Length - 2);
            var sb = new StringBuilder(inner.Length);
            for (int i = 0; i < inner.Length; i++)
            {
                char c = inner[i];
                if (c == '\\' && i + 1 < inner.Length)
                {
                    char next = inner[++i];
                    if (next == 'n') sb.Append('\n');
                    else if (next == 'r') sb.Append('\r');
                    else if (next == 't') sb.Append('\t');
                    else if (next == '(' || next == ')' || next == '\\') sb.Append(next);
                    else if (next >= '0' && next <= '7')
                    {
                        int oct = next - '0';
                        for (int k = 0; k < 2 && i + 1 < inner.Length && inner[i + 1] >= '0' && inner[i + 1] <= '7'; k++)
                        {
                            oct = oct * 8 + (inner[++i] - '0');
                        }
                        sb.Append((char)oct);
                    }
                    else sb.Append(next);
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}
