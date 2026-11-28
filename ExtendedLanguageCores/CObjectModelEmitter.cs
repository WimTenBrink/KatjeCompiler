using System.Text;
using System.Text.RegularExpressions;

namespace ExtendedLanguageCores;

public sealed record CObjectParameter(string Type, string Name);
public sealed record CObjectField(string Type, string Name);
public sealed record CObjectMethod(string ReturnType, string Name, IReadOnlyList<CObjectParameter> Parameters, string Body);
public sealed record CObjectInterface(string Name, IReadOnlyList<CObjectMethod> Methods);
public sealed record CObjectClass(string Name, IReadOnlyList<CObjectField> Fields, IReadOnlyList<CObjectMethod> Methods,
    IReadOnlyList<string> Interfaces);

public static partial class CObjectModelEmitter
{
    private static readonly Regex IdentifierPattern = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
    private static readonly Regex TypePattern = new(@"^(?:const\s+)?[A-Za-z_][A-Za-z0-9_]*(?:\s*\*)*$", RegexOptions.CultureInvariant);

    public static string Emit(IReadOnlyList<CObjectInterface> interfaces, IReadOnlyList<CObjectClass> classes)
    {
        ArgumentNullException.ThrowIfNull(interfaces);
        ArgumentNullException.ThrowIfNull(classes);
        Validate(interfaces, classes);

        var output = new StringBuilder("#include <stddef.h>\n\n");
        foreach (CObjectClass item in classes) output.Append("typedef struct ").Append(item.Name).Append(' ').Append(item.Name).AppendLine(";");
        foreach (CObjectInterface item in interfaces)
        {
            output.Append("typedef struct ").Append(item.Name).Append(' ').Append(item.Name).AppendLine(";");
            output.Append("typedef struct ").Append(item.Name).AppendLine("_vtable {");
            if (item.Methods.Count == 0) output.AppendLine("    unsigned char _marker;");
            foreach (CObjectMethod method in item.Methods)
                output.Append("    ").Append(method.ReturnType).Append(" (*").Append(method.Name).Append(")(void *instance")
                    .Append(FormatParameterTypes(method.Parameters)).AppendLine(");");
            output.Append("} ").Append(item.Name).AppendLine("_vtable;");
            output.Append("struct ").Append(item.Name).AppendLine(" {");
            output.Append("    const ").Append(item.Name).AppendLine("_vtable *vtable;");
            output.AppendLine("    void *instance;");
            output.AppendLine("};");
        }
        foreach (CObjectClass item in classes)
        {
            output.Append("struct ").Append(item.Name).AppendLine(" {");
            if (item.Fields.Count == 0) output.AppendLine("    unsigned char _marker;");
            foreach (CObjectField field in item.Fields) output.Append("    ").Append(field.Type).Append(' ').Append(field.Name).AppendLine(";");
            output.AppendLine("};");
            foreach (CObjectMethod method in item.Methods)
                output.Append(method.ReturnType).Append(' ').Append(item.Name).Append('_').Append(method.Name).Append('(')
                    .Append(item.Name).Append(" *self").Append(FormatParameters(method.Parameters)).AppendLine(");");
        }
        output.AppendLine();

        foreach (CObjectClass item in classes)
            foreach (CObjectMethod method in item.Methods)
            {
                output.Append(method.ReturnType).Append(' ').Append(item.Name).Append('_').Append(method.Name).Append('(')
                    .Append(item.Name).Append(" *self").Append(FormatParameters(method.Parameters)).AppendLine(") {");
                foreach (string line in method.Body.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
                    if (line.Length > 0) output.Append("    ").AppendLine(line);
                output.AppendLine("}");
            }

        foreach (CObjectClass item in classes)
            foreach (string interfaceName in item.Interfaces)
            {
                CObjectInterface contract = interfaces.Single(candidate => candidate.Name == interfaceName);
                foreach (CObjectMethod required in contract.Methods)
                {
                    CObjectMethod implementation = FindImplementation(item, required);
                    output.Append("static ").Append(required.ReturnType).Append(' ').Append(item.Name).Append('_').Append(interfaceName).Append('_')
                        .Append(required.Name).Append("(void *instance").Append(FormatParameters(required.Parameters)).AppendLine(") {");
                    string call = $"{item.Name}_{implementation.Name}(({item.Name} *)instance{FormatArguments(required.Parameters)})";
                    output.Append("    ");
                    if (required.ReturnType != "void") output.Append("return ");
                    output.Append(call).AppendLine(";");
                    output.AppendLine("}");
                }
                output.Append("static const ").Append(interfaceName).Append("_vtable ").Append(item.Name).Append('_').Append(interfaceName).AppendLine("_vtable = {");
                foreach (CObjectMethod required in contract.Methods)
                    output.Append("    .").Append(required.Name).Append(" = ").Append(item.Name).Append('_').Append(interfaceName).Append('_').Append(required.Name).AppendLine(",");
                output.AppendLine("};");
                output.Append("static inline ").Append(interfaceName).Append(' ').Append(item.Name).Append("_as_").Append(interfaceName)
                    .Append('(').Append(item.Name).AppendLine(" *instance) {");
                output.Append("    return (").Append(interfaceName).Append("){ &").Append(item.Name).Append('_').Append(interfaceName)
                    .AppendLine("_vtable, instance };");
                output.AppendLine("}");
            }

        return output.ToString();
    }

    private static void Validate(IReadOnlyList<CObjectInterface> interfaces, IReadOnlyList<CObjectClass> classes)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (CObjectInterface contract in interfaces)
        {
            ValidateIdentifier(contract.Name, "interface");
            if (!names.Add(contract.Name)) throw new ArgumentException($"Duplicate object-model type '{contract.Name}'.");
            ValidateMethods(contract.Methods, contract.Name);
        }
        foreach (CObjectClass item in classes)
        {
            ValidateIdentifier(item.Name, "class");
            if (!names.Add(item.Name)) throw new ArgumentException($"Duplicate object-model type '{item.Name}'.");
            ValidateMethods(item.Methods, item.Name);
            var fieldNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (CObjectField field in item.Fields)
            {
                ValidateType(field.Type);
                ValidateIdentifier(field.Name, "field");
                if (!fieldNames.Add(field.Name)) throw new ArgumentException($"Duplicate field '{field.Name}' in class '{item.Name}'.");
            }
            if (item.Interfaces.Distinct(StringComparer.Ordinal).Count() != item.Interfaces.Count)
                throw new ArgumentException($"Class '{item.Name}' lists an interface more than once.");
            foreach (string interfaceName in item.Interfaces)
            {
                CObjectInterface contract = interfaces.SingleOrDefault(candidate => candidate.Name == interfaceName)
                    ?? throw new ArgumentException($"Class '{item.Name}' implements unknown interface '{interfaceName}'.");
                foreach (CObjectMethod method in contract.Methods) _ = FindImplementation(item, method);
            }
        }
    }

    private static void ValidateMethods(IReadOnlyList<CObjectMethod> methods, string owner)
    {
        var methodNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (CObjectMethod method in methods)
        {
            ValidateType(method.ReturnType);
            ValidateIdentifier(method.Name, "method");
            if (!methodNames.Add(method.Name)) throw new ArgumentException($"Duplicate method '{method.Name}' in '{owner}'.");
            var parameterNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (CObjectParameter parameter in method.Parameters)
            {
                ValidateType(parameter.Type);
                ValidateIdentifier(parameter.Name, "parameter");
                if (parameter.Name == "self" || !parameterNames.Add(parameter.Name))
                    throw new ArgumentException($"Duplicate or reserved parameter name '{parameter.Name}' in '{owner}.{method.Name}'.");
            }
            ArgumentNullException.ThrowIfNull(method.Body);
        }
    }

    private static CObjectMethod FindImplementation(CObjectClass item, CObjectMethod required)
    {
        CObjectMethod? implementation = item.Methods.SingleOrDefault(method => method.Name == required.Name);
        if (implementation is null || implementation.ReturnType != required.ReturnType ||
            !SameParameters(implementation.Parameters, required.Parameters))
            throw new ArgumentException($"Class '{item.Name}' does not implement '{required.Name}' with the signature declared by its interface.");
        return implementation;
    }

    private static bool SameParameters(IReadOnlyList<CObjectParameter> left, IReadOnlyList<CObjectParameter> right) =>
        left.Count == right.Count && left.Zip(right).All(pair => pair.First.Type == pair.Second.Type);

    private static void ValidateIdentifier(string value, string kind)
    {
        if (!IdentifierPattern.IsMatch(value)) throw new ArgumentException($"Invalid C {kind} identifier '{value}'.");
    }

    private static void ValidateType(string value)
    {
        if (!TypePattern.IsMatch(value)) throw new ArgumentException($"Invalid C object-model type '{value}'.");
    }

    private static string FormatParameterTypes(IReadOnlyList<CObjectParameter> parameters) => string.Concat(parameters.Select(parameter => $", {parameter.Type}"));
    private static string FormatParameters(IReadOnlyList<CObjectParameter> parameters) => string.Concat(parameters.Select(parameter => $", {parameter.Type} {parameter.Name}"));
    private static string FormatArguments(IReadOnlyList<CObjectParameter> parameters) => string.Concat(parameters.Select(parameter => $", {parameter.Name}"));
}
