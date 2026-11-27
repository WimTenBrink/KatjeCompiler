# RuntimeCore.Abstractions Manual

This library defines the contract for generated-C runtime modules. It contains no UI and targets .NET 10 so runtime libraries can be reused by applications that compose C source.

## Contract

- `IRuntimeCore.Definition` describes a stable module ID, display name, summary, dependency IDs, C API identifiers, supported language-core IDs, and any platform/build prerequisites.
- `IRuntimeCore.GenerateC(RuntimeCoreContext)` returns the C fragment for that module, customized to the validated target and settings.
- `RuntimeCoreContext` carries the target platform, configured screen dimensions, graphics state, and optional SQLite amalgamation path.
- `RuntimeCoreComposer` resolves dependencies in dependency-first order, detects unknown IDs and cycles, validates context bounds, checks required SQLite configuration, and combines fragments into a `RuntimeCoreBuildPlan`.
- `RuntimeCoreBuildPlan` contains the composed C prelude, whether SDL2 graphics are required, and the included core IDs.

## Adding a runtime module

Implement `IRuntimeCore` in a standalone library referencing this project. Give the module a unique, stable ID, accurately list its C API functions and dependencies, and make `GenerateC` return complete C declarations/definitions with appropriate includes. Keep external requirements explicit in `RuntimeCoreDefinition` or its generation-time validation. Add the module to the owning application's catalog and give it language bindings for each supported language; supported APIs are made available automatically. Test the generated C with the target compiler.

Runtime modules currently return function definitions as C source text; this contract does not load .NET assemblies into generated executables and does not provide a binary plugin ABI.
