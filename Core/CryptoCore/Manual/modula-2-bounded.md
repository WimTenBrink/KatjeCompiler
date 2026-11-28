# CryptoCore runtime for Modula-2

This reference explains CryptoCore functions available to the bounded Modula-2 language core. The feature list shows the names and syntax to use in a program.

CryptoCore includes Base64 and hexadecimal conversion, SHA digests, and CRC-32 checksums. `rb_crypto_sha384_text(text)` and `rb_crypto_sha512_text(text)` return lowercase hexadecimal digests. The buffer-based digest functions accept bytes, their length, an output buffer, and its capacity.

SHA-1 is retained for compatibility; prefer SHA-256, SHA-384, or SHA-512 for integrity checks. These functions do not encrypt data or safely store passwords. Base64 and hexadecimal encodings are reversible representations, not encryption.

Example: `rb_crypto_sha512_text("hello")`
