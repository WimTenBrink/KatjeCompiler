# MathCore

MathCore is a platform-neutral generated-C runtime module for KatjeCompiler projects. It provides a shared set of numeric functions so language translators can target one API instead of emitting separate math implementations. The C runtime uses the standard `<math.h>` library.

The module implements `IRuntimeCore` from `RuntimeCore.Abstractions`, has stable ID `math`, and has no other runtime-core dependencies. Linux builds link `libm`; Windows uses the compiler's math runtime. See [Manual.md](Manual.md) for the generated API and usage details.
