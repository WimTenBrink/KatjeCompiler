using System.Globalization;
using System.Text.RegularExpressions;
using LanguageCore;

namespace ExtendedLanguageCores;

internal static class DObjectModelTranslator
{
    public const string Example = """
        interface Scalable {
            int scaled(int factor);
        }
        class Square : Scalable {
            int side;
            this(int size) { this.side = size; }
            int scaled(int factor) { return this.side * factor; }
        }
        void main() {
            auto square = new Square(3);
            writeln(square.scaled(2));
        }
        """;

    private static readonly Regex InterfacePattern = new(@"\binterface\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\{(?<body>[^{}]*)\}", RegexOptions.CultureInvariant);
    private static readonly Regex ClassHeaderPattern = new(@"\bclass\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*:\s*(?<interface>[A-Za-z_][A-Za-z0-9_]*)\s*\{", RegexOptions.CultureInvariant);
    private static readonly Regex InterfaceMethodPattern = new(@"\bint\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\(\s*int\s+(?<parameter>[A-Za-z_][A-Za-z0-9_]*)\s*\)\s*;", RegexOptions.CultureInvariant);
    private static readonly Regex FieldPattern = new(@"\bint\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*;", RegexOptions.CultureInvariant);
    private static readonly Regex MethodPattern = new(@"\bint\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\(\s*int\s+(?<parameter>[A-Za-z_][A-Za-z0-9_]*)\s*\)\s*\{(?<body>[^{}]*)\}", RegexOptions.CultureInvariant);
    private static readonly Regex ConstructorPattern = new(@"\bthis\s*\(\s*int\s+(?<parameter>[A-Za-z_][A-Za-z0-9_]*)\s*\)\s*\{(?<body>[^{}]*)\}", RegexOptions.CultureInvariant);
    private static readonly Regex ConstructorAssignmentPattern = new(@"\bthis\.(?<field>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?<parameter>[A-Za-z_][A-Za-z0-9_]*)\s*;", RegexOptions.CultureInvariant);
    private static readonly Regex ReturnedExpressionPattern = new(@"return\s+this\.(?<field>[A-Za-z_][A-Za-z0-9_]*)\s*(?<operator>[+*])\s*(?<parameter>[A-Za-z_][A-Za-z0-9_]*)\s*;", RegexOptions.CultureInvariant);
    private static readonly Regex MainPattern = new(@"\bvoid\s+main\s*\(\s*\)\s*\{\s*auto\s+(?<variable>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*new\s+(?<class>[A-Za-z_][A-Za-z0-9_]*)\s*\(\s*(?<value>-?\d+)\s*\)\s*;\s*writeln\s*\(\s*\k<variable>\s*\.\s*(?<method>[A-Za-z_][A-Za-z0-9_]*)\s*\(\s*(?<argument>-?\d+)\s*\)\s*\)\s*;\s*\}", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    public static string Translate(string source)
    {
        Match contractMatch = InterfacePattern.Match(source);
        Match classMatch = ClassHeaderPattern.Match(source);
        Match mainMatch = MainPattern.Match(source);
        if (!contractMatch.Success || !classMatch.Success || !mainMatch.Success)
            throw Unsupported("Expected one interface, one implementing class, and a main that constructs the class and writes a method result.");

        string className = classMatch.Groups["name"].Value;
        string interfaceName = contractMatch.Groups["name"].Value;
        string classInterface = classMatch.Groups["interface"].Value;
        if (!string.Equals(interfaceName, classInterface, StringComparison.Ordinal))
            throw Unsupported("The class must implement the declared interface.");

        int bodyStart = classMatch.Index + classMatch.Length;
        int bodyEnd = FindClosingBrace(source, bodyStart - 1);
        string classBody = source[bodyStart..bodyEnd];
        Match methodMatch = MethodPattern.Match(classBody);
        Match constructorMatch = ConstructorPattern.Match(classBody);
        Match implementationMatch = InterfaceMethodPattern.Match(contractMatch.Groups["body"].Value);
        MatchCollection fields = FieldPattern.Matches(classBody);
        if (!methodMatch.Success || !constructorMatch.Success || !implementationMatch.Success || fields.Count != 1)
            throw Unsupported("The class and interface must declare one int field, one int method with one int parameter, and a one-int constructor.");
        if (RemoveWhitespace(contractMatch.Groups["body"].Value) != RemoveWhitespace(implementationMatch.Value))
            throw Unsupported("The interface must contain exactly the implemented int method signature.");
        var classParts = fields.Cast<Match>().Append(methodMatch).Append(constructorMatch).OrderByDescending(match => match.Index);
        foreach (Match part in classParts) classBody = classBody.Remove(part.Index, part.Length);
        if (!string.IsNullOrWhiteSpace(classBody)) throw Unsupported("The class body contains declarations outside the supported field, constructor, and method.");

        Match assignment = ConstructorAssignmentPattern.Match(constructorMatch.Groups["body"].Value);
        if (!assignment.Success || RemoveWhitespace(constructorMatch.Groups["body"].Value) != RemoveWhitespace(assignment.Value) ||
            assignment.Groups["parameter"].Value != constructorMatch.Groups["parameter"].Value)
            throw Unsupported("The constructor must assign its int parameter to one class field.");
        string fieldName = assignment.Groups["field"].Value;
        if (fields[0].Groups["name"].Value != fieldName)
            throw Unsupported("The constructor target must be the class's declared int field.");

        Match expression = ReturnedExpressionPattern.Match(methodMatch.Groups["body"].Value);
        if (!expression.Success || RemoveWhitespace(methodMatch.Groups["body"].Value) != RemoveWhitespace(expression.Value) ||
            expression.Groups["field"].Value != fieldName || expression.Groups["parameter"].Value != methodMatch.Groups["parameter"].Value)
            throw Unsupported("The method body must return this.<field> + <parameter> or this.<field> * <parameter>.");
        if (implementationMatch.Groups["name"].Value != methodMatch.Groups["name"].Value ||
            implementationMatch.Groups["parameter"].Value != methodMatch.Groups["parameter"].Value)
            throw Unsupported("The class method must exactly implement the interface method signature.");

        if (mainMatch.Groups["class"].Value != className || mainMatch.Groups["method"].Value != methodMatch.Groups["name"].Value)
            throw Unsupported("The main routine must construct the class and call its implemented method.");
        if (!int.TryParse(mainMatch.Groups["value"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _) ||
            !int.TryParse(mainMatch.Groups["argument"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
            throw Unsupported("Constructor and method arguments must fit a signed 32-bit integer.");
        var sourceParts = new[]
        {
            (contractMatch.Index, contractMatch.Length),
            (classMatch.Index, bodyEnd - classMatch.Index + 1),
            (mainMatch.Index, mainMatch.Length)
        }.OrderByDescending(part => part.Index);
        string remainingSource = source;
        foreach ((int start, int length) in sourceParts) remainingSource = remainingSource.Remove(start, length);
        if (!string.IsNullOrWhiteSpace(remainingSource)) throw Unsupported("Source contains declarations outside the supported interface, class, and main routine.");

        var method = new CObjectMethod("int", methodMatch.Groups["name"].Value,
            [new CObjectParameter("int", methodMatch.Groups["parameter"].Value)],
            $"return self->{fieldName} {expression.Groups["operator"].Value} {methodMatch.Groups["parameter"].Value};");
        var contract = new CObjectInterface(interfaceName, [method with { Body = string.Empty }]);
        var classModel = new CObjectClass(className, [new CObjectField("int", fieldName)], [method], [interfaceName]);
        string generated = CObjectModelEmitter.Emit([contract], [classModel]);
        string variable = mainMatch.Groups["variable"].Value;
        return generated + "\n#include <stdio.h>\n\nint main(void)\n{\n" +
            $"    {className} {variable} = {{ .{fieldName} = {mainMatch.Groups["value"].Value} }};\n" +
            $"    {interfaceName} object = {className}_as_{interfaceName}(&{variable});\n" +
            $"    int result = object.vtable->{method.Name}(object.instance, {mainMatch.Groups["argument"].Value});\n" +
            $"    printf(\"%d\\n\", result);\n    return ferror(stdout) ? 1 : 0;\n}}\n";
    }

    private static string RemoveWhitespace(string value) => new(value.Where(character => !char.IsWhiteSpace(character)).ToArray());

    private static int FindClosingBrace(string source, int openingBrace)
    {
        int depth = 0;
        for (int index = openingBrace; index < source.Length; index++)
        {
            if (source[index] == '{') depth++;
            else if (source[index] == '}' && --depth == 0) return index;
        }
        throw Unsupported("Unterminated class declaration.");
    }

    private static LanguageSyntaxException Unsupported(string message) =>
        new(new LanguageDiagnostic($"Unsupported D object-model subset: {message}", 1, 1));
}
