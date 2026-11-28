```modula2
MODULE CryptoExample;
IMPORT InOut;
TYPE DigestBuffer = ARRAY [0..128] OF CHAR;
VAR Digest: DigestBuffer;
    Status: INTEGER;
BEGIN
  Status := CRYPTO_SHA512("hello", 5, Digest, 129);
  InOut.WriteString(Digest);
  InOut.WriteLn;
END CryptoExample.
```
