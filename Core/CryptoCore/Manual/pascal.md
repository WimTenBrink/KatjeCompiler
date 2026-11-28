# CryptoCore for Pascal

CryptoCore includes Base64 and hexadecimal conversion, SHA digests, and CRC-32 checksums. Use `SHA384(text)` or `SHA512(text)` for lowercase hexadecimal digests. The SHA functions return text; Base64 and hexadecimal helpers convert text representations, and CRC-32 detects accidental changes.

SHA-1 is retained for compatibility; prefer SHA-256, SHA-384, or SHA-512 for integrity checks. These functions do not encrypt data or safely store passwords. Base64 and hexadecimal encodings are reversible representations, not encryption.

Example: `WriteLn(SHA512('hello'));`
