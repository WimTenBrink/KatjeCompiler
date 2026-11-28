namespace RuntimeCore;

public sealed record RuntimeCoreContext(
    string TargetPlatform,
    int ScreenWidth = 640,
    int ScreenHeight = 480,
    bool GraphicsEnabled = false,
    string? SqliteAmalgamationPath = null,
    string? LanguageId = null);

public sealed record RuntimeCFeatureDefinition(
    string Name,
    string Code,
    IReadOnlyList<string>? Dependencies = null,
    IReadOnlyList<string>? PreprocessorDirectives = null,
    IReadOnlyList<string>? Includes = null,
    IReadOnlyList<string>? GlobalDeclarations = null,
    IReadOnlyList<string>? TypeDeclarations = null);

public enum RuntimeLanguageMemberKind
{
    Function,
    Procedure,
    Statement,
    Type,
    Constant
}

public sealed record RuntimeLanguageParameter(string Name, string Type, string? Description = null, bool Optional = false);

public sealed record RuntimeLanguageMember(
    RuntimeLanguageMemberKind Kind,
    string Name,
    IReadOnlyList<RuntimeLanguageParameter> Parameters,
    string? ReturnType = null,
    string? Description = null,
    string? GeneratedCName = null)
{
    public Func<RuntimeCoreContext, RuntimeCEmissionSession, string>? EmitC { get; init; }
}

public sealed class RuntimeMethodBinding(string name, IReadOnlyList<RuntimeLanguageMember> overloads)
{
    public string Name { get; } = name;
    public IReadOnlyList<RuntimeLanguageMember> Overloads { get; } = overloads;
    public string? Description => Overloads.Select(member => member.Description).FirstOrDefault(description => !string.IsNullOrWhiteSpace(description));
    public IReadOnlyList<RuntimeLanguageParameter> Parameters => Overloads.Count == 1 ? Overloads[0].Parameters : [];
    public string? ReturnType => Overloads.Count == 1 ? Overloads[0].ReturnType : null;
    public string? GeneratedCName => Overloads.Count == 1 ? Overloads[0].GeneratedCName : null;

    public string EmitC(RuntimeCoreContext context, RuntimeCEmissionSession session, IReadOnlySet<string> usedFeatureNames)
    {
        var emitted = new List<string>();
        foreach (RuntimeLanguageMember overload in Overloads)
            if (overload.GeneratedCName is { } cName && usedFeatureNames.Contains(cName) && overload.EmitC is { } emit)
            {
                string code = emit(context, session);
                if (!string.IsNullOrWhiteSpace(code)) emitted.Add(code);
            }
        return string.Join(Environment.NewLine, emitted.Distinct(StringComparer.Ordinal));
    }
}

public sealed record RuntimeLanguageType(string Name, string GeneratedCType, string? Description = null)
{
    public string? GeneratedCDeclaration { get; init; }
    public Func<RuntimeCoreContext, RuntimeCEmissionSession, string>? EmitC { get; init; }
}

public sealed class RuntimeLanguageBinding
{
    public RuntimeLanguageBinding(string languageId, IReadOnlyList<RuntimeLanguageType> types, IReadOnlyList<RuntimeLanguageMember> members)
    {
        LanguageId = languageId;
        Types = types ?? throw new ArgumentNullException(nameof(types));
        Members = members ?? throw new ArgumentNullException(nameof(members));
        DataTypes = types.ToDictionary(type => type.Name, StringComparer.OrdinalIgnoreCase);
        Methods = members.GroupBy(member => member.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => new RuntimeMethodBinding(group.Key, group.ToArray()), StringComparer.OrdinalIgnoreCase);
    }

    public string LanguageId { get; }
    public IReadOnlyDictionary<string, RuntimeMethodBinding> Methods { get; }
    public IReadOnlyDictionary<string, RuntimeLanguageType> DataTypes { get; }
    public IReadOnlyList<RuntimeLanguageType> Types { get; }
    public IReadOnlyList<RuntimeLanguageMember> Members { get; }

    public RuntimeLanguageBinding WithEmitters()
    {
        RuntimeLanguageMember[] members = Members.Select(member => member with
        {
            EmitC = member.EmitC ?? (member.GeneratedCName is null ? null : (context, session) => session.EmitFunction(member.GeneratedCName, context))
        }).ToArray();
        RuntimeLanguageType[] types = Types.Select(type => type with
        {
            EmitC = type.EmitC ?? (string.IsNullOrWhiteSpace(type.GeneratedCDeclaration)
                ? null
                : (context, session) => session.EmitType(type, context))
        }).ToArray();
        return new RuntimeLanguageBinding(LanguageId, types, members);
    }
}

public sealed record RuntimeCoreLanguageBinding(string RuntimeCoreId, string LanguageId, RuntimeLanguageBinding Binding);

public sealed record RuntimeCoreDefinition(
    string Id,
    string Name,
    string Description,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> ApiFunctions,
    bool RequiresGraphics = false,
    bool RequiresSqliteAmalgamation = false,
    IReadOnlyList<string>? SupportedLanguageIds = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? ApiFunctionsByLanguage = null,
    bool RequiresSdl2 = false)
{
    public IReadOnlyDictionary<string, RuntimeLanguageBinding> LanguageBindings { get; init; } =
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase);
}

public interface IRuntimeCore
{
    RuntimeCoreDefinition Definition { get; }
    IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; }
    string GetManual(string language) => RuntimeCoreManualBuilder.GetManual(this, language);
    string GetExample(string language) => RuntimeCoreManualBuilder.GetExample(this, language);
    string GetSourceTemplate(RuntimeCoreContext context) => string.Empty;
    IReadOnlyDictionary<string, RuntimeCFeatureDefinition>? GetCFeatureDefinitions(RuntimeCoreContext context) => null;

    string GenerateC(RuntimeCoreContext context, string languageId, IReadOnlySet<string> usedFeatureNames)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(languageId);
        ArgumentNullException.ThrowIfNull(usedFeatureNames);
        if (!LanguageBindings.TryGetValue(languageId, out Func<RuntimeLanguageBinding>? featureBinding))
            throw new InvalidOperationException($"Runtime core '{Definition.Id}' does not support language '{languageId}'.");

        RuntimeLanguageBinding binding = featureBinding().WithEmitters();
        var session = new RuntimeCEmissionSession(GetSourceTemplate, GetCFeatureDefinitions(context));
        foreach (RuntimeLanguageType type in binding.DataTypes.Values)
            if (usedFeatureNames.Contains(type.Name) && type.EmitC is { } emitType)
                emitType(context, session);
        foreach (RuntimeMethodBinding method in binding.Methods.Values)
            method.EmitC(context, session, usedFeatureNames);
        return session.GenerateSource(context);
    }
}

public sealed class RuntimeCEmissionSession
{
    private sealed record Function(string Name, int Start, int End, string Body, string Code, RuntimeCFeatureDefinition? Feature);

    private static readonly Regex FunctionPattern = new(
        @"(?m)^[ \t]*static[ \t]+(?:const[ \t]+)?[A-Za-z_]\w*(?:[ \t]*\*+)?[ \t]*([A-Za-z_]\w*)[ \t]*\([^(){};\r\n]*\)[ \t]*(?:\r?\n[ \t]*)?\{",
        RegexOptions.CultureInvariant);

    private static readonly Regex StaticPrototypePattern = new(
        @"(?m)^[ \t]*static\b[^;{}\r\n]*\b([A-Za-z_]\w*)[ \t]*\([^;{}\r\n]*\)[ \t]*;[ \t]*(?:\r?\n)?",
        RegexOptions.CultureInvariant);

    private readonly Func<RuntimeCoreContext, string> _sourceFactory;
    private readonly IReadOnlyDictionary<string, RuntimeCFeatureDefinition>? _featureDefinitions;
    private readonly HashSet<string> _requestedFunctions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RuntimeLanguageType> _requestedTypes = new(StringComparer.OrdinalIgnoreCase);
    private string? _source;
    private string? _prelude;
    private Dictionary<string, Function>? _functions;

    public RuntimeCEmissionSession(
        Func<RuntimeCoreContext, string> sourceFactory,
        IReadOnlyDictionary<string, RuntimeCFeatureDefinition>? featureDefinitions = null)
    {
        _sourceFactory = sourceFactory ?? throw new ArgumentNullException(nameof(sourceFactory));
        _featureDefinitions = featureDefinitions;
        if (featureDefinitions is not null)
        {
            foreach ((string name, RuntimeCFeatureDefinition feature) in featureDefinitions)
                if (!name.Equals(feature.Name, StringComparison.Ordinal))
                    throw new ArgumentException($"C feature key '{name}' does not match definition name '{feature.Name}'.", nameof(featureDefinitions));
        }
    }

    public string EmitType(RuntimeLanguageType type, RuntimeCoreContext context)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(context);
        if (!string.IsNullOrWhiteSpace(type.GeneratedCDeclaration)) _requestedTypes.TryAdd(type.Name, type);
        return string.Empty;
    }

    public string EmitFunction(string functionName, RuntimeCoreContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        ArgumentNullException.ThrowIfNull(context);
        EnsureParsed(context);
        if (!_functions!.ContainsKey(functionName))
            throw new InvalidOperationException($"Runtime C function '{functionName}' was not defined by its runtime core.");
        _requestedFunctions.Add(functionName);
        return string.Empty;
    }

    public string GenerateSource(RuntimeCoreContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_requestedFunctions.Count == 0 && _requestedTypes.Count == 0) return string.Empty;
        EnsureParsed(context);
        var orderedFunctions = new List<Function>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (string functionName in _requestedFunctions)
            Visit(_functions![functionName]);

        RuntimeCFeatureDefinition[] selectedFeatures = orderedFunctions
            .Where(function => function.Feature is not null).Select(function => function.Feature!).ToArray();
        string preprocessor = string.Join(Environment.NewLine,
            selectedFeatures.SelectMany(feature => feature.PreprocessorDirectives ?? []).Distinct(StringComparer.Ordinal));
        string includes = string.Join(Environment.NewLine,
            selectedFeatures.SelectMany(feature => feature.Includes ?? []).Distinct(StringComparer.OrdinalIgnoreCase));
        string globals = string.Join(Environment.NewLine,
            selectedFeatures.SelectMany(feature => feature.GlobalDeclarations ?? []).Distinct(StringComparer.Ordinal));
        string featureTypes = string.Join(Environment.NewLine,
            selectedFeatures.SelectMany(feature => feature.TypeDeclarations ?? []).Distinct(StringComparer.Ordinal));
        if (_featureDefinitions is null)
        {
            (string extractedIncludes, string remainingPrelude) = ExtractUnconditionalIncludes(_prelude!);
            includes = extractedIncludes;
            globals = remainingPrelude.Trim();
            Match featureTestMacros = Regex.Match(globals,
                @"(?m)^[ \t]*#ifndef _WIN32\r?\n[ \t]*#define (?:_POSIX_C_SOURCE 200809L|_GNU_SOURCE)\r?\n[ \t]*#endif[ \t]*(?:\r?\n)?",
                RegexOptions.CultureInvariant);
            preprocessor = featureTestMacros.Success ? featureTestMacros.Value.Trim() : string.Empty;
            if (featureTestMacros.Success) globals = globals.Remove(featureTestMacros.Index, featureTestMacros.Length).Trim();
        }
        string types = string.Join(Environment.NewLine,
            featureTypes, string.Join(Environment.NewLine, _requestedTypes.Values.Select(type => type.GeneratedCDeclaration)));
        string functions = string.Join(Environment.NewLine + Environment.NewLine, orderedFunctions.Select(function => function.Code));
        return string.Join(Environment.NewLine + Environment.NewLine,
            new[] { preprocessor, includes, globals, types, functions }.Where(section => !string.IsNullOrWhiteSpace(section)));

        void Visit(Function function)
        {
            if (!visited.Add(function.Name)) return;
            if (function.Feature?.Dependencies is { } dependencies)
                foreach (string dependencyName in dependencies)
                {
                    if (!_functions!.TryGetValue(dependencyName, out Function? dependency))
                        throw new InvalidOperationException($"C feature '{function.Name}' depends on unknown feature '{dependencyName}'.");
                    Visit(dependency);
                }
            foreach (Function dependency in _functions!.Values)
                if (Regex.IsMatch(function.Body, $@"\b{Regex.Escape(dependency.Name)}\b", RegexOptions.CultureInvariant))
                    Visit(dependency);
            orderedFunctions.Add(function);
        }
    }

    private static (string Includes, string RemainingPrelude) ExtractUnconditionalIncludes(string prelude)
    {
        var includes = new List<string>();
        var remainingPrelude = new StringBuilder();
        int conditionalDepth = 0;
        foreach (string line in prelude.Split(["\r\n", "\n"], StringSplitOptions.None))
        {
            string directive = line.TrimStart();
            if (conditionalDepth == 0 && Regex.IsMatch(line,
                """^[ \t]*#include[ \t]+(?:<[^>\r\n]+>|"[^"\r\n]+")\s*$""", RegexOptions.CultureInvariant))
                includes.Add(line.Trim());
            else
                remainingPrelude.AppendLine(line);

            if (directive.StartsWith("#if", StringComparison.Ordinal)) conditionalDepth++;
            else if (directive.StartsWith("#endif", StringComparison.Ordinal)) conditionalDepth = Math.Max(0, conditionalDepth - 1);
        }
        return (string.Join(Environment.NewLine, includes.Distinct(StringComparer.OrdinalIgnoreCase)), remainingPrelude.ToString());
    }

    private void EnsureParsed(RuntimeCoreContext context)
    {
        if (_functions is not null) return;
        _functions = new Dictionary<string, Function>(StringComparer.Ordinal);
        if (_featureDefinitions is not null)
        {
            foreach (RuntimeCFeatureDefinition feature in _featureDefinitions.Values)
            {
                string code = feature.Code.Trim();
                _functions.Add(feature.Name, new Function(feature.Name, 0, code.Length, MaskCText(code), code, feature));
            }
            _prelude = string.Empty;
            _source = string.Empty;
            return;
        }

        _source = _sourceFactory(context);
        string masked = MaskCText(_source);
        foreach (Match match in FunctionPattern.Matches(_source))
        {
            int opening = match.Index + match.Length - 1;
            int closing = FindClosingBrace(masked, opening);
            if (closing < 0) continue;
            string name = match.Groups[1].Value;
            string code = _source[match.Index..(closing + 1)];
            _functions[name] = new Function(name, match.Index, closing + 1, masked[(opening + 1)..closing], code, null);
        }

        var prelude = new StringBuilder(_source);
        foreach (Function function in _functions.Values.OrderByDescending(function => function.Start))
            prelude.Remove(function.Start, function.End - function.Start);
        string withoutFunctions = prelude.ToString();
        _prelude = StaticPrototypePattern.Replace(withoutFunctions, match =>
            _functions.ContainsKey(match.Groups[1].Value) ? string.Empty : match.Value);
    }

    private static int FindClosingBrace(string source, int openingBrace)
    {
        int depth = 0;
        for (int index = openingBrace; index < source.Length; index++)
        {
            if (source[index] == '{') depth++;
            else if (source[index] == '}' && --depth == 0) return index;
        }
        return -1;
    }

    private static string MaskCText(string source)
    {
        char[] masked = source.ToCharArray();
        int state = 0;
        bool escaped = false;
        for (int index = 0; index < source.Length; index++)
        {
            char current = source[index];
            char next = index + 1 < source.Length ? source[index + 1] : '\0';
            if (state == 0)
            {
                if (current == '"') { state = 1; masked[index] = ' '; }
                else if (current == '\'') { state = 2; masked[index] = ' '; }
                else if (current == '/' && next == '/') { state = 3; masked[index] = masked[index + 1] = ' '; index++; }
                else if (current == '/' && next == '*') { state = 4; masked[index] = masked[index + 1] = ' '; index++; }
            }
            else
            {
                if (current is not ('\r' or '\n')) masked[index] = ' ';
                if (state == 3 && current == '\n') state = 0;
                else if (state == 4 && current == '*' && next == '/') { masked[index + 1] = ' '; index++; state = 0; }
                else if (state is 1 or 2)
                {
                    if (escaped) escaped = false;
                    else if (current == '\\') escaped = true;
                    else if ((state == 1 && current == '"') || (state == 2 && current == '\'')) state = 0;
                }
            }
        }
        return new string(masked);
    }
}

public sealed record RuntimeCoreBuildPlan(bool UsesGraphics, IReadOnlyList<string> IncludedCoreIds, string LanguageId);

public sealed class RuntimeCoreComposer
{
    private readonly IReadOnlyDictionary<string, IRuntimeCore> _cores;

    public RuntimeCoreComposer(IEnumerable<IRuntimeCore> cores)
    {
        ArgumentNullException.ThrowIfNull(cores);
        IRuntimeCore[] items = cores.ToArray();
        if (items.Any(core => core is null)) throw new ArgumentException("Runtime core collections cannot contain null entries.", nameof(cores));
        _cores = items.ToDictionary(core => ValidateId(core.Definition.Id), StringComparer.OrdinalIgnoreCase);
        if (_cores.Count != items.Length) throw new ArgumentException("Runtime core IDs must be unique.", nameof(cores));
        foreach (IRuntimeCore core in items)
        {
            IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> bindings = core.LanguageBindings;
            IReadOnlyList<string> declaredLanguageIds = core.Definition.SupportedLanguageIds ?? [];
            if (!declaredLanguageIds.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(bindings.Keys))
                throw new ArgumentException($"Runtime core '{core.Definition.Id}' must declare exactly one language binding for each supported language ID.", nameof(cores));
            HashSet<string> apiFunctions = core.Definition.ApiFunctions.ToHashSet(StringComparer.Ordinal);
            IReadOnlyDictionary<string, IReadOnlyList<string>> languageApiFunctions = core.Definition.ApiFunctionsByLanguage
                ?? new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
            if (languageApiFunctions.Count > 0 && !languageApiFunctions.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(bindings.Keys))
                throw new ArgumentException($"Runtime core '{core.Definition.Id}' must declare API function subsets for exactly its supported languages.", nameof(cores));
            foreach ((string languageId, Func<RuntimeLanguageBinding> getBinding) in bindings)
            {
                RuntimeLanguageBinding binding = getBinding();
                if (!languageId.Equals(binding.LanguageId, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException($"Runtime core '{core.Definition.Id}' has a binding whose key does not match language ID '{binding.LanguageId}'.", nameof(cores));
                if (binding.DataTypes.Values.Any(type => string.IsNullOrWhiteSpace(type.Name) || string.IsNullOrWhiteSpace(type.GeneratedCType)))
                    throw new ArgumentException($"Runtime core '{core.Definition.Id}' has an invalid language type mapping for '{languageId}'.", nameof(cores));
                if (binding.Members.Any(member => (member.Kind is RuntimeLanguageMemberKind.Function or RuntimeLanguageMemberKind.Procedure)
                    && string.IsNullOrWhiteSpace(member.GeneratedCName)))
                    throw new ArgumentException($"Runtime core '{core.Definition.Id}' has a callable binding without a generated-C name for '{languageId}'.", nameof(cores));
                string[] mappedApiFunctions = binding.Members.Where(member => member.GeneratedCName is not null)
                    .Select(member => member.GeneratedCName!)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                HashSet<string> expectedApiFunctions = languageApiFunctions.TryGetValue(languageId, out IReadOnlyList<string>? languageFunctions)
                    ? languageFunctions.ToHashSet(StringComparer.Ordinal)
                    : apiFunctions;
                if (!apiFunctions.IsSupersetOf(expectedApiFunctions) || !expectedApiFunctions.SetEquals(mappedApiFunctions))
                    throw new ArgumentException($"Runtime core '{core.Definition.Id}' has an incomplete or unknown generated-C API mapping for '{languageId}'.", nameof(cores));
            }
        }
    }

    public IReadOnlyCollection<RuntimeCoreDefinition> Definitions => _cores.Values
        .Select(core => core.Definition with
        {
            LanguageBindings = core.LanguageBindings.ToDictionary(pair => pair.Key, pair => pair.Value().WithEmitters(), StringComparer.OrdinalIgnoreCase)
        })
        .ToArray();

    public RuntimeCoreBuildPlan CreateBuildPlan(IEnumerable<string> selectedCoreIds, RuntimeCoreContext context)
    {
        ArgumentNullException.ThrowIfNull(selectedCoreIds);
        ArgumentNullException.ThrowIfNull(context);
        if (context.TargetPlatform is not ("Windows" or "Linux"))
            throw new ArgumentException("The runtime target must be Windows or Linux.", nameof(context));
        if (context.ScreenWidth is < 1 or > 8192 || context.ScreenHeight is < 1 or > 8192)
            throw new ArgumentOutOfRangeException(nameof(context), "Graphics dimensions must be in the range 1..8192.");

        var ordered = new List<IRuntimeCore>();
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in selectedCoreIds) Add(id);
        return new RuntimeCoreBuildPlan(ordered.Any(core => core.Definition.RequiresGraphics), ordered.Select(core => core.Definition.Id).ToArray(), context.LanguageId ?? "c");

        void Add(string id)
        {
            string key = ValidateId(id);
            if (included.Contains(key)) return;
            if (!_cores.TryGetValue(key, out IRuntimeCore? core))
                throw new InvalidOperationException($"Runtime core '{id}' is not registered in this KatjeCompiler build.");
            if (!visiting.Add(key)) throw new InvalidOperationException($"Runtime core dependency cycle detected at '{id}'.");
            foreach (string dependency in core.Definition.Dependencies) Add(dependency);
            visiting.Remove(key);
            included.Add(key);
            ordered.Add(core);
        }
    }

    private static string ValidateId(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return id.Trim();
    }
}
