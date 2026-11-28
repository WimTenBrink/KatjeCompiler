# Identity for C

`rb_identity_uuid_text()` creates a lowercase version 4 UUID from the operating system's secure random source. It returns an empty string if secure randomness is unavailable. `rb_identity_uuid_valid(text)` checks the standard 8-4-4-4-12 hexadecimal form. A UUID is a unique identifier, not a password or access token.
