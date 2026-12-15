using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml.Linq;

namespace RadialConvert
{
    public static class MarkdownAndDataConverters
    {
        public static string MarkdownToHtml(string markdown, string title, QualityPreset quality)
        {
            var sb = new StringBuilder();
            var lines = NormalizeNewlines(markdown).Split('\n');
            bool inCode = false;
            string codeLang = "";
            bool inUl = false;
            bool inOl = false;
            bool inTable = false;
            bool tableHeaderDone = false;

            Action closeLists = () =>
            {
                if (inUl) { sb.AppendLine("</ul>"); inUl = false; }
                if (inOl) { sb.AppendLine("</ol>"); inOl = false; }
                if (inTable) { sb.AppendLine("</tbody></table>"); inTable = false; tableHeaderDone = false; }
            };

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                string trimmed = raw.Trim();

                if (trimmed.StartsWith("```"))
                {
                    closeLists();
                    if (!inCode)
                    {
                        inCode = true;
                        codeLang = trimmed.Length > 3 ? trimmed.Substring(3).Trim() : "";
                        sb.AppendFormat("<pre><code class=\"language-{0}\">", WebUtility.HtmlEncode(codeLang));
                    }
                    else
                    {
                        inCode = false;
                        sb.AppendLine("</code></pre>");
                    }
                    continue;
                }

                if (inCode)
                {
                    sb.AppendLine(WebUtility.HtmlEncode(raw));
                    continue;
                }

                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    closeLists();
                    continue;
                }

                if (Regex.IsMatch(trimmed, @"^(-{3,}|\*{3,}|_{3,})$"))
                {
                    closeLists();
                    sb.AppendLine("<hr />");
                    continue;
                }

                var hMatch = Regex.Match(trimmed, @"^(#{1,6})\s+(.+)$");
                if (hMatch.Success)
                {
                    closeLists();
                    int level = hMatch.Groups[1].Value.Length;
                    sb.AppendFormat("<h{0}>{1}</h{0}>\n", level, FormatInlineMarkdown(hMatch.Groups[2].Value));
                    continue;
                }

                if (trimmed.StartsWith(">"))
                {
                    closeLists();
                    string q = trimmed.Length > 1 ? trimmed.Substring(1).TrimStart() : "";
                    sb.AppendFormat("<blockquote><p>{0}</p></blockquote>\n", FormatInlineMarkdown(q));
                    continue;
                }

                if (trimmed.Contains("|") && (trimmed.StartsWith("|") || (i + 1 < lines.Length && Regex.IsMatch(lines[i + 1].Trim(), @"^\|?[\s:-]+\|[\s|:-]*$"))))
                {
                    if (Regex.IsMatch(trimmed, @"^\|?[\s:-]+\|[\s|:-]*$"))
                    {
                        tableHeaderDone = true;
                        continue;
                    }
                    var cells = SplitTableRow(trimmed);
                    if (!inTable)
                    {
                        if (inUl) { sb.AppendLine("</ul>"); inUl = false; }
                        if (inOl) { sb.AppendLine("</ol>"); inOl = false; }
                        inTable = true;
                        tableHeaderDone = false;
                        sb.AppendLine("<table><thead><tr>");
                        foreach (string c in cells) sb.AppendFormat("<th>{0}</th>", FormatInlineMarkdown(c));
                        sb.AppendLine("</tr></thead><tbody>");
                        continue;
                    }
                    else
                    {
                        if (!tableHeaderDone) tableHeaderDone = true;
                        sb.Append("<tr>");
                        foreach (string c in cells) sb.AppendFormat("<td>{0}</td>", FormatInlineMarkdown(c));
                        sb.AppendLine("</tr>");
                        continue;
                    }
                }
                else if (inTable)
                {
                    sb.AppendLine("</tbody></table>");
                    inTable = false;
                    tableHeaderDone = false;
                }

                var ulMatch = Regex.Match(raw, @"^\s*[-*+]\s+(.+)$");
                if (ulMatch.Success)
                {
                    if (inOl) { sb.AppendLine("</ol>"); inOl = false; }
                    if (!inUl) { sb.AppendLine("<ul>"); inUl = true; }
                    sb.AppendFormat("<li>{0}</li>\n", FormatInlineMarkdown(ulMatch.Groups[1].Value));
                    continue;
                }

                var olMatch = Regex.Match(raw, @"^\s*\d+\.\s+(.+)$");
                if (olMatch.Success)
                {
                    if (inUl) { sb.AppendLine("</ul>"); inUl = false; }
                    if (!inOl) { sb.AppendLine("<ol>"); inOl = true; }
                    sb.AppendFormat("<li>{0}</li>\n", FormatInlineMarkdown(olMatch.Groups[1].Value));
                    continue;
                }

                closeLists();
                sb.AppendFormat("<p>{0}</p>\n", FormatInlineMarkdown(trimmed));
            }

            if (inCode) sb.AppendLine("</code></pre>");
            closeLists();

            string css = GetHtmlCss(quality);
            return string.Format(
                "<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\" />\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />\n<title>{0}</title>\n<style>\n{1}\n</style>\n</head>\n<body>\n<main class=\"container\">\n{2}\n</main>\n</body>\n</html>",
                WebUtility.HtmlEncode(title), css, sb.ToString());
        }

        public static List<NativePdfWriter.StyledBlock> MarkdownToPdfBlocks(string markdown)
        {
            var blocks = new List<NativePdfWriter.StyledBlock>();
            var lines = NormalizeNewlines(markdown).Split('\n');
            bool inCode = false;

            foreach (string raw in lines)
            {
                string trimmed = raw.Trim();
                if (trimmed.StartsWith("```"))
                {
                    inCode = !inCode;
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Blank, Text = "" });
                    continue;
                }
                if (inCode)
                {
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Code, Text = raw });
                    continue;
                }
                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Blank, Text = "" });
                    continue;
                }
                if (Regex.IsMatch(trimmed, @"^(-{3,}|\*{3,}|_{3,})$"))
                {
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Hr, Text = "" });
                    continue;
                }
                var hMatch = Regex.Match(trimmed, @"^(#{1,6})\s+(.+)$");
                if (hMatch.Success)
                {
                    int lvl = hMatch.Groups[1].Value.Length;
                    var kind = lvl == 1 ? NativePdfWriter.TextLineKind.H1 : (lvl == 2 ? NativePdfWriter.TextLineKind.H2 : NativePdfWriter.TextLineKind.H3);
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = kind, Text = StripInlineMarkdown(hMatch.Groups[2].Value) });
                    continue;
                }
                if (trimmed.StartsWith(">"))
                {
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Quote, Text = StripInlineMarkdown(trimmed.Substring(1).Trim()) });
                    continue;
                }
                var ulMatch = Regex.Match(raw, @"^\s*[-*+]\s+(.+)$");
                if (ulMatch.Success)
                {
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Bullet, Text = "* " + StripInlineMarkdown(ulMatch.Groups[1].Value) });
                    continue;
                }
                var olMatch = Regex.Match(raw, @"^\s*(\d+\.)\s+(.+)$");
                if (olMatch.Success)
                {
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Bullet, Text = olMatch.Groups[1].Value + " " + StripInlineMarkdown(olMatch.Groups[2].Value) });
                    continue;
                }
                if (Regex.IsMatch(trimmed, @"^\|?[\s:-]+\|[\s|:-]*$")) continue;
                if (trimmed.StartsWith("|") && trimmed.EndsWith("|"))
                {
                    var cells = SplitTableRow(trimmed);
                    blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Body, Text = string.Join("  |  ", cells.Select(StripInlineMarkdown)) });
                    continue;
                }
                blocks.Add(new NativePdfWriter.StyledBlock { Kind = NativePdfWriter.TextLineKind.Body, Text = StripInlineMarkdown(trimmed) });
            }
            return blocks;
        }

        public static string MarkdownToPlainText(string markdown, QualityPreset quality)
        {
            var sb = new StringBuilder();
            var lines = NormalizeNewlines(markdown).Split('\n');
            bool inCode = false;
            foreach (string raw in lines)
            {
                string trimmed = raw.Trim();
                if (trimmed.StartsWith("```"))
                {
                    inCode = !inCode;
                    if (quality != QualityPreset.Fast) sb.AppendLine("----------------------------------------");
                    continue;
                }
                if (inCode)
                {
                    sb.AppendLine(raw);
                    continue;
                }
                if (Regex.IsMatch(trimmed, @"^(-{3,}|\*{3,}|_{3,})$"))
                {
                    sb.AppendLine("----------------------------------------");
                    continue;
                }
                var hMatch = Regex.Match(trimmed, @"^(#{1,6})\s+(.+)$");
                if (hMatch.Success)
                {
                    string h = StripInlineMarkdown(hMatch.Groups[2].Value);
                    if (quality == QualityPreset.HQ && hMatch.Groups[1].Value.Length <= 2)
                    {
                        sb.AppendLine(h.ToUpperInvariant());
                        sb.AppendLine(new string(hMatch.Groups[1].Value.Length == 1 ? '=' : '-', Math.Min(h.Length, 60)));
                    }
                    else
                    {
                        sb.AppendLine(h);
                    }
                    continue;
                }
                sb.AppendLine(StripInlineMarkdown(raw));
            }
            return sb.ToString().TrimEnd() + Environment.NewLine;
        }

        public static string HtmlToPlainText(string html)
        {
            string s = Regex.Replace(html, @"<(script|style)[^>]*>[\s\S]*?</\1>", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<(br|hr)\s*/?>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</(p|div|h[1-6]|li|tr|blockquote|pre)>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<li[^>]*>", "• ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<td[^>]*>", "\t", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", "");
            s = WebUtility.HtmlDecode(s);
            s = Regex.Replace(s, @"\n{3,}", "\n\n");
            return s.Trim() + Environment.NewLine;
        }

        public static string HtmlToMarkdown(string html)
        {
            string s = Regex.Replace(html, @"<(script|style)[^>]*>[\s\S]*?</\1>", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<h1[^>]*>([\s\S]*?)</h1>", "\n# $1\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<h2[^>]*>([\s\S]*?)</h2>", "\n## $1\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<h3[^>]*>([\s\S]*?)</h3>", "\n### $1\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<h[4-6][^>]*>([\s\S]*?)</h[4-6]>", "\n#### $1\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<(strong|b)[^>]*>([\s\S]*?)</\1>", "**$2**", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<(em|i)[^>]*>([\s\S]*?)</\1>", "*$2*", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<pre[^>]*><code[^>]*>([\s\S]*?)</code></pre>", "\n```\n$1\n```\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<code[^>]*>([\s\S]*?)</code>", "`$1`", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<a[^>]*href=[""']([^""']+)[""'][^>]*>([\s\S]*?)</a>", "[$2]($1)", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<li[^>]*>([\s\S]*?)</li>", "- $1\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<blockquote[^>]*>([\s\S]*?)</blockquote>", "\n> $1\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<hr\s*/?>", "\n---\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</(p|div)>", "\n\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", "");
            s = WebUtility.HtmlDecode(s);
            s = Regex.Replace(s, @"\n{3,}", "\n\n");
            return s.Trim() + Environment.NewLine;
        }

        public static string DocxToPlainText(string docxPath)
        {
            using (var archive = ZipFile.OpenRead(docxPath))
            {
                var entry = archive.GetEntry("word/document.xml");
                if (entry == null) throw new InvalidDataException("Invalid DOCX: missing word/document.xml");
                using (var stream = entry.Open())
                {
                    var doc = XDocument.Load(stream);
                    XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                    var sb = new StringBuilder();
                    foreach (var p in doc.Descendants(w + "p"))
                    {
                        var text = string.Concat(p.Descendants(w + "t").Select(t => t.Value));
                        sb.AppendLine(text);
                    }
                    return sb.ToString();
                }
            }
        }

        public static string DocxToMarkdown(string docxPath)
        {
            using (var archive = ZipFile.OpenRead(docxPath))
            {
                var entry = archive.GetEntry("word/document.xml");
                if (entry == null) throw new InvalidDataException("Invalid DOCX: missing word/document.xml");
                using (var stream = entry.Open())
                {
                    var doc = XDocument.Load(stream);
                    XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                    var sb = new StringBuilder();
                    foreach (var p in doc.Descendants(w + "p"))
                    {
                        var pPr = p.Element(w + "pPr");
                        var pStyleEl = pPr != null ? pPr.Element(w + "pStyle") : null;
                        var valAttr = pStyleEl != null ? pStyleEl.Attribute(w + "val") : null;
                        string pStyle = valAttr != null ? valAttr.Value : "";
                        string line = string.Concat(p.Descendants(w + "t").Select(t => t.Value));
                        if (string.IsNullOrWhiteSpace(line)) { sb.AppendLine(); continue; }
                        if (pStyle.StartsWith("Heading1", StringComparison.OrdinalIgnoreCase)) sb.AppendLine("# " + line);
                        else if (pStyle.StartsWith("Heading2", StringComparison.OrdinalIgnoreCase)) sb.AppendLine("## " + line);
                        else if (pStyle.StartsWith("Heading3", StringComparison.OrdinalIgnoreCase)) sb.AppendLine("### " + line);
                        else if (pStyle.IndexOf("Title", StringComparison.OrdinalIgnoreCase) >= 0) sb.AppendLine("# " + line);
                        else if (pPr != null && pPr.Element(w + "numPr") != null) sb.AppendLine("- " + line);
                        else sb.AppendLine(line);
                    }
                    return sb.ToString();
                }
            }
        }

        // --- Structured Data Conversions (JSON / YAML / CSV / XML / HTML) ---

        public static string ConvertStructuredData(string inputContent, string srcExt, string targetExt, string title, QualityPreset quality)
        {
            object parsed = null;
            srcExt = srcExt.TrimStart('.').ToLowerInvariant();
            targetExt = targetExt.TrimStart('.').ToLowerInvariant();

            if (srcExt == "json")
            {
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                parsed = js.DeserializeObject(inputContent);
            }
            else if (srcExt == "csv" || srcExt == "tsv")
            {
                char delim = srcExt == "tsv" ? '\t' : ',';
                parsed = ParseCsvToList(inputContent, delim);
            }
            else if (srcExt == "xml")
            {
                var xdoc = XDocument.Parse(inputContent);
                parsed = XmlElementToObject(xdoc.Root);
            }
            else if (srcExt == "yaml" || srcExt == "yml")
            {
                parsed = ParseSimpleYaml(inputContent);
            }

            if (targetExt == "json")
            {
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                string raw = js.Serialize(parsed);
                return quality == QualityPreset.Fast ? raw : PrettyPrintJson(raw);
            }
            if (targetExt == "yaml" || targetExt == "yml")
            {
                var sb = new StringBuilder();
                WriteYaml(parsed, sb, 0);
                return sb.ToString();
            }
            if (targetExt == "csv")
            {
                return ToCsv(parsed);
            }
            if (targetExt == "xml")
            {
                var root = new XElement("root");
                AppendXmlValue(root, "item", parsed);
                return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + root.ToString();
            }
            if (targetExt == "html")
            {
                return DataToHtml(parsed, title, quality);
            }
            if (targetExt == "txt")
            {
                var sb = new StringBuilder();
                WriteYaml(parsed, sb, 0);
                return sb.ToString();
            }
            throw new NotSupportedException("Unsupported target data format: " + targetExt);
        }

        private static List<Dictionary<string, object>> ParseCsvToList(string csv, char delimiter)
        {
            var rows = new List<List<string>>();
            var currentRow = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;

            string text = NormalizeNewlines(csv);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else field.Append(c);
                }
                else
                {
                    if (c == '"') inQuotes = true;
                    else if (c == delimiter) { currentRow.Add(field.ToString()); field.Clear(); }
                    else if (c == '\n')
                    {
                        currentRow.Add(field.ToString());
                        field.Clear();
                        if (currentRow.Any(x => x.Length > 0)) rows.Add(currentRow);
                        currentRow = new List<string>();
                    }
                    else field.Append(c);
                }
            }
            if (field.Length > 0 || currentRow.Count > 0)
            {
                currentRow.Add(field.ToString());
                if (currentRow.Any(x => x.Length > 0)) rows.Add(currentRow);
            }

            var result = new List<Dictionary<string, object>>();
            if (rows.Count == 0) return result;
            var headers = rows[0];
            for (int r = 1; r < rows.Count; r++)
            {
                var dict = new Dictionary<string, object>();
                for (int c = 0; c < headers.Count; c++)
                {
                    string h = string.IsNullOrWhiteSpace(headers[c]) ? ("col_" + c) : headers[c];
                    string val = c < rows[r].Count ? rows[r][c] : "";
                    dict[h] = val;
                }
                result.Add(dict);
            }
            return result;
        }

        private static string ToCsv(object parsed)
        {
            var rows = new List<Dictionary<string, object>>();
            var enumerable = parsed as IEnumerable;
            if (parsed is IDictionary<string, object>)
            {
                rows.Add(new Dictionary<string, object>((IDictionary<string, object>)parsed));
            }
            else if (enumerable != null && !(parsed is string))
            {
                foreach (var item in enumerable)
                {
                    var d = item as IDictionary<string, object>;
                    if (d != null) rows.Add(new Dictionary<string, object>(d));
                    else rows.Add(new Dictionary<string, object> { { "value", item } });
                }
            }
            else
            {
                rows.Add(new Dictionary<string, object> { { "value", parsed } });
            }

            if (rows.Count == 0) return "";
            var headers = new List<string>();
            foreach (var r in rows)
                foreach (var k in r.Keys)
                    if (!headers.Contains(k)) headers.Add(k);

            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", headers.Select(EscapeCsvField)));
            foreach (var r in rows)
            {
                sb.AppendLine(string.Join(",", headers.Select(h => EscapeCsvField(r.ContainsKey(h) ? ValueToScalarString(r[h]) : ""))));
            }
            return sb.ToString();
        }

        private static string EscapeCsvField(string s)
        {
            if (s == null) return "";
            if (s.Contains(",") || s.Contains("\"") || s.Contains("\n") || s.Contains("\r"))
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        private static object XmlElementToObject(XElement el)
        {
            if (el == null) return null;
            if (!el.HasElements && !el.HasAttributes) return el.Value;
            var dict = new Dictionary<string, object>();
            foreach (var attr in el.Attributes()) dict["@" + attr.Name.LocalName] = attr.Value;
            var groups = el.Elements().GroupBy(e => e.Name.LocalName);
            foreach (var g in groups)
            {
                var list = g.Select(XmlElementToObject).ToList();
                dict[g.Key] = list.Count == 1 ? list[0] : (object)list.ToArray();
            }
            if (!string.IsNullOrWhiteSpace(el.Value) && !el.HasElements) dict["#text"] = el.Value;
            return dict;
        }

        private static void AppendXmlValue(XElement parent, string name, object val)
        {
            string safeName = Regex.Replace(name ?? "item", @"[^A-Za-z0-9_.-]", "_");
            if (string.IsNullOrEmpty(safeName) || char.IsDigit(safeName[0])) safeName = "n_" + safeName;

            var dict = val as IDictionary<string, object>;
            var arr = val as IEnumerable;
            if (dict != null)
            {
                var el = new XElement(safeName);
                foreach (var kv in dict) AppendXmlValue(el, kv.Key, kv.Value);
                parent.Add(el);
            }
            else if (arr != null && !(val is string))
            {
                foreach (var item in arr) AppendXmlValue(parent, safeName, item);
            }
            else
            {
                parent.Add(new XElement(safeName, val == null ? "" : Convert.ToString(val, System.Globalization.CultureInfo.InvariantCulture)));
            }
        }

        private static object ParseSimpleYaml(string yaml)
        {
            var lines = NormalizeNewlines(yaml).Split('\n')
                .Where(l => !string.IsNullOrWhiteSpace(l) && !l.TrimStart().StartsWith("#"))
                .ToList();
            int idx = 0;
            return ParseYamlNode(lines, ref idx, 0);
        }

        private static object ParseYamlNode(List<string> lines, ref int idx, int minIndent)
        {
            if (idx >= lines.Count) return new Dictionary<string, object>();
            string first = lines[idx];
            int indent = first.TakeWhile(c => c == ' ').Count();
            if (first.TrimStart().StartsWith("- "))
            {
                var list = new List<object>();
                while (idx < lines.Count)
                {
                    string l = lines[idx];
                    int ind = l.TakeWhile(c => c == ' ').Count();
                    if (ind < indent || !l.TrimStart().StartsWith("- ")) break;
                    string rest = l.TrimStart().Substring(2).Trim();
                    idx++;
                    if (rest.Contains(": "))
                    {
                        var d = new Dictionary<string, object>();
                        int colon = rest.IndexOf(':');
                        d[rest.Substring(0, colon).Trim()] = ParseYamlScalar(rest.Substring(colon + 1).Trim());
                        while (idx < lines.Count && lines[idx].TakeWhile(c => c == ' ').Count() > ind && !lines[idx].TrimStart().StartsWith("- "))
                        {
                            string sub = lines[idx].Trim();
                            int c2 = sub.IndexOf(':');
                            if (c2 > 0) d[sub.Substring(0, c2).Trim()] = ParseYamlScalar(sub.Substring(c2 + 1).Trim());
                            idx++;
                        }
                        list.Add(d);
                    }
                    else if (string.IsNullOrEmpty(rest) && idx < lines.Count && lines[idx].TakeWhile(c => c == ' ').Count() > ind)
                    {
                        list.Add(ParseYamlNode(lines, ref idx, ind + 1));
                    }
                    else
                    {
                        list.Add(ParseYamlScalar(rest));
                    }
                }
                return list.ToArray();
            }

            var dict = new Dictionary<string, object>();
            while (idx < lines.Count)
            {
                string l = lines[idx];
                int ind = l.TakeWhile(c => c == ' ').Count();
                if (ind < minIndent) break;
                string tr = l.Trim();
                int colon = tr.IndexOf(':');
                if (colon <= 0) { idx++; continue; }
                string key = tr.Substring(0, colon).Trim().Trim('"', '\'');
                string val = tr.Substring(colon + 1).Trim();
                idx++;
                if (string.IsNullOrEmpty(val) && idx < lines.Count && lines[idx].TakeWhile(c => c == ' ').Count() > ind)
                {
                    dict[key] = ParseYamlNode(lines, ref idx, ind + 1);
                }
                else
                {
                    dict[key] = ParseYamlScalar(val);
                }
            }
            return dict;
        }

        private static object ParseYamlScalar(string s)
        {
            if (string.IsNullOrEmpty(s) || s == "null" || s == "~") return null;
            if (s == "true") return true;
            if (s == "false") return false;
            long lv;
            if (long.TryParse(s, out lv)) return lv;
            double dv;
            if (double.TryParse(s, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out dv)) return dv;
            return s.Trim('"', '\'');
        }

        private static void WriteYaml(object val, StringBuilder sb, int indent)
        {
            string pad = new string(' ', indent * 2);
            var dict = val as IDictionary<string, object>;
            var arr = val as IEnumerable;
            if (dict != null)
            {
                foreach (var kv in dict)
                {
                    if (kv.Value is IDictionary<string, object> || (kv.Value is IEnumerable && !(kv.Value is string)))
                    {
                        sb.AppendFormat("{0}{1}:\n", pad, kv.Key);
                        WriteYaml(kv.Value, sb, indent + 1);
                    }
                    else
                    {
                        sb.AppendFormat("{0}{1}: {2}\n", pad, kv.Key, FormatYamlScalar(kv.Value));
                    }
                }
            }
            else if (arr != null && !(val is string))
            {
                foreach (var item in arr)
                {
                    var d = item as IDictionary<string, object>;
                    if (d != null && d.Count > 0)
                    {
                        bool first = true;
                        foreach (var kv in d)
                        {
                            string prefix = first ? (pad + "- ") : (pad + "  ");
                            first = false;
                            if (kv.Value is IDictionary<string, object> || (kv.Value is IEnumerable && !(kv.Value is string)))
                            {
                                sb.AppendFormat("{0}{1}:\n", prefix, kv.Key);
                                WriteYaml(kv.Value, sb, indent + 2);
                            }
                            else
                            {
                                sb.AppendFormat("{0}{1}: {2}\n", prefix, kv.Key, FormatYamlScalar(kv.Value));
                            }
                        }
                    }
                    else if (item is IEnumerable && !(item is string))
                    {
                        sb.AppendFormat("{0}-\n", pad);
                        WriteYaml(item, sb, indent + 1);
                    }
                    else
                    {
                        sb.AppendFormat("{0}- {1}\n", pad, FormatYamlScalar(item));
                    }
                }
            }
            else
            {
                sb.AppendLine(pad + FormatYamlScalar(val));
            }
        }

        private static string FormatYamlScalar(object v)
        {
            if (v == null) return "null";
            if (v is bool) return ((bool)v) ? "true" : "false";
            if (v is int || v is long || v is double || v is decimal) return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
            string s = v.ToString();
            if (s == "" || s.Contains(":") || s.Contains("#") || s.Contains("\n") || s.StartsWith("-"))
                return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            return s;
        }

        private static string DataToHtml(object parsed, string title, QualityPreset quality)
        {
            var sb = new StringBuilder();
            var arr = parsed as IEnumerable;
            if (arr != null && !(parsed is string) && !(parsed is IDictionary<string, object>))
            {
                var rows = new List<Dictionary<string, object>>();
                foreach (var item in arr)
                {
                    var d = item as IDictionary<string, object>;
                    if (d != null) rows.Add(d as Dictionary<string, object> ?? new Dictionary<string, object>(d));
                }
                if (rows.Count > 0)
                {
                    var headers = new List<string>();
                    foreach (var r in rows) foreach (var k in r.Keys) if (!headers.Contains(k)) headers.Add(k);
                    sb.AppendLine("<table><thead><tr>");
                    foreach (var h in headers) sb.AppendFormat("<th>{0}</th>", WebUtility.HtmlEncode(h));
                    sb.AppendLine("</tr></thead><tbody>");
                    foreach (var r in rows)
                    {
                        sb.Append("<tr>");
                        foreach (var h in headers) sb.AppendFormat("<td>{0}</td>", WebUtility.HtmlEncode(r.ContainsKey(h) ? ValueToScalarString(r[h]) : ""));
                        sb.AppendLine("</tr>");
                    }
                    sb.AppendLine("</tbody></table>");
                }
                else
                {
                    sb.AppendFormat("<pre>{0}</pre>", WebUtility.HtmlEncode(PrettyPrintJson(new JavaScriptSerializer().Serialize(parsed))));
                }
            }
            else
            {
                sb.AppendFormat("<pre>{0}</pre>", WebUtility.HtmlEncode(PrettyPrintJson(new JavaScriptSerializer().Serialize(parsed))));
            }

            return string.Format(
                "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>{0}</title><style>{1}</style></head><body><main class=\"container\"><h1>{0}</h1>{2}</main></body></html>",
                WebUtility.HtmlEncode(title), GetHtmlCss(quality), sb.ToString());
        }

        private static string ValueToScalarString(object v)
        {
            if (v == null) return "";
            if (v is string) return (string)v;
            if (v is IDictionary<string, object> || (v is IEnumerable && !(v is string)))
                return new JavaScriptSerializer().Serialize(v);
            return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        public static string PrettyPrintJson(string json)
        {
            var sb = new StringBuilder();
            bool inString = false;
            int indent = 0;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"' && (i == 0 || json[i - 1] != '\\')) inString = !inString;
                if (inString) { sb.Append(c); continue; }
                if (c == '{' || c == '[')
                {
                    sb.Append(c).Append('\n').Append(new string(' ', ++indent * 2));
                }
                else if (c == '}' || c == ']')
                {
                    sb.Append('\n').Append(new string(' ', --indent * 2)).Append(c);
                }
                else if (c == ',')
                {
                    sb.Append(c).Append('\n').Append(new string(' ', indent * 2));
                }
                else if (c == ':')
                {
                    sb.Append(": ");
                }
                else if (!char.IsWhiteSpace(c))
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static string FormatInlineMarkdown(string text)
        {
            string s = WebUtility.HtmlEncode(text);
            s = Regex.Replace(s, @"`([^`]+)`", "<code>$1</code>");
            s = Regex.Replace(s, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
            s = Regex.Replace(s, @"__(.+?)__", "<strong>$1</strong>");
            s = Regex.Replace(s, @"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)", "<em>$1</em>");
            s = Regex.Replace(s, @"~~(.+?)~~", "<del>$1</del>");
            s = Regex.Replace(s, @"\[([^\]]+)\]\(([^)]+)\)", "<a href=\"$2\">$1</a>");
            return s;
        }

        private static string StripInlineMarkdown(string text)
        {
            string s = Regex.Replace(text, @"!\[([^\]]*)\]\([^)]+\)", "$1");
            s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]+\)", "$1");
            s = Regex.Replace(s, @"`([^`]+)`", "$1");
            s = Regex.Replace(s, @"(\*\*|__|~~|\*|_)(.+?)\1", "$2");
            return s;
        }

        private static List<string> SplitTableRow(string line)
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("|")) trimmed = trimmed.Substring(1);
            if (trimmed.EndsWith("|")) trimmed = trimmed.Substring(0, trimmed.Length - 1);
            return trimmed.Split('|').Select(c => c.Trim()).ToList();
        }

        private static string NormalizeNewlines(string s)
        {
            return (s ?? "").Replace("\r\n", "\n").Replace("\r", "\n");
        }

        private static string GetHtmlCss(QualityPreset quality)
        {
            if (quality == QualityPreset.Fast)
            {
                return "body { font-family: system-ui, sans-serif; margin: 24px; color: #111; line-height: 1.5; } pre { background: #f4f4f5; padding: 10px; overflow-x: auto; } table { border-collapse: collapse; } td, th { border: 1px solid #ddd; padding: 6px 10px; }";
            }
            if (quality == QualityPreset.Bal)
            {
                return "body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; color: #1e293b; background: #ffffff; margin: 0; padding: 32px 20px; line-height: 1.65; } .container { max-width: 820px; margin: 0 auto; } h1, h2, h3 { color: #0f172a; margin-top: 1.5em; } h1 { border-bottom: 1px solid #e2e8f0; padding-bottom: 0.3em; } code { background: #f1f5f9; padding: 2px 5px; border-radius: 4px; font-family: Consolas, monospace; font-size: 0.9em; } pre { background: #0f172a; color: #e2e8f0; padding: 14px; border-radius: 8px; overflow-x: auto; } pre code { background: none; color: inherit; padding: 0; } blockquote { border-left: 3px solid #0ea5e9; margin: 1em 0; padding: 0.2em 1em; color: #475569; background: #f8fafc; } table { width: 100%; border-collapse: collapse; margin: 1em 0; } th, td { border: 1px solid #cbd5e1; padding: 8px 12px; text-align: left; } th { background: #f1f5f9; }";
            }
            return "body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Inter, Roboto, sans-serif; color: #0f172a; background: #f8fafc; margin: 0; padding: 40px 24px; line-height: 1.72; } .container { max-width: 860px; margin: 0 auto; background: #ffffff; padding: 44px 52px; border-radius: 14px; box-shadow: 0 10px 30px rgba(15,23,42,0.06); } h1, h2, h3, h4 { color: #0b1220; font-weight: 700; letter-spacing: -0.015em; margin-top: 1.6em; margin-bottom: 0.5em; } h1 { font-size: 2.05em; border-bottom: 2px solid #e2e8f0; padding-bottom: 0.35em; margin-top: 0; } h2 { font-size: 1.45em; border-bottom: 1px solid #f1f5f9; padding-bottom: 0.25em; } code { background: #eff6ff; color: #0369a1; padding: 2px 6px; border-radius: 5px; font-family: 'Cascadia Code', Consolas, monospace; font-size: 0.88em; } pre { background: #0f172a; color: #e2e8f0; padding: 16px 20px; border-radius: 10px; overflow-x: auto; border: 1px solid #1e293b; } pre code { background: none; color: inherit; padding: 0; } blockquote { border-left: 4px solid #0284c7; margin: 1.2em 0; padding: 10px 16px; color: #334155; background: #f0f9ff; border-radius: 0 8px 8px 0; } table { width: 100%; border-collapse: collapse; margin: 1.4em 0; font-size: 0.94em; } th, td { border: 1px solid #e2e8f0; padding: 10px 14px; text-align: left; } th { background: #f8fafc; font-weight: 600; color: #0f172a; } tr:nth-child(even) td { background: #fcfcfd; } hr { border: none; border-top: 1px solid #e2e8f0; margin: 2em 0; } a { color: #0284c7; text-decoration: none; } a:hover { text-decoration: underline; } @media print { body { background: #fff; padding: 0; } .container { box-shadow: none; padding: 0; max-width: none; } }";
        }
    }
}
