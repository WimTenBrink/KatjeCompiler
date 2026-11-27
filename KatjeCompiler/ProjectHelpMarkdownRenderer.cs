using System.Net;

namespace KatjeCompiler;

internal static class ProjectHelpMarkdownRenderer
{
    internal sealed record Run(string Text, FontStyle Style = FontStyle.Regular, Color? Foreground = null, Color? Background = null, float? FontSize = null);

    private static readonly Regex InlinePattern = new(@"(`[^`]+`|\*\*.+?\*\*|__.+?__|(?<!\*)\*[^*]+?\*(?!\*)|(?<!_)_[^_]+?_(?!_)|\[[^\]]+\]\([^)]+\))", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TableSeparatorPattern = new(@"^\s*\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)+\|?\s*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IReadOnlyList<Run> Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var runs = new List<Run>();
        string[] lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var paragraph = new List<string>();
        bool inCode = false;
        var code = new StringBuilder();

        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            AppendInline(runs, string.Join(" ", paragraph).Trim());
            runs.Add(new Run(Environment.NewLine + Environment.NewLine));
            paragraph.Clear();
        }

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                if (inCode)
                {
                    string text = code.ToString().TrimEnd('\r', '\n');
                    runs.Add(new Run(text + Environment.NewLine, FontStyle.Regular, Color.FromArgb(35, 35, 35), Color.FromArgb(245, 245, 245), 9F));
                    code.Clear();
                    inCode = false;
                }
                else
                {
                    FlushParagraph();
                    inCode = true;
                }
                continue;
            }
            if (inCode)
            {
                code.AppendLine(line);
                continue;
            }
            if (string.IsNullOrWhiteSpace(line))
            {
                FlushParagraph();
                continue;
            }

            Match heading = Regex.Match(line, @"^(#{1,6})\s+(.+?)\s*#*\s*$", RegexOptions.CultureInvariant);
            if (heading.Success)
            {
                FlushParagraph();
                int level = heading.Groups[1].Length;
                float size = level switch { 1 => 18F, 2 => 15F, 3 => 13F, _ => 11F };
                runs.Add(new Run(heading.Groups[2].Value + Environment.NewLine + Environment.NewLine,
                    FontStyle.Bold, Color.FromArgb(35, 35, 35), FontSize: size));
                continue;
            }
            if (Regex.IsMatch(line, @"^\s{0,3}([-*_])(?:\s*\1){2,}\s*$", RegexOptions.CultureInvariant))
            {
                FlushParagraph();
                runs.Add(new Run("────────────────────────────────────────" + Environment.NewLine + Environment.NewLine, FontStyle.Regular, Color.Gray));
                continue;
            }
            if (i + 1 < lines.Length && line.Contains('|') && TableSeparatorPattern.IsMatch(lines[i + 1]))
            {
                FlushParagraph();
                string[] headers = SplitTableRow(line);
                AppendTableRow(runs, headers, FontStyle.Bold);
                i += 2;
                while (i < lines.Length && lines[i].Contains('|') && !string.IsNullOrWhiteSpace(lines[i]))
                    AppendTableRow(runs, SplitTableRow(lines[i++]), FontStyle.Regular);
                i--;
                runs.Add(new Run(Environment.NewLine));
                continue;
            }
            Match listItem = Regex.Match(line, @"^(\s*)([-+*]|\d+[.)])\s+(.+)$", RegexOptions.CultureInvariant);
            if (listItem.Success)
            {
                FlushParagraph();
                int indent = Math.Min(6, listItem.Groups[1].Length / 2);
                string marker = char.IsDigit(listItem.Groups[2].Value[0]) ? listItem.Groups[2].Value : "•";
                runs.Add(new Run(new string(' ', indent * 2) + marker + " "));
                AppendInline(runs, listItem.Groups[3].Value);
                runs.Add(new Run(Environment.NewLine));
                continue;
            }
            Match quote = Regex.Match(line, @"^\s*>\s?(.*)$", RegexOptions.CultureInvariant);
            if (quote.Success)
            {
                FlushParagraph();
                runs.Add(new Run("│ ", FontStyle.Bold, Color.Gray));
                AppendInline(runs, quote.Groups[1].Value, Color.FromArgb(90, 90, 90));
                runs.Add(new Run(Environment.NewLine + Environment.NewLine));
                continue;
            }
            paragraph.Add(line.Trim());
        }

        if (inCode)
            runs.Add(new Run(code.ToString().TrimEnd('\r', '\n') + Environment.NewLine, FontStyle.Regular, Color.FromArgb(35, 35, 35), Color.FromArgb(245, 245, 245), 9F));
        FlushParagraph();
        return runs;
    }

    public static void Display(RichTextBox control, IReadOnlyList<Run> runs)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(runs);
        control.SuspendLayout();
        try
        {
            control.Clear();
            foreach (Run run in runs)
            {
                int start = control.TextLength;
                control.AppendText(run.Text);
                control.Select(start, run.Text.Length);
                using var font = new Font(control.Font.FontFamily, run.FontSize ?? control.Font.Size, run.Style);
                control.SelectionFont = font;
                control.SelectionColor = run.Foreground ?? Color.FromArgb(35, 35, 35);
                control.SelectionBackColor = run.Background ?? Color.White;
            }
            control.Select(0, 0);
        }
        finally { control.ResumeLayout(); }
    }

    private static void AppendTableRow(List<Run> runs, IReadOnlyList<string> cells, FontStyle style)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            if (i > 0) runs.Add(new Run("  |  ", FontStyle.Regular, Color.Gray));
            AppendInline(runs, cells[i].Trim(), style: style);
        }
        runs.Add(new Run(Environment.NewLine));
    }

    private static string[] SplitTableRow(string line) => line.Trim().Trim('|').Split('|');

    private static void AppendInline(List<Run> runs, string text, Color? defaultForeground = null, FontStyle style = FontStyle.Regular)
    {
        int position = 0;
        foreach (Match match in InlinePattern.Matches(text))
        {
            if (match.Index > position)
                runs.Add(new Run(WebUtility.HtmlDecode(text[position..match.Index]), style, defaultForeground));
            string token = match.Value;
            if (token[0] == '`')
                runs.Add(new Run(token[1..^1], style, Color.FromArgb(120, 45, 20), Color.FromArgb(245, 245, 245), 9F));
            else if (token.StartsWith("**", StringComparison.Ordinal) || token.StartsWith("__", StringComparison.Ordinal))
                runs.Add(new Run(token[2..^2], style | FontStyle.Bold, defaultForeground));
            else if (token.StartsWith('*') || token.StartsWith('_'))
                runs.Add(new Run(token[1..^1], style | FontStyle.Italic, defaultForeground));
            else
            {
                Match link = Regex.Match(token, @"^\[([^\]]+)\]\(([^)]+)\)$", RegexOptions.CultureInvariant);
                string label = link.Groups[1].Value;
                string destination = link.Groups[2].Value;
                runs.Add(new Run($"{label} ({destination})", FontStyle.Underline, Color.FromArgb(9, 105, 218)));
            }
            position = match.Index + match.Length;
        }
        if (position < text.Length)
            runs.Add(new Run(WebUtility.HtmlDecode(text[position..]), style, defaultForeground));
    }
}
