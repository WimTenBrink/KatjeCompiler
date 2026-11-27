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
