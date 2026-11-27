---
applyTo: "{FacePage,GitHome,MailMaster,MathMaster,MusicMaker,WebAnalyzer}/**"
---

# Application project overlay

Base instructions: `../../github_copilot.md` (repository root). Apply the base instructions first.

- Use `Browser/Browser.csproj` as the base project file for every new WinForms application in this solution. Copy it into the new application folder, then update the assembly identity, application icon, references, linked documentation, and publish script for the new app.
- Keep application-specific behavior isolated in its owning project. Reuse shared window layout, logging, security, browser, background-task, and AI libraries instead of duplicating them.
- Hard requirement: every user-triggered action involving substantive I/O, network, database, AI, parsing, indexing, validation, or other non-UI work must be enqueued in the shared All Tasks system and run on its background worker/processor. Show every such action in All Tasks, provide cancellation and useful progress/activity where applicable, use bounded multi-worker concurrency, and show busy state in document and application status bars. Keep only strictly UI-related control/layout work on the UI thread; never block it or run substantive work in event handlers.
- Enable word wrap on every multiline `TextBox` and `RichTextBox`.
- Preserve the application's existing `Forms/`, `Models/`, `Security/`, `Services/`, and SQLite migration boundaries.
- Build the changed application in Release configuration and update its README/project documentation when behavior or dependencies change.
- KatjeCompiler changes must preserve the solution folders `/Core/Language/` and `/Core/Runtime/`. One assembly per `ILanguageCore` implementation and one assembly per `IRuntimeCore` implementation is mandatory.
- Do not create separate LanguageCore.Abstractions or RuntimeCore.Abstractions projects. Keep contracts and registry/composer behavior in the merged `LanguageCore` and `RuntimeCore` projects.
- Runtime availability comes from each Runtime Core's `LanguageBindings`; do not maintain a duplicate language-owned allowlist or runtime enable/disable selector.
- Maintain the language/runtime function, procedure, type, and data-model matrix in `Core/RuntimeCore/README.md` for every supported and intentionally unsupported combination.
- Every runtime implementation belongs to its own assembly under `Core/Runtime/` and exposes `IRuntimeCore.LanguageBindings` as a language-ID-to-binding-factory dictionary. Define a separate language-specific `FeatureBinding` method for each supported language; keys must match `RuntimeCoreDefinition.SupportedLanguageIds`. Do not add a shared inferred binding catalog.
- Every feature binding contains separate method and data-type dictionaries keyed by source name. Method metadata includes overload signatures, parameter names/types/optionality, optional return types, descriptions, generated-C names, and C-emission delegates; data types include generated-C mappings/declarations and an emitter. Keep these definitions and emitters with the runtime implementation.
- `IRuntimeCore.GenerateC` takes the active language and used feature names, emits only referenced features and required dependencies, and emits each method once per generation session. CompilerCore and RuntimeCoreDefinition expose the bindings to the IDE; runtime availability is determined solely by binding keys.
- For now, CompilerCore references and registers available language/runtime assemblies. Keep each core self-contained so app-folder discovery can be added later without changing the core contracts.
- Runtime and language implementation projects must remain independently reusable: language projects reference only `LanguageCore`, and runtime projects reference only `RuntimeCore`. Declare directly used NuGet packages on their consuming projects; versions are managed centrally in `Directory.Packages.props`.
