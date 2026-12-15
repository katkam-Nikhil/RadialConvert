using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RadialConvert
{
    public static class ConversionEngine
    {
        private static readonly string[] ImageExts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tiff", ".tif", ".ico", ".webp" };
        private static readonly string[] ArchiveExts = { ".zip", ".tar", ".gz", ".tgz", ".zst", ".bz2", ".xz" };
        private static readonly string[] DataExts = { ".json", ".csv", ".tsv", ".xml", ".yaml", ".yml" };
        private static readonly string[] AudioExts = { ".mp3", ".wav", ".flac", ".ogg", ".m4a", ".aac", ".wma" };
        private static readonly string[] VideoExts = { ".mp4", ".mkv", ".webm", ".avi", ".mov", ".wmv" };

        public static SelectionInfo InspectSelection(string[] paths)
        {
            var valid = (paths ?? new string[0]).Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p))).ToArray();
            if (valid.Length == 0) return null;

            bool isMulti = valid.Length > 1;
            bool isDir = valid.Length == 1 && Directory.Exists(valid[0]);

            long totalBytes = 0;
            foreach (string p in valid)
            {
                if (File.Exists(p)) totalBytes += new FileInfo(p).Length;
                else if (Directory.Exists(p)) totalBytes += GetDirectorySize(p, 500);
            }

            if (isMulti)
            {
                bool allImages = valid.All(p => File.Exists(p) && ImageExts.Contains(GetCompoundExtension(p)));
                FileCategory cat = allImages ? FileCategory.Image : FileCategory.Archive;
                return new SelectionInfo
                {
                    Paths = valid,
                    DisplayName = valid.Length + " items selected",
                    TypeAndCategory = allImages ? "Batch · Images" : "Batch · Files",
                    SizeText = FormatBytes(totalBytes),
                    Category = cat,
                    IsMulti = true,
                    IsDirectory = false
                };
            }

            string single = valid[0];
            if (isDir)
            {
                string dirName = Path.GetFileName(single.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(dirName)) dirName = single;
                return new SelectionInfo
                {
                    Paths = valid,
                    DisplayName = dirName,
                    TypeAndCategory = "DIR · Folder",
                    SizeText = FormatBytes(totalBytes),
                    Category = FileCategory.Folder,
                    IsMulti = false,
                    IsDirectory = true
                };
            }

            string ext = GetCompoundExtension(single);
            string extUpper = string.IsNullOrEmpty(ext) ? "FILE" : ext.TrimStart('.').ToUpperInvariant();
            FileCategory category = ClassifyExtension(ext);
            return new SelectionInfo
            {
                Paths = valid,
                DisplayName = Path.GetFileNameWithoutExtension(single),
                TypeAndCategory = extUpper + " · " + category.ToString(),
                SizeText = FormatBytes(totalBytes),
                Category = category,
                IsMulti = false,
                IsDirectory = false
            };
        }

        public static List<FormatOption> GetTargetFormats(SelectionInfo info)
        {
            var list = new List<FormatOption>();
            if (info == null || info.Paths == null || info.Paths.Length == 0) return list;

            if (info.IsMulti)
            {
                bool allImages = info.Paths.All(p => File.Exists(p) && ImageExts.Contains(GetCompoundExtension(p)));
                if (allImages)
                {
                    list.Add(new FormatOption("pdf", "PDF", "DOCUMENT", ".pdf", "Combine images into one PDF"));
                    list.Add(new FormatOption("png", "PNG", "IMAGE", ".png", "Convert all to PNG"));
                    list.Add(new FormatOption("jpg", "JPG", "IMAGE", ".jpg", "Convert all to JPEG"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress with Zstandard"));
                    return list;
                }
                list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress selected into ZIP"));
                list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress with Zstandard"));
                list.Add(new FormatOption("tar.gz", "TAR.GZ", "ARCHIVE", ".tar.gz", "Compress with Gzip"));
                list.Add(new FormatOption("tar", "TAR", "ARCHIVE", ".tar", "Bundle into TAR archive"));
                return list;
            }

            if (info.IsDirectory)
            {
                list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress folder to ZIP"));
                list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress folder to TAR.ZST"));
                list.Add(new FormatOption("tar.gz", "TAR.GZ", "ARCHIVE", ".tar.gz", "Compress folder to TAR.GZ"));
                list.Add(new FormatOption("tar", "TAR", "ARCHIVE", ".tar", "Bundle folder into TAR"));
                return list;
            }

            string ext = GetCompoundExtension(info.Paths[0]);
            switch (ext)
            {
                case ".md":
                case ".markdown":
                    list.Add(new FormatOption("html", "HTML", "DOCUMENT", ".html", "Render styled HTML webpage"));
                    list.Add(new FormatOption("txt", "TXT", "DOCUMENT", ".txt", "Strip Markdown to plain text"));
                    list.Add(new FormatOption("pdf", "PDF", "DOCUMENT", ".pdf", "Export formatted PDF document"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress with Zstandard"));
                    break;

                case ".txt":
                case ".log":
                    list.Add(new FormatOption("md", "MD", "DOCUMENT", ".md", "Wrap as Markdown document"));
                    list.Add(new FormatOption("html", "HTML", "DOCUMENT", ".html", "Render clean HTML page"));
                    list.Add(new FormatOption("pdf", "PDF", "DOCUMENT", ".pdf", "Export PDF document"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress with Zstandard"));
                    break;

                case ".html":
                case ".htm":
                    list.Add(new FormatOption("pdf", "PDF", "DOCUMENT", ".pdf", "Print HTML to PDF"));
                    list.Add(new FormatOption("md", "MD", "DOCUMENT", ".md", "Convert HTML to Markdown"));
                    list.Add(new FormatOption("txt", "TXT", "DOCUMENT", ".txt", "Extract plain text"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress with Zstandard"));
                    break;

                case ".docx":
                    list.Add(new FormatOption("pdf", "PDF", "DOCUMENT", ".pdf", "Export DOCX to PDF"));
                    list.Add(new FormatOption("html", "HTML", "DOCUMENT", ".html", "Convert DOCX to HTML"));
                    list.Add(new FormatOption("md", "MD", "DOCUMENT", ".md", "Convert DOCX to Markdown"));
                    list.Add(new FormatOption("txt", "TXT", "DOCUMENT", ".txt", "Extract plain text"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    break;

                case ".pdf":
                    list.Add(new FormatOption("png", "PNG", "IMAGE", ".png", "Render PDF pages as PNG"));
                    list.Add(new FormatOption("jpg", "JPG", "IMAGE", ".jpg", "Render PDF pages as JPG"));
                    list.Add(new FormatOption("txt", "TXT", "DOCUMENT", ".txt", "Extract text from PDF"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress with Zstandard"));
                    break;

                case ".json":
                    list.Add(new FormatOption("yaml", "YAML", "DATA", ".yaml", "Convert JSON to YAML"));
                    list.Add(new FormatOption("csv", "CSV", "DATA", ".csv", "Flatten JSON table to CSV"));
                    list.Add(new FormatOption("xml", "XML", "DATA", ".xml", "Convert JSON to XML"));
                    list.Add(new FormatOption("html", "HTML", "DOCUMENT", ".html", "Render JSON as HTML table"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    break;

                case ".yaml":
                case ".yml":
                    list.Add(new FormatOption("json", "JSON", "DATA", ".json", "Convert YAML to JSON"));
                    list.Add(new FormatOption("xml", "XML", "DATA", ".xml", "Convert YAML to XML"));
                    list.Add(new FormatOption("txt", "TXT", "DOCUMENT", ".txt", "Export as plain text"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress with Zstandard"));
                    break;

                case ".csv":
                case ".tsv":
                    list.Add(new FormatOption("json", "JSON", "DATA", ".json", "Convert rows to JSON array"));
                    list.Add(new FormatOption("html", "HTML", "DOCUMENT", ".html", "Render styled HTML table"));
                    list.Add(new FormatOption("xml", "XML", "DATA", ".xml", "Convert rows to XML"));
                    list.Add(new FormatOption("pdf", "PDF", "DOCUMENT", ".pdf", "Export table as PDF"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    break;

                case ".xml":
                    list.Add(new FormatOption("json", "JSON", "DATA", ".json", "Convert XML to JSON"));
                    list.Add(new FormatOption("yaml", "YAML", "DATA", ".yaml", "Convert XML to YAML"));
                    list.Add(new FormatOption("txt", "TXT", "DOCUMENT", ".txt", "Export as plain text"));
                    list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress with Zstandard"));
                    break;

                default:
                    if (ImageExts.Contains(ext))
                    {
                        if (ext != ".png") list.Add(new FormatOption("png", "PNG", "IMAGE", ".png", "Lossless PNG image"));
                        if (ext != ".jpg" && ext != ".jpeg") list.Add(new FormatOption("jpg", "JPG", "IMAGE", ".jpg", "Compressed JPEG image"));
                        if (ext != ".bmp" && list.Count < 4) list.Add(new FormatOption("bmp", "BMP", "IMAGE", ".bmp", "Uncompressed BMP bitmap"));
                        if (ext != ".ico") list.Add(new FormatOption("ico", "ICO", "IMAGE", ".ico", "Multi-size Windows icon"));
                        list.Add(new FormatOption("pdf", "PDF", "DOCUMENT", ".pdf", "Embed image in PDF"));
                        if (list.Count < 5) list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    }
                    else if (ArchiveExts.Contains(ext))
                    {
                        list.Add(new FormatOption("extract", "EXTRACT", "FOLDER", "", "Extract contents here", true));
                        if (ext != ".zip") list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Repackage as ZIP"));
                        if (ext != ".tar.zst") list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Repackage as TAR.ZST"));
                        if (ext != ".tar.gz" && ext != ".tgz") list.Add(new FormatOption("tar.gz", "TAR.GZ", "ARCHIVE", ".tar.gz", "Repackage as TAR.GZ"));
                        if (ext != ".tar") list.Add(new FormatOption("tar", "TAR", "ARCHIVE", ".tar", "Repackage as TAR"));
                    }
                    else if (AudioExts.Contains(ext) && FindFfmpeg() != null)
                    {
                        if (ext != ".mp3") list.Add(new FormatOption("mp3", "MP3", "AUDIO", ".mp3", "Convert to MP3 audio"));
                        if (ext != ".wav") list.Add(new FormatOption("wav", "WAV", "AUDIO", ".wav", "Convert to lossless WAV"));
                        if (ext != ".flac") list.Add(new FormatOption("flac", "FLAC", "AUDIO", ".flac", "Convert to lossless FLAC"));
                        if (ext != ".m4a") list.Add(new FormatOption("m4a", "M4A", "AUDIO", ".m4a", "Convert to AAC M4A"));
                        if (ext != ".ogg") list.Add(new FormatOption("ogg", "OGG", "AUDIO", ".ogg", "Convert to OGG Vorbis"));
                        while (list.Count > 5) list.RemoveAt(list.Count - 1);
                    }
                    else if (VideoExts.Contains(ext) && FindFfmpeg() != null)
                    {
                        if (ext != ".mp4") list.Add(new FormatOption("mp4", "MP4", "VIDEO", ".mp4", "Convert to H.264 MP4"));
                        if (ext != ".webm") list.Add(new FormatOption("webm", "WEBM", "VIDEO", ".webm", "Convert to WebM"));
                        list.Add(new FormatOption("gif", "GIF", "IMAGE", ".gif", "Create animated GIF"));
                        list.Add(new FormatOption("mp3", "MP3", "AUDIO", ".mp3", "Extract audio as MP3"));
                        list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                    }
                    else
                    {
                        // Code / generic files
                        if (IsLikelyTextFile(ext))
                        {
                            list.Add(new FormatOption("html", "HTML", "DOCUMENT", ".html", "Render formatted code HTML"));
                            list.Add(new FormatOption("pdf", "PDF", "DOCUMENT", ".pdf", "Export code as PDF"));
                            list.Add(new FormatOption("txt", "TXT", "DOCUMENT", ".txt", "Save copy as plain text"));
                        }
                        list.Add(new FormatOption("zip", "ZIP", "ARCHIVE", ".zip", "Compress into ZIP archive"));
                        list.Add(new FormatOption("tar.zst", "TAR.ZST", "ARCHIVE", ".tar.zst", "Compress with Zstandard"));
                        if (list.Count < 4) list.Add(new FormatOption("tar.gz", "TAR.GZ", "ARCHIVE", ".tar.gz", "Compress with Gzip"));
                    }
                    break;
            }

            if (list.Count > 6) list = list.Take(6).ToList();
            return list;
        }

        public static Task<ConversionResult> ConvertAsync(SelectionInfo info, FormatOption target, QualityPreset quality)
        {
            return Task.Run(() => ConvertSync(info, target, quality));
        }

        private static ConversionResult ConvertSync(SelectionInfo info, FormatOption target, QualityPreset quality)
        {
            try
            {
                string[] inputs = info.Paths;
                string first = inputs[0];
                string parentDir = Path.GetDirectoryName(first.TrimEnd('\\', '/')) ?? Environment.CurrentDirectory;

                if (target.Id == "zip")
                {
                    string outZip = GetUniqueArchivePath(info, ".zip", parentDir);
                    CreateZipArchive(inputs, outZip, quality);
                    return new ConversionResult { Success = true, OutputPath = outZip, Message = "Created " + Path.GetFileName(outZip) };
                }

                if (target.Id == "tar.zst" || target.Id == "tar.gz" || target.Id == "tar")
                {
                    string ext = "." + target.Id;
                    string outTar = GetUniqueArchivePath(info, ext, parentDir);
                    CreateTarArchive(inputs, outTar, target.Id, quality);
                    return new ConversionResult { Success = true, OutputPath = outTar, Message = "Created " + Path.GetFileName(outTar) };
                }

                if (target.Id == "extract")
                {
                    string baseName = StripCompoundExtension(Path.GetFileName(first));
                    string outDir = GetUniqueDirectoryPath(Path.Combine(parentDir, baseName));
                    ExtractArchive(first, outDir);
                    return new ConversionResult { Success = true, OutputPath = outDir, Message = "Extracted to " + Path.GetFileName(outDir) };
                }

                if (inputs.Length > 1 && target.Id == "pdf")
                {
                    string outPdf = GetUniqueFilePath(Path.Combine(parentDir, "Combined_Images.pdf"));
                    NativePdfWriter.WriteImagesToPdf(inputs, outPdf, quality);
                    return new ConversionResult { Success = true, OutputPath = outPdf, Message = "Created " + Path.GetFileName(outPdf) };
                }

                if (inputs.Length > 1)
                {
                    var outputs = new List<string>();
                    foreach (string p in inputs)
                    {
                        var singleInfo = InspectSelection(new[] { p });
                        var r = ConvertSingleFile(p, singleInfo, target, quality);
                        if (!r.Success) return r;
                        outputs.Add(r.OutputPath);
                    }
                    return new ConversionResult
                    {
                        Success = true,
                        OutputPath = outputs[0],
                        OutputPaths = outputs.ToArray(),
                        Message = string.Format("Converted {0} files", outputs.Count)
                    };
                }

                return ConvertSingleFile(first, info, target, quality);
            }
            catch (Exception ex)
            {
                return new ConversionResult { Success = false, Message = ex.Message };
            }
        }

        private static ConversionResult ConvertSingleFile(string inputPath, SelectionInfo info, FormatOption target, QualityPreset quality)
        {
            string dir = Path.GetDirectoryName(inputPath) ?? Environment.CurrentDirectory;
            string stem = Path.GetFileNameWithoutExtension(inputPath);
            string srcExt = GetCompoundExtension(inputPath);
            string outPath = GetUniqueFilePath(Path.Combine(dir, stem + target.OutputExtension));

            // Image conversions
            if (ImageExts.Contains(srcExt))
            {
                if (target.Id == "pdf")
                {
                    NativePdfWriter.WriteImagesToPdf(new[] { inputPath }, outPath, quality);
                    return new ConversionResult { Success = true, OutputPath = outPath, Message = "Saved " + Path.GetFileName(outPath) };
                }
                ConvertImageFile(inputPath, outPath, target.Id, quality);
                return new ConversionResult { Success = true, OutputPath = outPath, Message = "Saved " + Path.GetFileName(outPath) };
            }

            // Media conversions via ffmpeg
            if ((AudioExts.Contains(srcExt) || VideoExts.Contains(srcExt)) &&
                (target.Id == "mp3" || target.Id == "wav" || target.Id == "flac" || target.Id == "ogg" || target.Id == "m4a" || target.Id == "mp4" || target.Id == "webm" || target.Id == "gif"))
            {
                ConvertMediaWithFfmpeg(inputPath, outPath, target.Id, quality);
                return new ConversionResult { Success = true, OutputPath = outPath, Message = "Saved " + Path.GetFileName(outPath) };
            }

            // Document & Data conversions
            if (srcExt == ".pdf")
            {
                if (target.Id == "png" || target.Id == "jpg")
                {
                    var pages = PdfInputConverter.RenderPdfToImagesAsync(inputPath, outPath, target.Id, quality).GetAwaiter().GetResult();
                    return new ConversionResult
                    {
                        Success = true,
                        OutputPath = pages[0],
                        OutputPaths = pages,
                        Message = pages.Length == 1 ? ("Saved " + Path.GetFileName(pages[0])) : string.Format("Rendered {0} pages", pages.Length)
                    };
                }
                if (target.Id == "txt")
                {
                    File.WriteAllText(outPath, PdfInputConverter.ExtractTextFromPdf(inputPath), Encoding.UTF8);
                    return new ConversionResult { Success = true, OutputPath = outPath, Message = "Saved " + Path.GetFileName(outPath) };
                }
            }

            if (srcExt == ".docx")
            {
                if (target.Id == "txt")
                {
                    File.WriteAllText(outPath, MarkdownAndDataConverters.DocxToPlainText(inputPath), Encoding.UTF8);
                }
                else if (target.Id == "md")
                {
                    File.WriteAllText(outPath, MarkdownAndDataConverters.DocxToMarkdown(inputPath), Encoding.UTF8);
                }
                else if (target.Id == "html")
                {
                    string md = MarkdownAndDataConverters.DocxToMarkdown(inputPath);
                    File.WriteAllText(outPath, MarkdownAndDataConverters.MarkdownToHtml(md, stem, quality), Encoding.UTF8);
                }
                else if (target.Id == "pdf")
                {
                    string md = MarkdownAndDataConverters.DocxToMarkdown(inputPath);
                    string html = MarkdownAndDataConverters.MarkdownToHtml(md, stem, quality);
                    RenderHtmlOrMarkdownToPdf(html, MarkdownAndDataConverters.MarkdownToPdfBlocks(md), outPath, quality);
                }
                return new ConversionResult { Success = true, OutputPath = outPath, Message = "Saved " + Path.GetFileName(outPath) };
            }

            string content = File.ReadAllText(inputPath, Encoding.UTF8);

            if (srcExt == ".md" || srcExt == ".markdown")
            {
                if (target.Id == "html")
                {
                    File.WriteAllText(outPath, MarkdownAndDataConverters.MarkdownToHtml(content, stem, quality), Encoding.UTF8);
                }
                else if (target.Id == "txt")
                {
                    File.WriteAllText(outPath, MarkdownAndDataConverters.MarkdownToPlainText(content, quality), Encoding.UTF8);
                }
                else if (target.Id == "pdf")
                {
                    string html = MarkdownAndDataConverters.MarkdownToHtml(content, stem, quality);
                    RenderHtmlOrMarkdownToPdf(html, MarkdownAndDataConverters.MarkdownToPdfBlocks(content), outPath, quality);
                }
                return new ConversionResult { Success = true, OutputPath = outPath, Message = "Saved " + Path.GetFileName(outPath) };
            }

            if (srcExt == ".html" || srcExt == ".htm")
            {
                if (target.Id == "pdf")
                {
                    string md = MarkdownAndDataConverters.HtmlToMarkdown(content);
                    RenderHtmlOrMarkdownToPdf(content, MarkdownAndDataConverters.MarkdownToPdfBlocks(md), outPath, quality);
                }
                else if (target.Id == "md")
                {
                    File.WriteAllText(outPath, MarkdownAndDataConverters.HtmlToMarkdown(content), Encoding.UTF8);
                }
                else if (target.Id == "txt")
                {
                    File.WriteAllText(outPath, MarkdownAndDataConverters.HtmlToPlainText(content), Encoding.UTF8);
                }
                return new ConversionResult { Success = true, OutputPath = outPath, Message = "Saved " + Path.GetFileName(outPath) };
            }

            if (DataExts.Contains(srcExt))
            {
                if (target.Id == "pdf")
                {
                    string html = MarkdownAndDataConverters.ConvertStructuredData(content, srcExt, "html", stem, quality);
                    string txt = MarkdownAndDataConverters.ConvertStructuredData(content, srcExt, "txt", stem, quality);
                    RenderHtmlOrMarkdownToPdf(html, PlainTextToPdfBlocks(txt, stem), outPath, quality);
                }
                else
                {
                    string converted = MarkdownAndDataConverters.ConvertStructuredData(content, srcExt, target.Id, stem, quality);
                    File.WriteAllText(outPath, converted, Encoding.UTF8);
                }
                return new ConversionResult { Success = true, OutputPath = outPath, Message = "Saved " + Path.GetFileName(outPath) };
            }

            // Plain text / code files
            if (target.Id == "md")
            {
                string md = (srcExt == ".txt" || srcExt == ".log")
                    ? "# " + stem + "\n\n" + content
                    : "# " + Path.GetFileName(inputPath) + "\n\n```" + srcExt.TrimStart('.') + "\n" + content + "\n```\n";
                File.WriteAllText(outPath, md, Encoding.UTF8);
            }
            else if (target.Id == "html")
            {
                string md = (srcExt == ".txt" || srcExt == ".log")
                    ? "# " + stem + "\n\n" + content
                    : "# " + Path.GetFileName(inputPath) + "\n\n```" + srcExt.TrimStart('.') + "\n" + content + "\n```\n";
                File.WriteAllText(outPath, MarkdownAndDataConverters.MarkdownToHtml(md, stem, quality), Encoding.UTF8);
            }
            else if (target.Id == "pdf")
            {
                string md = (srcExt == ".txt" || srcExt == ".log")
                    ? content
                    : "# " + Path.GetFileName(inputPath) + "\n\n```\n" + content + "\n```\n";
                string html = MarkdownAndDataConverters.MarkdownToHtml(md, stem, quality);
                var blocks = (srcExt == ".txt" || srcExt == ".log") ? PlainTextToPdfBlocks(content, stem) : MarkdownAndDataConverters.MarkdownToPdfBlocks(md);
                RenderHtmlOrMarkdownToPdf(html, blocks, outPath, quality);
            }
            else if (target.Id == "txt")
            {
                File.WriteAllText(outPath, content, Encoding.UTF8);
            }

            return new ConversionResult { Success = true, OutputPath = outPath, Message = "Saved " + Path.GetFileName(outPath) };
        }

        private static void RenderHtmlOrMarkdownToPdf(string html, List<NativePdfWriter.StyledBlock> fallbackBlocks, string outPdfPath, QualityPreset quality)
        {
            // Try Microsoft Edge headless first for CSS-perfect PDF (especially Bal / HQ)
            string edgePath = FindEdgeExecutable();
            if (edgePath != null && quality != QualityPreset.Fast)
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "rc_edge_" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(tmpDir);
                    string tmpHtml = Path.Combine(tmpDir, "doc.html");
                    string userData = Path.Combine(tmpDir, "ud");
                    File.WriteAllText(tmpHtml, html, Encoding.UTF8);
                    string fileUri = new Uri(tmpHtml).AbsoluteUri;
                    var psi = new ProcessStartInfo
                    {
                        FileName = edgePath,
                        Arguments = string.Format("--headless=new --disable-gpu --no-pdf-header-footer --user-data-dir=\"{0}\" --print-to-pdf=\"{1}\" \"{2}\"", userData, outPdfPath, fileUri),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardError = true,
                        RedirectStandardOutput = true
                    };
                    using (var proc = Process.Start(psi))
                    {
                        if (proc != null)
                        {
                            if (!proc.WaitForExit(6000))
                            {
                                try { proc.Kill(); } catch { }
                            }
                            else if (File.Exists(outPdfPath) && new FileInfo(outPdfPath).Length > 500)
                            {
                                return;
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
                }
            }

            // Reliable native C# PDF fallback (zero external dependencies)
            NativePdfWriter.WriteStyledBlocksToPdf(fallbackBlocks, outPdfPath, quality);
        }

        private static List<NativePdfWriter.StyledBlock> PlainTextToPdfBlocks(string text, string title)
        {
            var blocks = new List<NativePdfWriter.StyledBlock>();
            blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.H1, Text = title });
            foreach (string rawLine in (text ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(rawLine))
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Blank, Text = "" });
                else
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Body, Text = rawLine });
            }
            return blocks;
        }

        private static void ConvertImageFile(string inputPath, string outputPath, string targetId, QualityPreset quality)
        {
            using (var srcBmp = LoadBitmapAny(inputPath))
            {
                if (targetId == "ico")
                {
                    WriteMultiSizeIco(srcBmp, outputPath, quality);
                    return;
                }

                if (targetId == "jpg")
                {
                    using (var flattened = new Bitmap(srcBmp.Width, srcBmp.Height, PixelFormat.Format24bppRgb))
                    {
                        using (var g = Graphics.FromImage(flattened))
                        {
                            g.Clear(Color.White);
                            g.CompositingQuality = quality == QualityPreset.Fast ? CompositingQuality.HighSpeed : CompositingQuality.HighQuality;
                            g.InterpolationMode = quality == QualityPreset.Fast ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
                            g.DrawImage(srcBmp, 0, 0, srcBmp.Width, srcBmp.Height);
                        }
                        long qVal = quality == QualityPreset.Fast ? 68L : (quality == QualityPreset.Bal ? 86L : 96L);
                        var jpegCodec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
                        if (jpegCodec != null)
                        {
                            using (var ep = new EncoderParameters(1))
                            {
                                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, qVal);
                                flattened.Save(outputPath, jpegCodec, ep);
                            }
                        }
                        else flattened.Save(outputPath, ImageFormat.Jpeg);
                    }
                    return;
                }

                ImageFormat fmt = ImageFormat.Png;
                if (targetId == "bmp") fmt = ImageFormat.Bmp;
                else if (targetId == "gif") fmt = ImageFormat.Gif;
                else if (targetId == "tiff") fmt = ImageFormat.Tiff;
                srcBmp.Save(outputPath, fmt);
            }
        }

        private static Bitmap LoadBitmapAny(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".ico")
            {
                using (var ico = new Icon(path, 256, 256))
                {
                    return ico.ToBitmap();
                }
            }
            if (ext == ".webp")
            {
                // Decode via WPF WIC (supports WebP when Windows WebP Imaging Extension is present)
                using (var fs = File.OpenRead(path))
                {
                    var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
                        fs,
                        System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                        System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    var frame = decoder.Frames[0];
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(frame);
                    using (var ms = new MemoryStream())
                    {
                        enc.Save(ms);
                        ms.Position = 0;
                        return new Bitmap(ms);
                    }
                }
            }
            using (var fs = File.OpenRead(path))
            using (var temp = Image.FromStream(fs))
            {
                return new Bitmap(temp);
            }
        }

        private static void WriteMultiSizeIco(Bitmap src, string outPath, QualityPreset quality)
        {
            int[] sizes = quality == QualityPreset.Fast
                ? new[] { 32, 48 }
                : (quality == QualityPreset.Bal ? new[] { 16, 32, 48, 64 } : new[] { 16, 32, 48, 64, 128, 256 });

            var pngImages = new List<byte[]>();
            foreach (int sz in sizes)
            {
                using (var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                        double scale = Math.Min((double)sz / src.Width, (double)sz / src.Height);
                        int dw = Math.Max(1, (int)Math.Round(src.Width * scale));
                        int dh = Math.Max(1, (int)Math.Round(src.Height * scale));
                        int dx = (sz - dw) / 2;
                        int dy = (sz - dh) / 2;
                        g.DrawImage(src, dx, dy, dw, dh);
                    }
                    using (var ms = new MemoryStream())
                    {
                        bmp.Save(ms, ImageFormat.Png);
                        pngImages.Add(ms.ToArray());
                    }
                }
            }

            using (var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write((ushort)0); // reserved
                bw.Write((ushort)1); // type = icon
                bw.Write((ushort)sizes.Length);

                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte dim = sizes[i] >= 256 ? (byte)0 : (byte)sizes[i];
                    bw.Write(dim);
                    bw.Write(dim);
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)pngImages[i].Length);
                    bw.Write((uint)offset);
                    offset += pngImages[i].Length;
                }
                foreach (var bytes in pngImages) bw.Write(bytes);
            }
        }

        private static void CreateZipArchive(string[] inputs, string outZip, QualityPreset quality)
        {
            CompressionLevel level = quality == QualityPreset.Fast ? CompressionLevel.Fastest : CompressionLevel.Optimal;
            if (File.Exists(outZip)) File.Delete(outZip);
            using (var zip = ZipFile.Open(outZip, ZipArchiveMode.Create))
            {
                foreach (string input in inputs)
                {
                    if (File.Exists(input))
                    {
                        zip.CreateEntryFromFile(input, Path.GetFileName(input), level);
                    }
                    else if (Directory.Exists(input))
                    {
                        string rootName = Path.GetFileName(input.TrimEnd('\\', '/'));
                        foreach (string file in Directory.GetFiles(input, "*", SearchOption.AllDirectories))
                        {
                            string rel = file.Substring(input.Length).TrimStart('\\', '/');
                            zip.CreateEntryFromFile(file, Path.Combine(rootName, rel).Replace('\\', '/'), level);
                        }
                    }
                }
            }
        }

        private static void CreateTarArchive(string[] inputs, string outTar, string kind, QualityPreset quality)
        {
            // Check if inputs all share same parent directory so tar creates clean relative entries
            string parentDir = Path.GetDirectoryName(inputs[0].TrimEnd('\\', '/')) ?? Environment.CurrentDirectory;
            string tarExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe");
            if (!File.Exists(tarExe)) tarExe = "tar.exe";

            string flag = kind == "tar.zst" ? "--zstd -cf" : (kind == "tar.gz" ? "-czf" : "-cf");
            var quotedItems = string.Join(" ", inputs.Select(p => "\"" + Path.GetFileName(p.TrimEnd('\\', '/')) + "\""));
            var psi = new ProcessStartInfo
            {
                FileName = tarExe,
                Arguments = string.Format("{0} \"{1}\" {2}", flag, outTar, quotedItems),
                WorkingDirectory = parentDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            if (kind == "tar.zst")
            {
                psi.EnvironmentVariables["ZSTD_CLEVEL"] = quality == QualityPreset.Fast ? "1" : (quality == QualityPreset.Bal ? "6" : "19");
            }
            using (var proc = Process.Start(psi))
            {
                string err = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                if (proc.ExitCode != 0)
                {
                    throw new Exception("tar.exe failed: " + (string.IsNullOrWhiteSpace(err) ? ("Exit code " + proc.ExitCode) : err.Trim()));
                }
            }
        }

        private static void ExtractArchive(string archivePath, string outDir)
        {
            Directory.CreateDirectory(outDir);
            string ext = GetCompoundExtension(archivePath);
            if (ext == ".zip")
            {
                ZipFile.ExtractToDirectory(archivePath, outDir);
                return;
            }
            string tarExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe");
            if (!File.Exists(tarExe)) tarExe = "tar.exe";
            var psi = new ProcessStartInfo
            {
                FileName = tarExe,
                Arguments = string.Format("-xf \"{0}\" -C \"{1}\"", archivePath, outDir),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            using (var proc = Process.Start(psi))
            {
                string err = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                if (proc.ExitCode != 0)
                {
                    throw new Exception("Extraction failed: " + (string.IsNullOrWhiteSpace(err) ? ("Exit code " + proc.ExitCode) : err.Trim()));
                }
            }
        }

        private static void ConvertMediaWithFfmpeg(string inputPath, string outputPath, string targetId, QualityPreset quality)
        {
            string ffmpeg = FindFfmpeg();
            if (ffmpeg == null) throw new Exception("FFmpeg is not installed.");

            string args;
            if (targetId == "mp3")
            {
                string br = quality == QualityPreset.Fast ? "128k" : (quality == QualityPreset.Bal ? "192k" : "320k");
                args = string.Format("-y -i \"{0}\" -vn -b:a {1} \"{2}\"", inputPath, br, outputPath);
            }
            else if (targetId == "wav")
            {
                args = string.Format("-y -i \"{0}\" -vn \"{1}\"", inputPath, outputPath);
            }
            else if (targetId == "flac")
            {
                args = string.Format("-y -i \"{0}\" -vn -c:a flac \"{1}\"", inputPath, outputPath);
            }
            else if (targetId == "m4a")
            {
                string br = quality == QualityPreset.Fast ? "128k" : (quality == QualityPreset.Bal ? "192k" : "256k");
                args = string.Format("-y -i \"{0}\" -vn -c:a aac -b:a {1} \"{2}\"", inputPath, br, outputPath);
            }
            else if (targetId == "ogg")
            {
                string q = quality == QualityPreset.Fast ? "3" : (quality == QualityPreset.Bal ? "5" : "8");
                args = string.Format("-y -i \"{0}\" -vn -c:a libvorbis -q:a {1} \"{2}\"", inputPath, q, outputPath);
            }
            else if (targetId == "gif")
            {
                int fps = quality == QualityPreset.Fast ? 10 : (quality == QualityPreset.Bal ? 15 : 24);
                int w = quality == QualityPreset.Fast ? 360 : (quality == QualityPreset.Bal ? 480 : 640);
                args = string.Format("-y -i \"{0}\" -vf \"fps={1},scale={2}:-1:flags=lanczos\" \"{3}\"", inputPath, fps, w, outputPath);
            }
            else if (targetId == "webm")
            {
                string crf = quality == QualityPreset.Fast ? "36" : (quality == QualityPreset.Bal ? "30" : "22");
                args = string.Format("-y -i \"{0}\" -c:v libvpx-vp9 -crf {1} -b:v 0 -c:a libopus \"{2}\"", inputPath, crf, outputPath);
            }
            else
            {
                string preset = quality == QualityPreset.Fast ? "veryfast" : (quality == QualityPreset.Bal ? "medium" : "slow");
                string crf = quality == QualityPreset.Fast ? "26" : (quality == QualityPreset.Bal ? "22" : "18");
                args = string.Format("-y -i \"{0}\" -c:v libx264 -preset {1} -crf {2} -c:a aac \"{3}\"", inputPath, preset, crf, outputPath);
            }

            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            using (var proc = Process.Start(psi))
            {
                string err = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                if (proc.ExitCode != 0) throw new Exception("FFmpeg failed: " + err);
            }
        }

        public static string FindEdgeExecutable()
        {
            string[] candidates =
            {
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe"
            };
            return candidates.FirstOrDefault(File.Exists);
        }

        public static string FindFfmpeg()
        {
            string localTool = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RadialConvert", "tools", "ffmpeg.exe");
            if (File.Exists(localTool)) return localTool;
            string appDirTool = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            if (File.Exists(appDirTool)) return appDirTool;

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                try
                {
                    string candidate = Path.Combine(dir.Trim(), "ffmpeg.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }
            return null;
        }

        private static string GetUniqueArchivePath(SelectionInfo info, string ext, string parentDir)
        {
            string stem = info.IsMulti
                ? ("Archive_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"))
                : (info.IsDirectory
                    ? Path.GetFileName(info.Paths[0].TrimEnd('\\', '/'))
                    : StripCompoundExtension(Path.GetFileName(info.Paths[0])));
            return GetUniqueFilePath(Path.Combine(parentDir, stem + ext));
        }

        public static string GetUniqueFilePath(string desiredPath)
        {
            if (!File.Exists(desiredPath)) return desiredPath;
            string dir = Path.GetDirectoryName(desiredPath) ?? Environment.CurrentDirectory;
            string ext = GetCompoundExtension(desiredPath);
            string name = Path.GetFileName(desiredPath);
            string stem = ext.Length > 0 && name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)
                ? name.Substring(0, name.Length - ext.Length)
                : Path.GetFileNameWithoutExtension(desiredPath);
            int i = 1;
            while (true)
            {
                string candidate = Path.Combine(dir, string.Format("{0} ({1}){2}", stem, i, ext));
                if (!File.Exists(candidate)) return candidate;
                i++;
            }
        }

        private static string GetUniqueDirectoryPath(string desiredDir)
        {
            if (!Directory.Exists(desiredDir)) return desiredDir;
            int i = 1;
            while (true)
            {
                string candidate = string.Format("{0} ({1})", desiredDir, i);
                if (!Directory.Exists(candidate)) return candidate;
                i++;
            }
        }

        public static string GetCompoundExtension(string path)
        {
            string lower = (path ?? "").ToLowerInvariant();
            string[] compounds = { ".tar.zst", ".tar.gz", ".tar.bz2", ".tar.xz" };
            foreach (string c in compounds)
            {
                if (lower.EndsWith(c)) return c;
            }
            return Path.GetExtension(lower);
        }

        private static string StripCompoundExtension(string fileName)
        {
            string ext = GetCompoundExtension(fileName);
            if (!string.IsNullOrEmpty(ext) && fileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                return fileName.Substring(0, fileName.Length - ext.Length);
            return Path.GetFileNameWithoutExtension(fileName);
        }

        private static FileCategory ClassifyExtension(string ext)
        {
            if (ImageExts.Contains(ext)) return FileCategory.Image;
            if (ArchiveExts.Contains(ext)) return FileCategory.Archive;
            if (DataExts.Contains(ext)) return FileCategory.Data;
            if (AudioExts.Contains(ext)) return FileCategory.Audio;
            if (VideoExts.Contains(ext)) return FileCategory.Video;
            if (ext == ".md" || ext == ".markdown" || ext == ".txt" || ext == ".html" || ext == ".htm" || ext == ".pdf" || ext == ".docx" || ext == ".rtf" || ext == ".log")
                return FileCategory.Document;
            if (IsLikelyTextFile(ext)) return FileCategory.Document;
            return FileCategory.Other;
        }

        private static bool IsLikelyTextFile(string ext)
        {
            string[] codeExts = { ".cs", ".py", ".js", ".ts", ".jsx", ".tsx", ".css", ".scss", ".sql", ".ps1", ".bat", ".sh", ".ini", ".cfg", ".conf", ".toml", ".java", ".cpp", ".c", ".h", ".go", ".rs" };
            return codeExts.Contains(ext);
        }

        private static long GetDirectorySize(string dir, int maxFiles)
        {
            long sum = 0;
            try
            {
                int count = 0;
                foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    sum += new FileInfo(f).Length;
                    if (++count >= maxFiles) break;
                }
            }
            catch { }
            return sum;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
            return (mb / 1024.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " GB";
        }
    }
}
