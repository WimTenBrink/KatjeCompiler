# KatjeCompiler AI providers

This solution-local library contains the AI provider adapters, model catalog, task queue, and encrypted provider vault used by KatjeCompiler Studio. Provider credentials and settings are stored under `%APPDATA%\Katje\KatjeCompiler`; the encrypted vault is DPAPI-protected for the current Windows user. On first use, an existing shared `%APPDATA%\Katje\Providers` vault is copied into the KatjeCompiler settings folder without decrypting or exposing its secrets.

Use **Tools > AI Providers & Models** to manage provider endpoints and status, model inventory and capabilities, named API keys, and defaults. Runtime adapters are included for the built-in providers; custom provider records can be maintained as metadata but require a matching adapter to execute.
