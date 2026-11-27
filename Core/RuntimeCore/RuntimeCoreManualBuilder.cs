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

        string manual = ReadResource(core, ".Manual.md", "Markdown manual");
        RuntimeLanguageBinding binding = getBinding();
        var result = new StringBuilder(manual.TrimEnd());
        result.AppendLine().AppendLine().Append("## ").Append(language).AppendLine(" language binding").AppendLine();
        result.AppendLine("The following native names are available because this runtime core provides a binding for this language. Runtime functions are emitted only when referenced by the program.").AppendLine();

        if (binding.DataTypes.Count > 0)
        {
            result.AppendLine("### Types").AppendLine();
            result.AppendLine("| Source type | Generated C type | Description |").AppendLine("|---|---|---|");
            foreach (RuntimeLanguageType type in binding.DataTypes.Values)
                result.Append("| `").Append(Escape(type.Name)).Append("` | `").Append(Escape(type.GeneratedCType)).Append("` | ")
                    .Append(Escape(type.Description ?? string.Empty)).AppendLine(" |");
            result.AppendLine();
        }

        result.AppendLine("### Methods and procedures").AppendLine();
        result.AppendLine("| Native name | Signature | Generated C function | Description |").AppendLine("|---|---|---|---|");
        foreach (RuntimeLanguageMember member in binding.Members)
        {
            string parameters = string.Join(", ", member.Parameters.Select(parameter => $"{parameter.Type} {parameter.Name}{(parameter.Optional ? " (optional)" : string.Empty)}"));
            string signature = member.ReturnType is null
                ? $"{member.Name}({parameters})"
                : $"{member.ReturnType} {member.Name}({parameters})";
            result.Append("| `").Append(Escape(member.Name)).Append("` | `").Append(Escape(signature)).Append("` | `")
                .Append(Escape(member.GeneratedCName ?? string.Empty)).Append("` | ").Append(Escape(member.Description ?? string.Empty)).AppendLine(" |");
        }
        result.AppendLine().AppendLine("## Example").AppendLine().Append("``` ").Append(language).AppendLine();
        result.AppendLine(GetExample(core, language).TrimEnd()).AppendLine("```");
        return result.ToString();
    }

    public static string GetExample(IRuntimeCore core, string language)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        if (!core.LanguageBindings.ContainsKey(language))
            throw new ArgumentException($"Runtime core '{core.Definition.Name}' does not support language '{language}'.", nameof(language));

        string resource = ReadResource(core, ".Examples.md", "language-specific code examples");
        Match section = Regex.Match(resource,
            $"(?ms)^##[ \\t]+{Regex.Escape(language)}[ \\t]*\\r?\\n(?<body>.*?)(?=^##[ \\t]+|\\z)",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        if (!section.Success)
            throw new InvalidOperationException($"Runtime core '{core.Definition.Name}' has no example resource for language '{language}'.");
        Match code = Regex.Match(section.Groups["body"].Value, "(?ms)^```[^\\r\\n]*\\r?\\n(?<code>.*?)^```[ \\t]*$", RegexOptions.CultureInvariant);
        if (!code.Success || string.IsNullOrWhiteSpace(code.Groups["code"].Value))
            throw new InvalidOperationException($"Runtime core '{core.Definition.Name}' has an empty or malformed example for language '{language}'.");
        return code.Groups["code"].Value.TrimEnd();
    }

    private static string ReadResource(IRuntimeCore core, string suffix, string description)
    {
        Assembly assembly = core.GetType().Assembly;
        string? resourceName = assembly.GetManifestResourceNames()
            .SingleOrDefault(name => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        if (resourceName is null)
            throw new InvalidOperationException($"Runtime core '{core.Definition.Name}' does not contain its embedded {description} resource.");
        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' could not be opened.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string Escape(string value) => value.Replace("|", "\\|", StringComparison.Ordinal).Replace("`", "\\`", StringComparison.Ordinal);
}
