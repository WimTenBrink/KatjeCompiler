# Katje.Dependencies

`Katje.Dependencies` is the solution-local source of NuGet package dependencies. The repository-level `Directory.Build.props` references this project from every project except itself, so package assets flow transitively to applications and libraries without repeating package versions in their project files.

The project targets both `net10.0` and `net10.0-windows`: platform-neutral projects use the former, and WinForms applications use the latter. OpenTK is available from the shared dependency library; the Windows-only OpenTK.GLControl package is included only for the Windows target so cross-platform projects are not forced to reference the Windows Desktop framework. Update package versions here and remove direct package references from consuming projects when adding dependencies.
