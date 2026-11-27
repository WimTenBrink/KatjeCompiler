# SysInfoCore

SysInfoCore exposes read-only system details for Windows and Linux through BASIC, C, and Pascal bindings. It reports OS name/version, host name, logical CPU count, total/available physical memory, IPv4 network interface names and addresses, and disk roots with total/free bytes.

Network and disk indices are zero-based. On Windows, disk roots are available drive letters; on Linux, the only root is `/`. Memory and disk byte counts use floating-point numbers so large values fit. An unavailable string or failed query returns an empty string or zero. SysInfo string results share a temporary buffer: copy a result if it must remain valid after another SysInfo string call.

See the language-specific manual for source names and signatures. Runtime functions are emitted only when referenced.
