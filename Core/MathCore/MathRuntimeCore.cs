namespace RuntimeCore.Math;

public sealed class MathRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings, ["modula-2-bounded"] = DefineModula2Bindings
        };

    private static readonly string[] Functions = [
        "rb_math_abs", "rb_math_sin", "rb_math_cos", "rb_math_tan", "rb_math_asin", "rb_math_acos", "rb_math_atan", "rb_math_atan2",
        "rb_math_sqrt", "rb_math_power", "rb_math_ln", "rb_math_log10", "rb_math_log2", "rb_math_exp", "rb_math_floor", "rb_math_ceil",
        "rb_math_round", "rb_math_trunc", "rb_math_sign", "rb_math_min", "rb_math_max", "rb_math_hypot", "rb_math_degrees", "rb_math_radians"
    ];

    public RuntimeCoreDefinition Definition { get; } = new(
        "math", "Math", "Portable trigonometric, logarithmic, power, rounding, comparison, and angle-conversion functions.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal", "modula-2-bounded"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings(),
            ["c"] = DefineCBindings(),
            ["pascal"] = DefinePascalBindings(),
            ["modula-2-bounded"] = DefineModula2Bindings()
        };

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", "Double");
    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "double");
    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", "Real");
    private static RuntimeLanguageBinding DefineModula2Bindings() => FeatureBinding("modula-2-bounded", "REAL");

    private static RuntimeLanguageBinding FeatureBinding(string languageId, string real)
    {
        string[] names = ["ABS", "SIN", "COS", "TAN", "ASIN", "ACOS", "ATAN", "ATAN2", "SQRT", "POWER", "LN", "LOG10", "LOG2", "EXP", "FLOOR", "CEIL", "ROUND", "TRUNC", "SIGN", "MIN", "MAX", "HYPOT", "DEGREES", "RADIANS"];
        RuntimeLanguageMember[] members = Functions.Select((function, index) =>
        {
            int arity = index is 7 or 9 or 19 or 20 or 21 ? 2 : 1;
            RuntimeLanguageParameter[] parameters = Enumerable.Range(0, arity)
                .Select(parameterIndex => new RuntimeLanguageParameter(parameterIndex == 0 ? "x" : "y", real)).ToArray();
            return new RuntimeLanguageMember(RuntimeLanguageMemberKind.Function,
                languageId == "c" ? function : names[index], parameters, real, $"Maps to {function}.", function);
        }).ToArray();
        return new(languageId, [new(real, "double", "Double-precision floating point.")], members);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <math.h>
        static double rb_math_abs(double x) { return fabs(x); }
        static double rb_math_sin(double x) { return sin(x); }
        static double rb_math_cos(double x) { return cos(x); }
        static double rb_math_tan(double x) { return tan(x); }
        static double rb_math_asin(double x) { return asin(x); }
        static double rb_math_acos(double x) { return acos(x); }
        static double rb_math_atan(double x) { return atan(x); }
        static double rb_math_atan2(double y, double x) { return atan2(y, x); }
        static double rb_math_sqrt(double x) { return sqrt(x); }
        static double rb_math_power(double x, double y) { return pow(x, y); }
        static double rb_math_ln(double x) { return log(x); }
        static double rb_math_log10(double x) { return log10(x); }
        static double rb_math_log2(double x) { return log2(x); }
        static double rb_math_exp(double x) { return exp(x); }
        static double rb_math_floor(double x) { return floor(x); }
        static double rb_math_ceil(double x) { return ceil(x); }
        static double rb_math_round(double x) { return round(x); }
        static double rb_math_trunc(double x) { return trunc(x); }
        static double rb_math_sign(double x) { return (double)((x > 0.0) - (x < 0.0)); }
        static double rb_math_min(double x, double y) { return fmin(x, y); }
        static double rb_math_max(double x, double y) { return fmax(x, y); }
        static double rb_math_hypot(double x, double y) { return hypot(x, y); }
        static double rb_math_degrees(double x) { return x * (180.0 / 3.14159265358979323846); }
        static double rb_math_radians(double x) { return x * (3.14159265358979323846 / 180.0); }
        """;
}
