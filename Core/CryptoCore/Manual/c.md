# CryptoCore for C

CryptoCore includes Base64 and hexadecimal conversion, SHA digests, and CRC-32 checksums. Use `rb_crypto_sha384_text(text)` or `rb_crypto_sha512_text(text)` for convenient text digests; the byte-buffer functions accept an input pointer and length, an output buffer, and its capacity. Text helpers return temporary storage that may be replaced by a later call to the same helper.

SHA-1 is retained for compatibility; prefer SHA-256, SHA-384, or SHA-512 for integrity checks. These functions do not encrypt data or safely store passwords. Base64 and hexadecimal encodings are reversible representations, not encryption.

Example: `puts(rb_crypto_sha512_text("hello"));`
