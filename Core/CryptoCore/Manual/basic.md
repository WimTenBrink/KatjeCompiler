# CryptoCore for BASIC

CryptoCore provides text encoding and digest functions that can help a small program store, compare, or display text safely. The functions shown in the feature list use BASIC syntax.

`SHA1$`, `SHA224$`, `SHA256$`, `SHA384$`, and `SHA512$` return lowercase hexadecimal digests. SHA-1 is included for compatibility; prefer SHA-256 or stronger for integrity checks. These hashes are not encryption or password-storage functions. `BASE64$` encodes text and `BASE64DECODE$` decodes text; `HEX$` and `HEXDECODE$` convert text to and from hexadecimal. `CRC32` returns a checksum useful for detecting accidental changes, not for security.

Example: `PRINT SHA512$("hello")` prints a 128-character digest.
