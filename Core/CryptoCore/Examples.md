# CryptoCore examples

## basic

```basic
PRINT "SHA-256: "; SHA256$("hello")
```

## c

```c
#include <stdio.h>
int main(void) { puts(rb_hash_sha256_hex("hello")); return 0; }
```

## pascal

```pascal
program CryptoExample;
begin
  writeln(Sha256('hello'));
end.
```

## plm-bounded

```plm
DECLARE digest(65) BYTE;
DECLARE status INTEGER;
DO;
    status := CRYPTO_SHA256("hello", 5, digest, 65);
    PRINT("SHA-256 computed: ", digest);
END;
```

## modula-2-bounded

```modula2
MODULE CryptoExample;
IMPORT InOut;
TYPE DigestBuffer = ARRAY [0..64] OF CHAR;
VAR Digest: DigestBuffer;
    Status: INTEGER;
BEGIN
  Status := CRYPTO_SHA256("hello", 5, Digest, 65);
  InOut.WriteString(Digest);
  InOut.WriteLn;
END CryptoExample.
```

## ratfor-c11

```ratfor
unsigned char input[] = "hello";
char digest[65];
if (CRYPTO_SHA256(input, 5, digest, sizeof digest)) {
    rb_console_write_text(digest);
    rb_console_newline();
}
```

## awk-bounded

```awk
BEGIN { print rb_crypto_sha256_text("hello") }
```
