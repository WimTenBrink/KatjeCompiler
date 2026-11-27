using System.Net;
using System.Xml.Linq;

namespace KatjeCompiler.Services;

internal static class MarkdownRichTextRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseSoftlineBreakAsHardlineBreak()
        .DisableHtml()
        .Build();
    private const int TableWidthTwips = 10800;

    public static string Render(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        string html = Markdown.ToHtml(markdown, Pipeline);
        XDocument document = XDocument.Parse($"<root>{html}</root>", LoadOptions.PreserveWhitespace);
        var rtf = new StringBuilder(@"{\rtf1\ansi\deff0\paperw12240\margl720\margr720{\fonttbl{\f0 Segoe UI;}{\f1 Consolas;}}{\colortbl;\red32\green33\blue36;\red240\green242\blue245;\red220\green228\blue238;}");
        foreach (XNode node in document.Root!.Nodes()) AppendNode(rtf, node);
        rtf.Append('}');
        return rtf.ToString();
    }

    private static void AppendNode(StringBuilder rtf, XNode node)
    {
        if (node is XText text)
        {
            if (!string.IsNullOrWhiteSpace(text.Value)) AppendText(rtf, text.Value);
            return;
        }
        if (node is not XElement element) return;
        string tag = element.Name.LocalName;
        if (tag.Length == 2 && tag[0] == 'h' && char.IsDigit(tag[1]))
        {
            int level = tag[1] - '0';
            rtf.Append($@"\par\sb180\sa100\b\fs{Math.Max(24, 40 - level * 3)} ");
            AppendChildren(rtf, element);
            rtf.Append(@"\b0\fs20\sb0\sa0\par ");
            return;
        }

        switch (tag)
        {
            case "table": AppendTable(rtf, element); break;
            case "p": rtf.Append(@"\par "); AppendChildren(rtf, element); rtf.Append(@"\par "); break;
            case "strong": case "b": rtf.Append(@"{\b "); AppendChildren(rtf, element); rtf.Append('}'); break;
            case "em": case "i": rtf.Append(@"{\i "); AppendChildren(rtf, element); rtf.Append('}'); break;
            case "del": case "s": rtf.Append(@"{\strike "); AppendChildren(rtf, element); rtf.Append('}'); break;
            case "code": rtf.Append(@"{\f1\fs18\highlight2 "); AppendChildren(rtf, element); rtf.Append('}'); break;
            case "pre": rtf.Append(@"\par\li240{\f1\fs18\highlight2 "); AppendChildren(rtf, element); rtf.Append(@"}\li0\par "); break;
            case "blockquote": rtf.Append(@"\par\li360 "); AppendChildren(rtf, element); rtf.Append(@"\li0\par "); break;
            case "ul": case "ol":
                int number = 1;
                foreach (XElement item in element.Elements("li"))
                {
                    rtf.Append(@"\par\li360\fi-240 ");
                    if (tag == "ol") rtf.Append(number++).Append(". ");
                    else rtf.Append(@"\bullet\tab ");
                    AppendChildren(rtf, item);
                    rtf.Append(@"\li0\fi0 ");
                }
                rtf.Append(@"\par ");
                break;
            case "br": rtf.Append(@"\line "); break;
            case "hr": rtf.Append(@"\par\brdrb\brdrs\brdrw10\brsp20\par "); break;
            case "a":
                rtf.Append(@"{\ul\cf1 ");
                AppendChildren(rtf, element);
                rtf.Append('}');
                if (element.Attribute("href") is XAttribute href && !string.IsNullOrWhiteSpace(href.Value))
                    rtf.Append(" (").Append(EscapePlainText(href.Value)).Append(')');
                break;
            default: AppendChildren(rtf, element); break;
        }
    }

    private static void AppendTable(StringBuilder rtf, XElement table)
    {
        List<XElement> rows = table.Descendants("tr").ToList();
        int columnCount = rows.Select(row => row.Elements().Count(cell => cell.Name.LocalName is "th" or "td"))
            .DefaultIfEmpty(0).Max();
        if (columnCount == 0) return;

        int[] boundaries = Enumerable.Range(1, columnCount)
            .Select(index => TableWidthTwips * index / columnCount)
            .ToArray();
        foreach (XElement row in rows)
        {
            List<XElement> cells = row.Elements().Where(cell => cell.Name.LocalName is "th" or "td").ToList();
            rtf.Append(@"\trowd\trgaph90\trleft0");
            for (int index = 0; index < columnCount; index++)
            {
                rtf.Append(@"\clvertalt\clbrdrt\brdrs\brdrw10\clbrdrl\brdrs\brdrw10\clbrdrb\brdrs\brdrw10\clbrdrr\brdrs\brdrw10");
                if (index < cells.Count && cells[index].Name.LocalName == "th") rtf.Append(@"\clcbpat3");
                rtf.Append(@"\cellx").Append(boundaries[index]);
            }
            for (int index = 0; index < columnCount; index++)
            {
                rtf.Append(@"\intbl\f0\fs20\cf1 ");
                if (index < cells.Count)
                {
                    if (cells[index].Name.LocalName == "th") rtf.Append(@"\b ");
                    AppendChildren(rtf, cells[index]);
                    if (cells[index].Name.LocalName == "th") rtf.Append(@"\b0 ");
                }
                rtf.Append(@"\cell ");
            }
            rtf.Append(@"\row\pard\sa60 ");
        }
        rtf.Append(@"\par ");
    }

    private static void AppendChildren(StringBuilder rtf, XElement element)
    {
        foreach (XNode child in element.Nodes()) AppendNode(rtf, child);
    }

    private static string EscapePlainText(string value)
    {
        var escaped = new StringBuilder(value.Length);
        AppendRtfText(escaped, value);
        return escaped.ToString();
    }

    private static void AppendText(StringBuilder rtf, string value) => AppendRtfText(rtf, WebUtility.HtmlDecode(value));

    private static void AppendRtfText(StringBuilder rtf, string value)
    {
        foreach (char character in value)
            switch (character)
            {
                case '\\': rtf.Append(@"\\"); break;
                case '{': rtf.Append(@"\{"); break;
                case '}': rtf.Append(@"\}"); break;
                case '\r': break;
                case '\n': rtf.Append(@"\line "); break;
                case '\t': rtf.Append(@"\tab "); break;
                default:
                    if (character < 0x20) continue;
                    if (character > 0x7e) rtf.Append(@"\u").Append(unchecked((short)character)).Append('?');
                    else rtf.Append(character);
                    break;
            }
    }
}
