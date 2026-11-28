# CryptoCore for AWK

CryptoCore includes Base64 and hexadecimal conversion, SHA digests, and CRC-32 checksums. `rb_crypto_sha384_text(text)` and `rb_crypto_sha512_text(text)` return lowercase hexadecimal digests. The buffer-based digest functions accept bytes, their length, an output buffer, and its capacity.

SHA-1 is retained for compatibility; prefer SHA-256, SHA-384, or SHA-512 for integrity checks. These functions do not encrypt data or safely store passwords. Base64 and hexadecimal encodings are reversible representations, not encryption.

Example: `BEGIN { print rb_crypto_sha512_text("hello") }`
