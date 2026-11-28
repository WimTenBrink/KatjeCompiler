using System.Reflection;

namespace RuntimeCore;

public static class RuntimeCoreManualBuilder
{
    public static string GetManual(IRuntimeCore core, string language)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        if (!core.LanguageBindings.TryGetValue(language, out Func<RuntimeLanguageBinding>? getBinding))
            throw new ArgumentException($"Runtime core '{core.Definition.Name}' does not support language '{language}'.", nameof(language));

        string manual = ReadLanguageResource(core, "Manual", language, "Markdown manual");
        RuntimeLanguageBinding binding = getBinding();
        IReadOnlyDictionary<string, string> featureDescriptions = BuildFeatureDescriptions(binding, manual, language);
        string example = GetExample(core, language);
        var result = new StringBuilder();
        result.Append("# ").Append(core.Definition.Name).Append(" for ").Append(GetLanguageName(language)).AppendLine().AppendLine();
        string coreDescription = PrepareLearnerText(core.Definition.Description, language);
        if (!string.IsNullOrWhiteSpace(coreDescription)) result.AppendLine(coreDescription).AppendLine();
        result.Append("This guide lists the ").Append(core.Definition.Name).Append(" features you can use in ")
            .Append(GetLanguageName(language)).AppendLine(" programs. Try the example, then use the feature list to explore more.").AppendLine();

        string learnerNotes = PrepareLearnerNotes(manual, language);
        if (!string.IsNullOrWhiteSpace(learnerNotes))
            result.AppendLine(learnerNotes.Trim()).AppendLine();

        if (binding.DataTypes.Count > 0)
        {
            result.AppendLine("## Useful values and types").AppendLine();
            result.AppendLine("| Name | What it represents |").AppendLine("|---|---|");
            foreach (RuntimeLanguageType type in binding.DataTypes.Values)
            {
                string description = PrepareLearnerText(type.Description ?? "A value used by this feature.", language);
                result.Append("| `").Append(Escape(type.Name)).Append("` | ")
                    .Append(Escape(string.IsNullOrWhiteSpace(description) ? "A value used by this feature." : description)).AppendLine(" |");
            }
            result.AppendLine();
        }

        result.AppendLine("## Available features").AppendLine();
        result.AppendLine("Use these names in your source code. The example shows the language's spelling and punctuation.").AppendLine();
        result.AppendLine("| Name | How to write it | What it does |").AppendLine("|---|---|---|");
        bool isC = language.Equals("c", StringComparison.OrdinalIgnoreCase);
        RuntimeLanguageMember[] learnerMembers = binding.Members
            .Where(member => isC || !IsImplementationName(member))
            .ToArray();
        foreach (RuntimeLanguageMember member in learnerMembers)
        {
            string parameters = string.Join(", ", member.Parameters.Select(parameter =>
                $"{parameter.Type} {parameter.Name}{(parameter.Optional ? " (optional)" : string.Empty)}"));
            string signature = member.ReturnType is null
                ? $"{member.Name}({parameters})"
                : $"{member.ReturnType} {member.Name}({parameters})";
            result.Append("| `").Append(Escape(member.Name)).Append("` | `").Append(Escape(signature)).Append("` | ")
                .Append(Escape(featureDescriptions[member.Name])).AppendLine(" |");
        }
        if (learnerMembers.Length < binding.Members.Count)
        {
            string summary = string.IsNullOrWhiteSpace(coreDescription)
                ? "Explore the example to see the supported operations in this language."
                : coreDescription;
            result.Append("| Supported operations | Use the language's usual syntax | ")
                .Append(Escape(summary)).AppendLine(" |");
        }

        result.AppendLine().AppendLine("## Example").AppendLine();
        result.AppendLine(BuildExampleIntroduction(core, binding, featureDescriptions, example, language)).AppendLine();
        result.Append("``` ").Append(language).AppendLine();
        result.AppendLine(example.TrimEnd()).AppendLine("```");
        result.AppendLine().AppendLine("Save this as a project in the language shown above and run it to see the result. The sample is a starting point: change its values or add another feature from the list to experiment.");
        return result.ToString();
    }

    private static string BuildExampleIntroduction(IRuntimeCore core, RuntimeLanguageBinding binding,
        IReadOnlyDictionary<string, string> featureDescriptions, string example, string language)
    {
        string[] demonstratedFeatures = binding.Members
            .Where(member => Regex.IsMatch(example, $@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(member.Name)}(?![\p{{L}}\p{{N}}_])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .Select(member => featureDescriptions[member.Name])
            .Where(description => !string.IsNullOrWhiteSpace(description))
            .Select(description => description.Trim().TrimEnd('.'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(4)
            .ToArray();
        string coreDescription = PrepareLearnerText(core.Definition.Description, language);
        if (demonstratedFeatures.Length > 0)
            return $"This example demonstrates {string.Join("; ", demonstratedFeatures)}.";
        return string.IsNullOrWhiteSpace(coreDescription)
            ? $"This example is a small introduction to {core.Definition.Name}."
            : $"This example is a small introduction to {core.Definition.Name}: {coreDescription}";
    }

    public static IReadOnlyDictionary<string, string> GetFeatureDescriptions(IRuntimeCore core, string language)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        if (!core.LanguageBindings.TryGetValue(language, out Func<RuntimeLanguageBinding>? getBinding))
            throw new ArgumentException($"Runtime core '{core.Definition.Name}' does not support language '{language}'.", nameof(language));
        string manual = ReadLanguageResource(core, "Manual", language, "Markdown manual");
        return BuildFeatureDescriptions(getBinding(), manual, language);
    }

    private static IReadOnlyDictionary<string, string> BuildFeatureDescriptions(RuntimeLanguageBinding binding, string manual, string language) =>
        binding.Members.GroupBy(member => member.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => GetFeatureDescription(group.First(), manual, language), StringComparer.OrdinalIgnoreCase);

    private static string GetFeatureDescription(RuntimeLanguageMember member, string manual, string language)
    {
        bool isC = language.Equals("c", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(member.Description) && !IsImplementationDetail(member.Description, isC))
            return member.Description.Trim();

        if (!string.IsNullOrWhiteSpace(member.GeneratedCName))
            foreach (string line in manual.Split('\n'))
            {
                if (!line.StartsWith('|') || !line.Contains(member.GeneratedCName, StringComparison.Ordinal)) continue;
                string[] cells = line.Split('|').Select(cell => cell.Trim()).ToArray();
                if (cells.Length < 4 || Regex.IsMatch(cells[1], @"^[-: ]+$", RegexOptions.CultureInvariant)) continue;
                string description = string.Join("; ", cells.Skip(2).Where(cell => cell.Length > 0)
                    .Select(cell => cell.Replace("`", string.Empty, StringComparison.Ordinal)));
                string[] learnerSentences = Regex.Split(description, @"(?<=[.!?])\s+")
                    .Where(sentence => !IsImplementationDetail(sentence, isC))
                    .ToArray();
                if (learnerSentences.Length > 0) return string.Join(" ", learnerSentences);
            }

        if (IsImplementationName(member))
            return isC ? "Provides a supported C runtime operation." : string.Empty;
        return $"Provides the {member.Kind.ToString().ToLowerInvariant()} {member.Name}.";
    }

    private static bool IsImplementationName(RuntimeLanguageMember member) =>
        member.Name.StartsWith("rb_", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(member.Name, member.GeneratedCName, StringComparison.Ordinal);

    private static string PrepareLearnerText(string text, string language)
    {
        bool isC = language.Equals("c", StringComparison.OrdinalIgnoreCase);
        return string.Join(" ", Regex.Split(text, @"(?<=[.!?])\s+")
            .Where(sentence => !IsImplementationDetail(sentence, isC)));
    }

    private static string PrepareLearnerNotes(string manual, string language)
    {
        string[] lines = manual.Split('\n');
        var cleaned = new List<string>(lines.Length);
        bool inCodeBlock = false;
        bool skipApiTable = false;
        bool isC = language.Equals("c", StringComparison.OrdinalIgnoreCase);
        foreach (string originalLine in lines)
        {
            string line = originalLine.TrimEnd('\r');
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inCodeBlock = !inCodeBlock;
                continue;
            }
            if (inCodeBlock) continue;
            if (line.StartsWith("|", StringComparison.Ordinal))
            {
                if (line.Contains("Generated C", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("C API", StringComparison.OrdinalIgnoreCase))
                    skipApiTable = true;
                if (!skipApiTable) cleaned.Add(line);
                continue;
            }
            if (string.IsNullOrWhiteSpace(line))
            {
                skipApiTable = false;
                cleaned.Add(string.Empty);
                continue;
            }
            if (line.StartsWith("# ", StringComparison.Ordinal) ||
                line.Equals("## Example", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("## API", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("## C API", StringComparison.OrdinalIgnoreCase))
                continue;

            string[] learnerSentences = Regex.Split(line, @"(?<=[.!?])\s+")
                .Where(sentence => !IsImplementationDetail(sentence, isC))
                .ToArray();
            if (learnerSentences.Length > 0) cleaned.Add(string.Join(" ", learnerSentences));
        }
        return string.Join(Environment.NewLine, cleaned).Trim();
    }

    private static bool IsImplementationDetail(string text, bool isC) =>
        text.StartsWith("Maps to ", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("generated C", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("generated-C", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("runtime fragment", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("composed into the generated", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("native-language examples", StringComparison.OrdinalIgnoreCase) ||
        (!isC && (text.Contains("C API", StringComparison.OrdinalIgnoreCase) ||
                  Regex.IsMatch(text, @"\bC(?:11)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
                  text.Contains("rb_", StringComparison.Ordinal)));

    private static string GetLanguageName(string language) => language switch
    {
        "basic" => "BASIC",
        "c" => "C",
        "pascal" => "Pascal",
        "plm-bounded" => "PL/M",
        "modula-2-bounded" => "Modula-2",
        "ratfor-c11" => "RATFOR",
        "awk-bounded" => "AWK",
        "compact-forth-79" => "Forth",
        "portable-b" => "B",
        "small-bcpl-block" => "BCPL",
        "fortran77-bounded" => "Fortran 77",
        "algol60-bounded" => "ALGOL 60",
        "cobol" => "COBOL",
        "javascript-procedural-c11" => "JavaScript",
        "lua-procedural-c11" => "Lua",
        "rexx-procedural-c11" => "Rexx",
        "tcl-procedural-c11" => "Tcl",
        "sql-c11-bounded" => "SQL",
        "lisp-integer-subset" => "Lisp",
        _ => language
    };

    public static string GetExample(IRuntimeCore core, string language)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        if (!core.LanguageBindings.ContainsKey(language))
            throw new ArgumentException($"Runtime core '{core.Definition.Name}' does not support language '{language}'.", nameof(language));

        string resource = ReadLanguageResource(core, "Examples", language, "code example");
        Match code = Regex.Match(resource, "(?s)```[^\\r\\n]*\\r?\\n(?<code>.*?)```", RegexOptions.CultureInvariant);
        if (!code.Success || string.IsNullOrWhiteSpace(code.Groups["code"].Value))
            throw new InvalidOperationException($"Runtime core '{core.Definition.Name}' has an empty or malformed example resource for language '{language}'.");
        return code.Groups["code"].Value.TrimEnd();
    }

    private static string ReadLanguageResource(IRuntimeCore core, string folder, string language, string description)
    {
        Assembly assembly = core.GetType().Assembly;
        string suffix = $".{folder}.{language}.md";
        string? resourceName = assembly.GetManifestResourceNames()
            .SingleOrDefault(name => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        if (resourceName is null)
            throw new InvalidOperationException($"Runtime core '{core.Definition.Name}' does not contain its embedded {description} resource for language '{language}'.");
        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' could not be opened.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string Escape(string value) => value.Replace("|", "\\|", StringComparison.Ordinal).Replace("`", "\\`", StringComparison.Ordinal);
}
