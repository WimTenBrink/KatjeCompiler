# RuntimeCore.Abstractions

RuntimeCore.Abstractions is the platform-neutral contract shared by generated-C runtime libraries. It defines `IRuntimeCore`, `RuntimeCoreDefinition`, `RuntimeCoreContext`, `RuntimeCoreBuildPlan`, and the dependency-aware `RuntimeCoreComposer`.

The composer validates selected core IDs and platform configuration, resolves dependencies, detects cycles, verifies required SQLite input, and produces ordered C source fragments. It is a .NET library; the emitted C is compiled into the user's executable rather than loaded from this assembly at runtime. See [Manual.md](Manual.md) for the extension contract.
