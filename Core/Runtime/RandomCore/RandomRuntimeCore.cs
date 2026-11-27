namespace RuntimeCore.Random;

public sealed class RandomRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = ["rb_random_seed", "rb_random_u32", "rb_random_range", "rb_random_real"];
    private static readonly string[] Aliases = ["RANDOM_SEED", "RANDOM_UINT32", "RANDOM_RANGE", "RANDOM_REAL"];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings,
            ["modula-2-bounded"] = DefineModula2Bindings,
            ["ratfor-c11"] = DefineRatforBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "random", "Random", "Seedable, reproducible PCG32 random values with inclusive integer ranges.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal", "plm-bounded", "modula-2-bounded", "ratfor-c11"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings(),
            ["c"] = DefineCBindings(),
            ["pascal"] = DefinePascalBindings(),
            ["plm-bounded"] = DefinePlmBindings(),
            ["modula-2-bounded"] = DefineModula2Bindings(),
            ["ratfor-c11"] = DefineRatforBindings()
        };

    private static RuntimeLanguageBinding DefineBasicBindings() => new("basic", [],
        [
            new(RuntimeLanguageMemberKind.Function, "RANDOMSEED", [new("seed", "Long")], "Double", "Reset the deterministic generator; returns one on success.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, "RANDOMUINT32", [], "Double", "Return the next value from the PCG32 sequence.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, "RANDOMRANGE", [new("minimum", "Double"), new("maximum", "Double")], "Double", "Return an unbiased value in the inclusive signed 32-bit range; minimum greater than maximum returns zero.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, "RANDOMREAL", [], "Double", "Return a reproducible value in the half-open interval [0, 1).", Functions[3])
        ]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding(
        "c", "uint64_t", "uint32_t", "int32_t", "double", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding(
        "pascal", "UInt64", "LongWord", "LongInt", "Double", ["RandomSeed", "RandomUInt32", "RandomRange", "RandomReal"]);

    private static RuntimeLanguageBinding DefinePlmBindings() => FeatureBinding(
        "plm-bounded", "UINT64", "UINT32", "INTEGER", "REAL", Aliases);

    private static RuntimeLanguageBinding DefineModula2Bindings() => FeatureBinding(
        "modula-2-bounded", "CARDINAL64", "CARDINAL", "INTEGER", "REAL", Aliases);

    private static RuntimeLanguageBinding DefineRatforBindings() => FeatureBinding(
        "ratfor-c11", "uint64_t", "uint32_t", "int32_t", "double", Aliases);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string seedType, string randomIntegerType, string integerType, string realType, IReadOnlyList<string> names) =>
        new(languageId,
            [new(seedType, "uint64_t"), new(randomIntegerType, "uint32_t", "RANDOM_UINT32 returns the next 32 random bits."), new(integerType, "int32_t"), new(realType, "double")],
            [
                new(RuntimeLanguageMemberKind.Function, names[0], [new("seed", seedType)], integerType, "Reset the deterministic generator; returns one on success.", Functions[0]),
                new(RuntimeLanguageMemberKind.Function, names[1], [], randomIntegerType, "Return the next value from the PCG32 sequence.", Functions[1]),
                new(RuntimeLanguageMemberKind.Function, names[2], [new("minimum", integerType), new("maximum", integerType)], integerType, "Return an unbiased value in the inclusive signed 32-bit range; minimum greater than maximum returns zero.", Functions[2]),
                new(RuntimeLanguageMemberKind.Function, names[3], [], realType, "Return a reproducible value in the half-open interval [0, 1).", Functions[3])
            ]);

    public IReadOnlyDictionary<string, RuntimeCFeatureDefinition> GetCFeatureDefinitions(RuntimeCoreContext context) =>
        new Dictionary<string, RuntimeCFeatureDefinition>(StringComparer.Ordinal)
        {
            [Functions[0]] = Feature(Functions[0], """
                static int rb_random_seed(uint64_t seed) {
                    rb_random_lock_acquire();
                    rb_random_state = seed;
                    rb_random_lock_release();
                    (void)rb_random_u32();
                    return 1;
                }
                """),
            [Functions[1]] = Feature(Functions[1], """
                static uint32_t rb_random_u32(void) {
                    rb_random_lock_acquire();
                    uint64_t oldState = rb_random_state;
                    rb_random_state = oldState * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
                    rb_random_lock_release();
                    uint32_t shifted = (uint32_t)(((oldState >> 18u) ^ oldState) >> 27u);
                    uint32_t rotation = (uint32_t)(oldState >> 59u);
                    return (shifted >> rotation) | (shifted << ((-(int32_t)rotation) & 31));
                }
                """),
            [Functions[2]] = Feature(Functions[2], """
                static int32_t rb_random_range(int32_t minimum, int32_t maximum) {
                    if (minimum > maximum) return 0;
                    uint64_t span = (uint64_t)((int64_t)maximum - (int64_t)minimum) + 1u;
                    uint64_t offset;
                    if (span == UINT64_C(4294967296)) {
                        offset = rb_random_u32();
                    } else {
                        uint32_t bound = (uint32_t)span;
                        uint32_t threshold = (uint32_t)(-bound) % bound;
                        uint32_t value;
                        do { value = rb_random_u32(); } while (value < threshold);
                        offset = value % bound;
                    }
                    return (int32_t)((int64_t)minimum + (int64_t)offset);
                }
                """),
            [Functions[3]] = Feature(Functions[3], """
                static double rb_random_real(void) {
                    return (double)rb_random_u32() * (1.0 / 4294967296.0);
                }
                """)
        };

    public string GetSourceTemplate(RuntimeCoreContext context) => string.Empty;

    private static RuntimeCFeatureDefinition Feature(string name, string code) => new(
        name, code, Includes: ["#include <stdint.h>"],
        GlobalDeclarations:
        [
            """
            static volatile long rb_random_lock = 0;
            #ifdef _MSC_VER
            long _InterlockedExchange(long volatile *Target, long Value);
            #pragma intrinsic(_InterlockedExchange)
            #endif
            #if !defined(_MSC_VER) && !defined(__GNUC__) && !defined(__clang__)
            #error The Random runtime requires MSVC, GCC, or Clang atomic intrinsics.
            #endif
            static void rb_random_lock_acquire(void) {
            #ifdef _MSC_VER
                while (_InterlockedExchange(&rb_random_lock, 1) != 0) { }
            #else
                while (__atomic_exchange_n(&rb_random_lock, 1, __ATOMIC_ACQUIRE) != 0) { }
            #endif
            }
            static void rb_random_lock_release(void) {
            #ifdef _MSC_VER
                _InterlockedExchange(&rb_random_lock, 0);
            #else
                __atomic_store_n(&rb_random_lock, 0, __ATOMIC_RELEASE);
            #endif
            }
            """,
            "static uint64_t rb_random_state = UINT64_C(0x853c49e6748fea9b);"
        ]);
}
