# Identity for BASIC

`UUID$()` creates a lowercase version 4 UUID using the operating system's secure random source. `UUIDVALID(text)` checks the standard 8-4-4-4-12 hexadecimal form. UUID creation returns an empty string if secure randomness is unavailable. A UUID is a unique identifier, not a password or access token.
