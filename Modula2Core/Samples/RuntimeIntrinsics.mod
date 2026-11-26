MODULE RuntimeIntrinsics;
IMPORT InOut;

TYPE
  TextBuffer = ARRAY [0..511] OF CHAR;
  ShortBuffer = ARRAY [0..127] OF CHAR;
  CryptoBuffer = ARRAY [0..255] OF CHAR;
  DigestBuffer = ARRAY [0..64] OF CHAR;
VAR
  Document: TextBuffer;
  Name: ShortBuffer;
  Encoded: CryptoBuffer;
  Decoded: CryptoBuffer;
  Digest1, Digest256: DigestBuffer;
  Status, DecodedLength, Enabled: INTEGER;
  Amount: REAL;
  Checksum: CARDINAL;

BEGIN
  Status := JSON_READ_FILE("sample.json", Document, 512);
  Status := JSON_GET_STRING(Document, "text", Name, 128);
  Status := JSON_GET_NUMBER(Document, "amount", Amount);
  Status := JSON_GET_BOOLEAN(Document, "enabled", Enabled);
  Status := JSON_ENCODE_STRING(Name, Encoded, 256);
  Status := JSON_WRITE_FILE("sample-copy.json", Document);
  Status := JSON_WRITE_STRING_FILE("sample-value.json", "text", Name);
  Status := CRYPTO_SHA1(Name, 4, Digest1, 65);
  Status := CRYPTO_SHA256(Name, 4, Digest256, 65);
  Status := CRYPTO_BASE64_ENCODE(Name, 4, Encoded, 256);
  Status := CRYPTO_BASE64_DECODE(Encoded, Decoded, 256, DecodedLength);
  Status := CRYPTO_HEX_ENCODE(Name, 4, Encoded, 256);
  Status := CRYPTO_HEX_DECODE(Encoded, Decoded, 256, DecodedLength);
  Checksum := CRYPTO_CRC32(Name, 4);
  InOut.WriteString("runtime intrinsics exercised");
  InOut.WriteLn;
END RuntimeIntrinsics.
