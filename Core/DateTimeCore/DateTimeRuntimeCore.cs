namespace RuntimeCore.DateTime;

public sealed class DateTimeRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings,
            ["ratfor-c11"] = DefineRatforBindings, ["awk-bounded"] = DefineAwkBindings
        };

    private static readonly string[] Functions = [
        "rb_datetime_now", "rb_datetime_format", "rb_datetime_parse_iso8601", "rb_datetime_format_value",
        "rb_time_unix", "rb_time_iso8601", "rb_time_sleep_ms", "rb_time_elapsed_ms"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "datetime", "Date and time", "UTC epoch, ISO-8601 parsing, formatting, sleeping, and high-resolution elapsed time.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal", "plm-bounded", "modula-2-bounded", "ratfor-c11", "awk-bounded"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings(),
            ["c"] = DefineCBindings(),
            ["pascal"] = DefinePascalBindings(),
            ["plm-bounded"] = DefinePlmBindings(),
            ["modula-2-bounded"] = DefineModula2Bindings(),
            ["ratfor-c11"] = DefineRatforBindings(),
            ["awk-bounded"] = DefineAwkBindings()
        };

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding(
        "basic", "String", "Double", "Integer",
        ["DATETIME", "DATEFORMAT$", "DATEPARSE", "DATEFORMAT$", "UNIXTIME", "ISO8601$", "SLEEP", "ELAPSEDMS"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "const char *", "double", "int", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding(
        "pascal", "String", "Real", "Integer", Functions);

    private static RuntimeLanguageBinding DefinePlmBindings() => FeatureBinding(
        "plm-bounded", "String", "Double", "Integer", Functions);

    private static RuntimeLanguageBinding DefineModula2Bindings() => FeatureBinding(
        "modula-2-bounded", "ARRAY OF CHAR", "REAL", "INTEGER",
        ["DATETIME_NOW", "DATETIME_FORMAT", "DATETIME_PARSE_ISO8601", "DATETIME_FORMAT_VALUE", "TIME_UNIX", "TIME_ISO8601", "TIME_SLEEP_MS", "TIME_ELAPSED_MS"]);

    private static RuntimeLanguageBinding DefineRatforBindings() => FeatureBinding(
        "ratfor-c11", "String", "Double", "Integer", Functions);

    private static RuntimeLanguageBinding DefineAwkBindings() => FeatureBinding(
        "awk-bounded", "String", "Double", "Integer", Functions);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string text, string real, string integer, IReadOnlyList<string> names)
    {
        RuntimeLanguageParameter Parameter(string name, string type) => new(name, type);
        RuntimeLanguageMember[] members =
        [
            new(RuntimeLanguageMemberKind.Function, names[0], [], real, GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [Parameter("epoch", real), Parameter("format", text), Parameter("buffer", "char *"), Parameter("capacity", "size_t"), Parameter("utc", integer)], "int", GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [Parameter("text", text), Parameter("epoch", real)], "int", GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [Parameter("epoch", real), Parameter("format", text), Parameter("utc", integer)], text, GeneratedCName: Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [], real, GeneratedCName: Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [], text, GeneratedCName: Functions[5]),
            new(RuntimeLanguageMemberKind.Procedure, names[6], [Parameter("milliseconds", "unsigned long")], GeneratedCName: Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [], real, GeneratedCName: Functions[7])
        ];
        return new(languageId, [new(real, "double"), new(text, "char *"), new("Boolean", "int")], members);
    }

    public IReadOnlyDictionary<string, RuntimeCFeatureDefinition> GetCFeatureDefinitions(RuntimeCoreContext context) =>
        new Dictionary<string, RuntimeCFeatureDefinition>(StringComparer.Ordinal)
        {
            ["rb_datetime_now"] = DefineNowFeature(),
            ["rb_datetime_format"] = DefineFormatFeature(),
            ["rb_datetime_format_value"] = DefineFormatValueFeature(),
            ["rb_datetime_digit"] = DefineDigitFeature(),
            ["rb_datetime_days"] = DefineDaysFeature(),
            ["rb_datetime_parse_iso8601"] = DefineParseFeature(),
            ["rb_time_unix"] = DefineUnixFeature(),
            ["rb_time_iso8601"] = DefineIso8601Feature(),
            ["rb_time_sleep_ms"] = DefineSleepFeature(context),
            ["rb_time_elapsed_ms"] = DefineElapsedFeature(context)
        };

    private static RuntimeCFeatureDefinition DefineNowFeature() => Feature(
        "rb_datetime_now", "static double rb_datetime_now(void) { return (double)time(NULL); }", ["#include <time.h>"]);

    private static RuntimeCFeatureDefinition DefineFormatFeature() => Feature("rb_datetime_format", """
        static int rb_datetime_format(double epoch, const char *format, char *buffer, size_t capacity, int utc) {
            if (!format || !buffer || capacity == 0) return 0;
            time_t value = (time_t)epoch;
            struct tm parts;
        #ifdef _WIN32
            if (utc) { if (gmtime_s(&parts, &value) != 0) return 0; }
            else { if (localtime_s(&parts, &value) != 0) return 0; }
        #else
            if (utc) { if (!gmtime_r(&value, &parts)) return 0; }
            else { if (!localtime_r(&value, &parts)) return 0; }
        #endif
            return strftime(buffer, capacity, format, &parts) != 0;
        }
        """, ["#include <stddef.h>", "#include <time.h>"],
        preprocessorDirectives: ["#ifndef _WIN32", "#define _POSIX_C_SOURCE 200809L", "#endif"]);

    private static RuntimeCFeatureDefinition DefineFormatValueFeature() => Feature("rb_datetime_format_value", """
        static const char *rb_datetime_format_value(double epoch, const char *format, int utc) {
            return rb_datetime_format(epoch, format, rb_datetime_result, sizeof rb_datetime_result, utc) ? rb_datetime_result : "";
        }
        """, ["#include <stddef.h>"], ["rb_datetime_format"],
        globalDeclarations: ["static char rb_datetime_result[128];"]);

    private static RuntimeCFeatureDefinition DefineDigitFeature() => Feature("rb_datetime_digit", """
        static int rb_datetime_digit(const char **cursor, int count, int *value) {
            int result = 0;
            for (int i = 0; i < count; ++i) {
                char ch = (*cursor)[i];
                if (ch < '0' || ch > '9') return 0;
                result = result * 10 + ch - '0';
            }
            *cursor += count;
            *value = result;
            return 1;
        }
        """);

    private static RuntimeCFeatureDefinition DefineDaysFeature() => Feature("rb_datetime_days", """
        static int64_t rb_datetime_days(int year, unsigned month, unsigned day) {
            year -= month <= 2u;
            int era = (year >= 0 ? year : year - 399) / 400;
            unsigned yoe = (unsigned)(year - era * 400);
            unsigned adjustedMonth = month > 2u ? month - 3u : month + 9u;
            unsigned doy = (153u * adjustedMonth + 2u) / 5u + day - 1u;
            unsigned doe = yoe * 365u + yoe / 4u - yoe / 100u + doy;
            return (int64_t)era * 146097 + (int64_t)doe - 719468;
        }
        """, ["#include <stdint.h>"]);

    private static RuntimeCFeatureDefinition DefineParseFeature() => Feature("rb_datetime_parse_iso8601", """
        static int rb_datetime_parse_iso8601(const char *text, double *epoch) {
            if (!text || !epoch) return 0;
            const char *cursor = text;
            int year, month, day, hour = 0, minute = 0, second = 0;
            if (!rb_datetime_digit(&cursor, 4, &year) || *cursor++ != '-' || !rb_datetime_digit(&cursor, 2, &month) || *cursor++ != '-' || !rb_datetime_digit(&cursor, 2, &day)) return 0;
            if (month < 1 || month > 12 || day < 1) return 0;
            int maximumDay = month == 2 ? ((year % 4 == 0 && (year % 100 != 0 || year % 400 == 0)) ? 29 : 28)
                : month == 4 || month == 6 || month == 9 || month == 11 ? 30 : 31;
            if (day > maximumDay) return 0;
            if (*cursor == 'T' || *cursor == 't' || *cursor == ' ') {
                ++cursor;
                if (!rb_datetime_digit(&cursor, 2, &hour) || *cursor++ != ':' || !rb_datetime_digit(&cursor, 2, &minute) || *cursor++ != ':' || !rb_datetime_digit(&cursor, 2, &second)) return 0;
                if (hour > 23 || minute > 59 || second > 60) return 0;
                if (*cursor == '.') {
                    ++cursor;
                    if (*cursor < '0' || *cursor > '9') return 0;
                    while (*cursor >= '0' && *cursor <= '9') ++cursor;
                }
                if (*cursor == 'Z' || *cursor == 'z') ++cursor;
                else if (*cursor == '+' || *cursor == '-') {
                    int sign = *cursor++ == '+' ? 1 : -1, offsetHour, offsetMinute;
                    if (!rb_datetime_digit(&cursor, 2, &offsetHour) || *cursor++ != ':' || !rb_datetime_digit(&cursor, 2, &offsetMinute) || offsetHour > 23 || offsetMinute > 59) return 0;
                    int offset = sign * (offsetHour * 60 + offsetMinute);
                    *epoch = (double)(rb_datetime_days(year, (unsigned)month, (unsigned)day) * 86400 + hour * 3600 + minute * 60 + second - offset * 60);
                    return *cursor == '\0';
                }
            }
            if (*cursor != '\0') return 0;
            *epoch = (double)(rb_datetime_days(year, (unsigned)month, (unsigned)day) * 86400 + hour * 3600 + minute * 60 + second);
            return 1;
        }
        """, ["#include <stdint.h>"], ["rb_datetime_digit", "rb_datetime_days"]);

    private static RuntimeCFeatureDefinition DefineUnixFeature() => Feature(
        "rb_time_unix", "static double rb_time_unix(void) { return (double)time(NULL); }", ["#include <time.h>"]);

    private static RuntimeCFeatureDefinition DefineIso8601Feature() => Feature("rb_time_iso8601", """
        static const char *rb_time_iso8601(void) {
            static char value[32];
            time_t now = time(NULL);
            struct tm parts;
        #ifdef _WIN32
            if (gmtime_s(&parts, &now) != 0) return "";
        #else
            if (!gmtime_r(&now, &parts)) return "";
        #endif
            return strftime(value, sizeof value, "%Y-%m-%dT%H:%M:%SZ", &parts) ? value : "";
        }
        """, ["#include <time.h>"],
        preprocessorDirectives: ["#ifndef _WIN32", "#define _POSIX_C_SOURCE 200809L", "#endif"]);

    private static RuntimeCFeatureDefinition DefineSleepFeature(RuntimeCoreContext context) => Feature("rb_time_sleep_ms", """
        static void rb_time_sleep_ms(unsigned long milliseconds) {
        #ifdef _WIN32
            Sleep((DWORD)milliseconds);
        #else
            struct timespec delay = { (time_t)(milliseconds / 1000ul), (long)(milliseconds % 1000ul) * 1000000L };
            while (nanosleep(&delay, &delay) != 0 && errno == EINTR) { }
        #endif
        }
        """, context.TargetPlatform == "Windows"
            ? ["#include <windows.h>", "#include <time.h>"]
            : ["#include <errno.h>", "#include <time.h>"],
        preprocessorDirectives: ["#ifndef _WIN32", "#define _POSIX_C_SOURCE 200809L", "#endif"]);

    private static RuntimeCFeatureDefinition DefineElapsedFeature(RuntimeCoreContext context) => Feature("rb_time_elapsed_ms", """
        static double rb_time_elapsed_ms(void) {
        #ifdef _WIN32
            static LARGE_INTEGER frequency;
            static LARGE_INTEGER start;
            LARGE_INTEGER now;
            if (frequency.QuadPart == 0) { QueryPerformanceFrequency(&frequency); QueryPerformanceCounter(&start); }
            QueryPerformanceCounter(&now);
            return frequency.QuadPart > 0 ? (double)(now.QuadPart - start.QuadPart) * 1000.0 / (double)frequency.QuadPart : 0.0;
        #else
            static struct timespec start;
            static int initialized;
            struct timespec now;
            if (clock_gettime(CLOCK_MONOTONIC, &now) != 0) return 0.0;
            if (!initialized) { start = now; initialized = 1; }
            return (double)(now.tv_sec - start.tv_sec) * 1000.0 + (double)(now.tv_nsec - start.tv_nsec) / 1000000.0;
        #endif
        }
        """, context.TargetPlatform == "Windows"
            ? ["#include <time.h>", "#include <windows.h>"]
            : ["#include <time.h>"],
        preprocessorDirectives: ["#ifndef _WIN32", "#define _POSIX_C_SOURCE 200809L", "#endif"]);

    private static RuntimeCFeatureDefinition Feature(
        string name,
        string code,
        IReadOnlyList<string>? includes = null,
        IReadOnlyList<string>? dependencies = null,
        IReadOnlyList<string>? preprocessorDirectives = null,
        IReadOnlyList<string>? globalDeclarations = null,
        IReadOnlyList<string>? typeDeclarations = null) =>
        new(name, code, dependencies, preprocessorDirectives, includes, globalDeclarations, typeDeclarations);

}
