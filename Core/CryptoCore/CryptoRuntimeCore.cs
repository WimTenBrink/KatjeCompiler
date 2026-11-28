namespace RuntimeCore.Crypto;

public sealed class CryptoRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings,
            ["plm-bounded"] = DefinePlmBindings, ["modula-2-bounded"] = DefineModula2Bindings,
            ["ratfor-c11"] = DefineRatforBindings, ["awk-bounded"] = DefineAwkBindings
        };

    private static readonly string[] Functions = [
        "rb_crypto_base64_encode", "rb_crypto_base64_decode", "rb_crypto_hex_encode", "rb_crypto_hex_decode",
        "rb_crypto_sha1", "rb_crypto_sha224", "rb_crypto_sha256", "rb_crypto_sha384", "rb_crypto_sha512", "rb_crypto_crc32", "rb_crypto_base64_text", "rb_crypto_base64_decode_text",
        "rb_crypto_hex_text", "rb_crypto_hex_decode_text", "rb_crypto_sha1_text", "rb_crypto_sha224_text", "rb_crypto_sha256_text", "rb_crypto_sha384_text", "rb_crypto_sha512_text", "rb_crypto_crc32_text",
        "rb_hash_crc32", "rb_hash_fnv1a64", "rb_hash_sha256_hex", "rb_base64_encode", "rb_base64_decode"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "crypto", "Cryptography", "Base64 and hexadecimal encoding, SHA-1/SHA-224/SHA-256/SHA-384/SHA-512 digests, and CRC-32 checksums.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal", "plm-bounded", "modula-2-bounded", "ratfor-c11", "awk-bounded"],
        ApiFunctionsByLanguage: new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = ["rb_crypto_base64_text", "rb_crypto_base64_decode_text", "rb_crypto_hex_text", "rb_crypto_hex_decode_text", "rb_crypto_sha1_text", "rb_crypto_sha224_text", "rb_crypto_sha256_text", "rb_crypto_sha384_text", "rb_crypto_sha512_text", "rb_crypto_crc32_text"],
            ["c"] = Functions,
            ["pascal"] = ["rb_crypto_base64_text", "rb_crypto_base64_decode_text", "rb_crypto_hex_text", "rb_crypto_hex_decode_text", "rb_crypto_sha1_text", "rb_crypto_sha224_text", "rb_crypto_sha256_text", "rb_crypto_sha384_text", "rb_crypto_sha512_text", "rb_crypto_crc32_text"],
            ["plm-bounded"] = Functions,
            ["modula-2-bounded"] = Functions,
            ["ratfor-c11"] = Functions,
            ["awk-bounded"] = Functions
        });

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings(),
            ["c"] = DefineCBindings(),
            ["pascal"] = DefinePascalBindings(),
            ["plm-bounded"] = DefinePlmBindings(),
            ["modula-2-bounded"] = DefineModula2Bindings(),
            ["ratfor-c11"] = DefineRatforBindings(),
            ["awk-bounded"] = DefineAwkBindings()
        };

    private static RuntimeLanguageBinding DefineBasicBindings() => TextBinding("basic",
        ("SHA1$", "rb_crypto_sha1_text", "String", "Return the SHA-1 digest of text as lowercase hexadecimal."),
        ("SHA224$", "rb_crypto_sha224_text", "String", "Return the SHA-224 digest of text as lowercase hexadecimal."),
        ("SHA256$", "rb_crypto_sha256_text", "String", "Return the SHA-256 digest of text as lowercase hexadecimal."),
        ("SHA384$", "rb_crypto_sha384_text", "String", "Return the SHA-384 digest of text as lowercase hexadecimal."),
        ("SHA512$", "rb_crypto_sha512_text", "String", "Return the SHA-512 digest of text as lowercase hexadecimal."),
        ("BASE64$", "rb_crypto_base64_text", "String", "Encode text as Base64."),
        ("BASE64DECODE$", "rb_crypto_base64_decode_text", "String", "Decode Base64 text; use this for text payloads."),
        ("HEX$", "rb_crypto_hex_text", "String", "Encode text as lowercase hexadecimal."),
        ("HEXDECODE$", "rb_crypto_hex_decode_text", "String", "Decode hexadecimal text to a text value."),
        ("CRC32", "rb_crypto_crc32_text", "Integer", "Return a CRC-32 checksum for text; this detects accidental changes, not tampering."));
    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "const char *", "const unsigned char *", "size_t");
    private static RuntimeLanguageBinding DefinePascalBindings() => TextBinding("pascal",
        ("SHA1", "rb_crypto_sha1_text", "String", "Return the SHA-1 digest of text as lowercase hexadecimal."),
        ("SHA224", "rb_crypto_sha224_text", "String", "Return the SHA-224 digest of text as lowercase hexadecimal."),
        ("SHA256", "rb_crypto_sha256_text", "String", "Return the SHA-256 digest of text as lowercase hexadecimal."),
        ("SHA384", "rb_crypto_sha384_text", "String", "Return the SHA-384 digest of text as lowercase hexadecimal."),
        ("SHA512", "rb_crypto_sha512_text", "String", "Return the SHA-512 digest of text as lowercase hexadecimal."),
        ("Base64Encode", "rb_crypto_base64_text", "String", "Encode text as Base64."),
        ("Base64Decode", "rb_crypto_base64_decode_text", "String", "Decode Base64 text; use this for text payloads."),
        ("HexEncode", "rb_crypto_hex_text", "String", "Encode text as lowercase hexadecimal."),
        ("HexDecode", "rb_crypto_hex_decode_text", "String", "Decode hexadecimal text to a text value."),
        ("CRC32", "rb_crypto_crc32_text", "Integer", "Return a CRC-32 checksum for text; this detects accidental changes, not tampering."));
    private static RuntimeLanguageBinding TextBinding(string languageId, params (string Name, string Function, string Result, string Description)[] functions) =>
        new(languageId, [], functions.Select(item => new RuntimeLanguageMember(RuntimeLanguageMemberKind.Function, item.Name,
            [new RuntimeLanguageParameter("text", "String")], item.Result, item.Description, item.Function)).ToArray());
    private static RuntimeLanguageBinding DefinePlmBindings() => FeatureBinding("plm-bounded", "String", "ByteArray", "Integer");
    private static RuntimeLanguageBinding DefineModula2Bindings() => FeatureBinding("modula-2-bounded", "ARRAY OF CHAR", "ARRAY OF BYTE", "CARDINAL");
    private static RuntimeLanguageBinding DefineRatforBindings() => FeatureBinding("ratfor-c11", "String", "ByteArray", "Integer");
    private static RuntimeLanguageBinding DefineAwkBindings() => FeatureBinding("awk-bounded", "String", "ByteArray", "Integer");

    private static RuntimeLanguageBinding FeatureBinding(string languageId, string text, string bytes, string integer)
    {
        RuntimeLanguageParameter Parameter(string name, string type) => new(name, type);
        RuntimeLanguageMember Map(string name, RuntimeLanguageParameter[] parameters, string? result = "Boolean") =>
            new(RuntimeLanguageMemberKind.Function, name, parameters, result, Describe(name), name);
        RuntimeLanguageMember[] members =
        [
            Map("rb_crypto_base64_encode", [Parameter("input", bytes), Parameter("length", integer), Parameter("output", "char *"), Parameter("capacity", integer)]),
            Map("rb_crypto_base64_decode", [Parameter("input", text), Parameter("output", "unsigned char *"), Parameter("capacity", integer), Parameter("written", integer + " *")]),
            Map("rb_crypto_hex_encode", [Parameter("input", bytes), Parameter("length", integer), Parameter("output", "char *"), Parameter("capacity", integer)]),
            Map("rb_crypto_hex_decode", [Parameter("input", text), Parameter("output", "unsigned char *"), Parameter("capacity", integer), Parameter("written", integer + " *")]),
            Map("rb_crypto_sha1", [Parameter("input", bytes), Parameter("length", integer), Parameter("output", "char *"), Parameter("capacity", integer)]),
            Map("rb_crypto_sha224", [Parameter("input", bytes), Parameter("length", integer), Parameter("output", "char *"), Parameter("capacity", integer)]),
            Map("rb_crypto_sha256", [Parameter("input", bytes), Parameter("length", integer), Parameter("output", "char *"), Parameter("capacity", integer)]),
            Map("rb_crypto_sha384", [Parameter("input", bytes), Parameter("length", integer), Parameter("output", "char *"), Parameter("capacity", integer)]),
            Map("rb_crypto_sha512", [Parameter("input", bytes), Parameter("length", integer), Parameter("output", "char *"), Parameter("capacity", integer)]),
            Map("rb_crypto_crc32", [Parameter("input", bytes), Parameter("length", integer)], "uint32_t"),
            Map("rb_crypto_base64_text", [Parameter("input", text)], text),
            Map("rb_crypto_base64_decode_text", [Parameter("input", text)], text),
            Map("rb_crypto_hex_text", [Parameter("input", text)], text),
            Map("rb_crypto_hex_decode_text", [Parameter("input", text)], text),
            Map("rb_crypto_sha1_text", [Parameter("input", text)], text),
            Map("rb_crypto_sha224_text", [Parameter("input", text)], text),
            Map("rb_crypto_sha256_text", [Parameter("input", text)], text),
            Map("rb_crypto_sha384_text", [Parameter("input", text)], text),
            Map("rb_crypto_sha512_text", [Parameter("input", text)], text),
            Map("rb_crypto_crc32_text", [Parameter("input", text)], "uint32_t"),
            Map("rb_hash_crc32", [Parameter("input", text)], "uint32_t"),
            Map("rb_hash_fnv1a64", [Parameter("input", text)], "uint64_t"),
            Map("rb_hash_sha256_hex", [Parameter("input", text)], text),
            Map("rb_base64_encode", [Parameter("input", text)], text),
            Map("rb_base64_decode", [Parameter("input", text)], text)
        ];
        return new(languageId,
            [new(text, "char *"), new(bytes, "unsigned char *"), new("uint32_t", "uint32_t"), new("uint64_t", "uint64_t")], members);
    }

    private static string Describe(string functionName) => functionName switch
    {
        "rb_crypto_base64_encode" => "Encode bytes into Base64 text using the supplied output buffer.",
        "rb_crypto_base64_decode" => "Decode valid Base64 text into bytes and report the decoded length.",
        "rb_crypto_hex_encode" => "Encode bytes into lowercase hexadecimal using the supplied output buffer.",
        "rb_crypto_hex_decode" => "Decode valid hexadecimal text into bytes and report the decoded length.",
        "rb_crypto_sha1" => "Return the SHA-1 digest of bytes as lowercase hexadecimal; retained for compatibility.",
        "rb_crypto_sha224" => "Return the SHA-224 digest of bytes as lowercase hexadecimal.",
        "rb_crypto_sha256" => "Return the SHA-256 digest of bytes as lowercase hexadecimal.",
        "rb_crypto_sha384" => "Return the SHA-384 digest of bytes as lowercase hexadecimal.",
        "rb_crypto_sha512" => "Return the SHA-512 digest of bytes as lowercase hexadecimal.",
        "rb_crypto_crc32" => "Calculate a CRC-32 checksum for bytes; it is not a security feature.",
        "rb_crypto_base64_text" => "Encode text as Base64.",
        "rb_crypto_base64_decode_text" => "Decode Base64 text to a text value.",
        "rb_crypto_hex_text" => "Encode text as lowercase hexadecimal.",
        "rb_crypto_hex_decode_text" => "Decode hexadecimal text to a text value.",
        "rb_crypto_sha1_text" => "Return the SHA-1 digest of text as lowercase hexadecimal; retained for compatibility.",
        "rb_crypto_sha224_text" => "Return the SHA-224 digest of text as lowercase hexadecimal.",
        "rb_crypto_sha256_text" => "Return the SHA-256 digest of text as lowercase hexadecimal.",
        "rb_crypto_sha384_text" => "Return the SHA-384 digest of text as lowercase hexadecimal.",
        "rb_crypto_sha512_text" => "Return the SHA-512 digest of text as lowercase hexadecimal.",
        "rb_crypto_crc32_text" or "rb_hash_crc32" => "Calculate a CRC-32 checksum for text; it is not a security feature.",
        "rb_hash_fnv1a64" => "Calculate a 64-bit FNV-1a hash for non-security uses.",
        "rb_hash_sha256_hex" => "Return the SHA-256 digest of text as lowercase hexadecimal.",
        "rb_base64_encode" => "Encode text as Base64.",
        "rb_base64_decode" => "Decode Base64 text to a text value.",
        _ => "Perform the named text encoding or digest operation."
    };

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stddef.h>
        #include <stdint.h>
        #include <string.h>
        static int rb_crypto_base64_encode(const unsigned char *input, size_t length, char *output, size_t capacity) {
            static const char alphabet[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
            if ((!input && length) || !output || length > (SIZE_MAX - 2u) / 3u) return 0;
            size_t needed = ((length + 2u) / 3u) * 4u + 1u; if (capacity < needed) return 0;
            size_t i = 0, o = 0;
            while (i + 3u <= length) { uint32_t value = ((uint32_t)input[i] << 16) | ((uint32_t)input[i + 1u] << 8) | input[i + 2u]; i += 3u;
                output[o++] = alphabet[(value >> 18) & 63u]; output[o++] = alphabet[(value >> 12) & 63u]; output[o++] = alphabet[(value >> 6) & 63u]; output[o++] = alphabet[value & 63u]; }
            if (i < length) { uint32_t value = (uint32_t)input[i] << 16; output[o++] = alphabet[(value >> 18) & 63u];
                if (i + 1u < length) { value |= (uint32_t)input[i + 1u] << 8; output[o++] = alphabet[(value >> 12) & 63u]; output[o++] = alphabet[(value >> 6) & 63u]; output[o++] = '='; }
                else { output[o++] = alphabet[(value >> 12) & 63u]; output[o++] = '='; output[o++] = '='; } }
            output[o] = 0; return 1;
        }
        static int rb_crypto_base64_value(unsigned char value) {
            if (value >= 'A' && value <= 'Z') return (int)(value - 'A');
            if (value >= 'a' && value <= 'z') return (int)(value - 'a') + 26;
            if (value >= '0' && value <= '9') return (int)(value - '0') + 52;
            if (value == '+') return 62; if (value == '/') return 63; return -1;
        }
        static int rb_crypto_base64_decode(const char *input, unsigned char *output, size_t capacity, size_t *written) {
            if (!input || (!output && capacity) || !written) return 0;
            size_t length = strlen(input); if (length % 4u != 0u || length / 4u > SIZE_MAX / 3u) return 0;
            size_t padding = length && input[length - 1u] == '=' ? 1u : 0u; if (length > 1u && input[length - 2u] == '=') ++padding;
            size_t needed = (length / 4u) * 3u - padding; if (capacity < needed) return 0;
            size_t o = 0;
            for (size_t i = 0; i < length; i += 4u) {
                int a = rb_crypto_base64_value((unsigned char)input[i]); int b = rb_crypto_base64_value((unsigned char)input[i + 1u]);
                int c = input[i + 2u] == '=' ? 0 : rb_crypto_base64_value((unsigned char)input[i + 2u]);
                int d = input[i + 3u] == '=' ? 0 : rb_crypto_base64_value((unsigned char)input[i + 3u]);
                int last = i + 4u == length;
                if (a < 0 || b < 0 || c < 0 || d < 0 || (!last && (input[i + 2u] == '=' || input[i + 3u] == '=')) ||
                    (input[i + 2u] == '=' && input[i + 3u] != '=') || (input[i + 2u] == '=' && (b & 15) != 0) ||
                    (input[i + 3u] == '=' && input[i + 2u] != '=' && (c & 3) != 0)) return 0;
                uint32_t value = ((uint32_t)a << 18) | ((uint32_t)b << 12) | ((uint32_t)c << 6) | (uint32_t)d;
                if (o < needed) output[o++] = (unsigned char)(value >> 16);
                if (o < needed) output[o++] = (unsigned char)(value >> 8);
                if (o < needed) output[o++] = (unsigned char)value;
            }
            *written = o; return 1;
        }
        static int rb_crypto_hex_encode(const unsigned char *input, size_t length, char *output, size_t capacity) {
            static const char digits[] = "0123456789abcdef";
            if ((!input && length) || !output || length > (SIZE_MAX - 1u) / 2u || capacity < length * 2u + 1u) return 0;
            for (size_t i = 0; i < length; ++i) { output[i * 2u] = digits[input[i] >> 4]; output[i * 2u + 1u] = digits[input[i] & 15u]; }
            output[length * 2u] = 0; return 1;
        }
        static int rb_crypto_hex_value(unsigned char value) {
            if (value >= '0' && value <= '9') return (int)(value - '0');
            if (value >= 'a' && value <= 'f') return (int)(value - 'a') + 10;
            if (value >= 'A' && value <= 'F') return (int)(value - 'A') + 10;
            return -1;
        }
        static int rb_crypto_hex_decode(const char *input, unsigned char *output, size_t capacity, size_t *written) {
            if (!input || !written) return 0; size_t length = strlen(input); if ((length & 1u) || length / 2u > capacity || (!output && length)) return 0;
            for (size_t i = 0; i < length; i += 2u) { int high = rb_crypto_hex_value((unsigned char)input[i]); int low = rb_crypto_hex_value((unsigned char)input[i + 1u]); if (high < 0 || low < 0) return 0; output[i / 2u] = (unsigned char)((high << 4) | low); }
            *written = length / 2u; return 1;
        }
        static uint32_t rb_crypto_rotate_right32(uint32_t value, unsigned amount) { return (value >> amount) | (value << (32u - amount)); }
        static void rb_crypto_sha256_block(uint32_t state[8], const unsigned char block[64]) {
            static const uint32_t constants[64] = {
                0x428a2f98u,0x71374491u,0xb5c0fbcfu,0xe9b5dba5u,0x3956c25bu,0x59f111f1u,0x923f82a4u,0xab1c5ed5u,
                0xd807aa98u,0x12835b01u,0x243185beu,0x550c7dc3u,0x72be5d74u,0x80deb1feu,0x9bdc06a7u,0xc19bf174u,
                0xe49b69c1u,0xefbe4786u,0x0fc19dc6u,0x240ca1ccu,0x2de92c6fu,0x4a7484aau,0x5cb0a9dcu,0x76f988dau,
                0x983e5152u,0xa831c66du,0xb00327c8u,0xbf597fc7u,0xc6e00bf3u,0xd5a79147u,0x06ca6351u,0x14292967u,
                0x27b70a85u,0x2e1b2138u,0x4d2c6dfcu,0x53380d13u,0x650a7354u,0x766a0abbu,0x81c2c92eu,0x92722c85u,
                0xa2bfe8a1u,0xa81a664bu,0xc24b8b70u,0xc76c51a3u,0xd192e819u,0xd6990624u,0xf40e3585u,0x106aa070u,
                0x19a4c116u,0x1e376c08u,0x2748774cu,0x34b0bcb5u,0x391c0cb3u,0x4ed8aa4au,0x5b9cca4fu,0x682e6ff3u,
                0x748f82eeu,0x78a5636fu,0x84c87814u,0x8cc70208u,0x90befffau,0xa4506cebu,0xbef9a3f7u,0xc67178f2u };
            uint32_t words[64]; for (unsigned i = 0; i < 16u; ++i) words[i] = ((uint32_t)block[i * 4u] << 24) | ((uint32_t)block[i * 4u + 1u] << 16) | ((uint32_t)block[i * 4u + 2u] << 8) | block[i * 4u + 3u];
            for (unsigned i = 16; i < 64u; ++i) { uint32_t x = words[i - 15u], y = words[i - 2u]; uint32_t s0 = rb_crypto_rotate_right32(x, 7u) ^ rb_crypto_rotate_right32(x, 18u) ^ (x >> 3); uint32_t s1 = rb_crypto_rotate_right32(y, 17u) ^ rb_crypto_rotate_right32(y, 19u) ^ (y >> 10); words[i] = words[i - 16u] + s0 + words[i - 7u] + s1; }
            uint32_t a=state[0],b=state[1],c=state[2],d=state[3],e=state[4],f=state[5],g=state[6],h=state[7];
            for (unsigned i = 0; i < 64u; ++i) { uint32_t s1=rb_crypto_rotate_right32(e,6u)^rb_crypto_rotate_right32(e,11u)^rb_crypto_rotate_right32(e,25u); uint32_t choice=(e&f)^(~e&g); uint32_t t1=h+s1+choice+constants[i]+words[i]; uint32_t s0=rb_crypto_rotate_right32(a,2u)^rb_crypto_rotate_right32(a,13u)^rb_crypto_rotate_right32(a,22u); uint32_t majority=(a&b)^(a&c)^(b&c); uint32_t t2=s0+majority; h=g;g=f;f=e;e=d+t1;d=c;c=b;b=a;a=t1+t2; }
            state[0]+=a;state[1]+=b;state[2]+=c;state[3]+=d;state[4]+=e;state[5]+=f;state[6]+=g;state[7]+=h;
        }
        static int rb_crypto_sha256(const unsigned char *input, size_t length, char *output, size_t capacity) {
            if ((!input && length) || !output || capacity < 65u || length > UINT64_MAX / 8u) return 0;
            uint32_t state[8]={0x6a09e667u,0xbb67ae85u,0x3c6ef372u,0xa54ff53au,0x510e527fu,0x9b05688cu,0x1f83d9abu,0x5be0cd19u};
            size_t full=length/64u; for (size_t i=0;i<full;++i) rb_crypto_sha256_block(state,input+i*64u);
            unsigned char tail[128]={0}; size_t remainder=length%64u; if (remainder) memcpy(tail,input+full*64u,remainder); tail[remainder]=0x80u; size_t padded=remainder<56u?64u:128u; uint64_t bits=(uint64_t)length*8u;
            for (unsigned i=0;i<8u;++i) tail[padded-1u-i]=(unsigned char)(bits>>(i*8u)); rb_crypto_sha256_block(state,tail); if (padded==128u) rb_crypto_sha256_block(state,tail+64u);
            unsigned char digest[32]; for (unsigned i=0;i<8u;++i) for (unsigned j=0;j<4u;++j) digest[i*4u+j]=(unsigned char)(state[i]>>(24u-j*8u));
            return rb_crypto_hex_encode(digest,sizeof digest,output,capacity);
        }
        static int rb_crypto_sha224(const unsigned char *input, size_t length, char *output, size_t capacity) {
            if ((!input && length) || !output || capacity < 57u || length > UINT64_MAX / 8u) return 0;
            uint32_t state[8]={0xc1059ed8u,0x367cd507u,0x3070dd17u,0xf70e5939u,0xffc00b31u,0x68581511u,0x64f98fa7u,0xbefa4fa4u};
            size_t full=length/64u; for (size_t i=0;i<full;++i) rb_crypto_sha256_block(state,input+i*64u);
            unsigned char tail[128]={0}; size_t remainder=length%64u; if (remainder) memcpy(tail,input+full*64u,remainder); tail[remainder]=0x80u; size_t padded=remainder<56u?64u:128u; uint64_t bits=(uint64_t)length*8u;
            for (unsigned i=0;i<8u;++i) tail[padded-1u-i]=(unsigned char)(bits>>(i*8u)); rb_crypto_sha256_block(state,tail); if (padded==128u) rb_crypto_sha256_block(state,tail+64u);
            unsigned char digest[28]; for (unsigned i=0;i<7u;++i) for (unsigned j=0;j<4u;++j) digest[i*4u+j]=(unsigned char)(state[i]>>(24u-j*8u));
            return rb_crypto_hex_encode(digest,sizeof digest,output,capacity);
        }
        static uint32_t rb_crypto_rotate_left32(uint32_t value, unsigned amount) { return (value << amount) | (value >> (32u - amount)); }
        static void rb_crypto_sha1_block(uint32_t state[5], const unsigned char block[64]) {
            uint32_t words[80]; for(unsigned i=0;i<16u;++i) words[i]=((uint32_t)block[i*4u]<<24)|((uint32_t)block[i*4u+1u]<<16)|((uint32_t)block[i*4u+2u]<<8)|block[i*4u+3u];
            for(unsigned i=16;i<80u;++i) words[i]=rb_crypto_rotate_left32(words[i-3u]^words[i-8u]^words[i-14u]^words[i-16u],1u);
            uint32_t a=state[0],b=state[1],c=state[2],d=state[3],e=state[4];
            for(unsigned i=0;i<80u;++i){uint32_t f,k;if(i<20u){f=(b&c)|(~b&d);k=0x5a827999u;}else if(i<40u){f=b^c^d;k=0x6ed9eba1u;}else if(i<60u){f=(b&c)|(b&d)|(c&d);k=0x8f1bbcdcu;}else{f=b^c^d;k=0xca62c1d6u;}uint32_t temp=rb_crypto_rotate_left32(a,5u)+f+e+k+words[i];e=d;d=c;c=rb_crypto_rotate_left32(b,30u);b=a;a=temp;}
            state[0]+=a;state[1]+=b;state[2]+=c;state[3]+=d;state[4]+=e;
        }
        static int rb_crypto_sha1(const unsigned char *input,size_t length,char *output,size_t capacity){
            if((!input&&length)||!output||capacity<41u||length>UINT64_MAX/8u)return 0;uint32_t state[5]={0x67452301u,0xefcdab89u,0x98badcfeu,0x10325476u,0xc3d2e1f0u};
            size_t full=length/64u;for(size_t i=0;i<full;++i)rb_crypto_sha1_block(state,input+i*64u);unsigned char tail[128]={0};size_t remainder=length%64u;if(remainder)memcpy(tail,input+full*64u,remainder);tail[remainder]=0x80u;size_t padded=remainder<56u?64u:128u;uint64_t bits=(uint64_t)length*8u;for(unsigned i=0;i<8u;++i)tail[padded-1u-i]=(unsigned char)(bits>>(i*8u));rb_crypto_sha1_block(state,tail);if(padded==128u)rb_crypto_sha1_block(state,tail+64u);
            unsigned char digest[20];for(unsigned i=0;i<5u;++i)for(unsigned j=0;j<4u;++j)digest[i*4u+j]=(unsigned char)(state[i]>>(24u-j*8u));return rb_crypto_hex_encode(digest,sizeof digest,output,capacity);
        }
        static uint64_t rb_crypto_rotate_right64(uint64_t value, unsigned amount) { return (value >> amount) | (value << (64u - amount)); }
        static void rb_crypto_sha512_block(uint64_t state[8], const unsigned char block[128]) {
            static const uint64_t constants[80] = {
                UINT64_C(0x428a2f98d728ae22),UINT64_C(0x7137449123ef65cd),UINT64_C(0xb5c0fbcfec4d3b2f),UINT64_C(0xe9b5dba58189dbbc),UINT64_C(0x3956c25bf348b538),UINT64_C(0x59f111f1b605d019),UINT64_C(0x923f82a4af194f9b),UINT64_C(0xab1c5ed5da6d8118),
                UINT64_C(0xd807aa98a3030242),UINT64_C(0x12835b0145706fbe),UINT64_C(0x243185be4ee4b28c),UINT64_C(0x550c7dc3d5ffb4e2),UINT64_C(0x72be5d74f27b896f),UINT64_C(0x80deb1fe3b1696b1),UINT64_C(0x9bdc06a725c71235),UINT64_C(0xc19bf174cf692694),
                UINT64_C(0xe49b69c19ef14ad2),UINT64_C(0xefbe4786384f25e3),UINT64_C(0x0fc19dc68b8cd5b5),UINT64_C(0x240ca1cc77ac9c65),UINT64_C(0x2de92c6f592b0275),UINT64_C(0x4a7484aa6ea6e483),UINT64_C(0x5cb0a9dcbd41fbd4),UINT64_C(0x76f988da831153b5),
                UINT64_C(0x983e5152ee66dfab),UINT64_C(0xa831c66d2db43210),UINT64_C(0xb00327c898fb213f),UINT64_C(0xbf597fc7beef0ee4),UINT64_C(0xc6e00bf33da88fc2),UINT64_C(0xd5a79147930aa725),UINT64_C(0x06ca6351e003826f),UINT64_C(0x142929670a0e6e70),
                UINT64_C(0x27b70a8546d22ffc),UINT64_C(0x2e1b21385c26c926),UINT64_C(0x4d2c6dfc5ac42aed),UINT64_C(0x53380d139d95b3df),UINT64_C(0x650a73548baf63de),UINT64_C(0x766a0abb3c77b2a8),UINT64_C(0x81c2c92e47edaee6),UINT64_C(0x92722c851482353b),
                UINT64_C(0xa2bfe8a14cf10364),UINT64_C(0xa81a664bbc423001),UINT64_C(0xc24b8b70d0f89791),UINT64_C(0xc76c51a30654be30),UINT64_C(0xd192e819d6ef5218),UINT64_C(0xd69906245565a910),UINT64_C(0xf40e35855771202a),UINT64_C(0x106aa07032bbd1b8),
                UINT64_C(0x19a4c116b8d2d0c8),UINT64_C(0x1e376c085141ab53),UINT64_C(0x2748774cdf8eeb99),UINT64_C(0x34b0bcb5e19b48a8),UINT64_C(0x391c0cb3c5c95a63),UINT64_C(0x4ed8aa4ae3418acb),UINT64_C(0x5b9cca4f7763e373),UINT64_C(0x682e6ff3d6b2b8a3),
                UINT64_C(0x748f82ee5defb2fc),UINT64_C(0x78a5636f43172f60),UINT64_C(0x84c87814a1f0ab72),UINT64_C(0x8cc702081a6439ec),UINT64_C(0x90befffa23631e28),UINT64_C(0xa4506cebde82bde9),UINT64_C(0xbef9a3f7b2c67915),UINT64_C(0xc67178f2e372532b),
                UINT64_C(0xca273eceea26619c),UINT64_C(0xd186b8c721c0c207),UINT64_C(0xeada7dd6cde0eb1e),UINT64_C(0xf57d4f7fee6ed178),UINT64_C(0x06f067aa72176fba),UINT64_C(0x0a637dc5a2c898a6),UINT64_C(0x113f9804bef90dae),UINT64_C(0x1b710b35131c471b),
                UINT64_C(0x28db77f523047d84),UINT64_C(0x32caab7b40c72493),UINT64_C(0x3c9ebe0a15c9bebc),UINT64_C(0x431d67c49c100d4c),UINT64_C(0x4cc5d4becb3e42b6),UINT64_C(0x597f299cfc657e2a),UINT64_C(0x5fcb6fab3ad6faec),UINT64_C(0x6c44198c4a475817)};
            uint64_t words[80];
            for (unsigned i = 0; i < 16u; ++i) { uint64_t value = 0; for (unsigned j = 0; j < 8u; ++j) value = (value << 8) | block[i * 8u + j]; words[i] = value; }
            for (unsigned i = 16u; i < 80u; ++i) { uint64_t x = words[i - 15u], y = words[i - 2u]; uint64_t s0 = rb_crypto_rotate_right64(x, 1u) ^ rb_crypto_rotate_right64(x, 8u) ^ (x >> 7); uint64_t s1 = rb_crypto_rotate_right64(y, 19u) ^ rb_crypto_rotate_right64(y, 61u) ^ (y >> 6); words[i] = words[i - 16u] + s0 + words[i - 7u] + s1; }
            uint64_t a=state[0],b=state[1],c=state[2],d=state[3],e=state[4],f=state[5],g=state[6],h=state[7];
            for (unsigned i = 0; i < 80u; ++i) { uint64_t s1=rb_crypto_rotate_right64(e,14u)^rb_crypto_rotate_right64(e,18u)^rb_crypto_rotate_right64(e,41u); uint64_t choice=(e&f)^(~e&g); uint64_t t1=h+s1+choice+constants[i]+words[i]; uint64_t s0=rb_crypto_rotate_right64(a,28u)^rb_crypto_rotate_right64(a,34u)^rb_crypto_rotate_right64(a,39u); uint64_t majority=(a&b)^(a&c)^(b&c); uint64_t t2=s0+majority; h=g;g=f;f=e;e=d+t1;d=c;c=b;b=a;a=t1+t2; }
            state[0]+=a;state[1]+=b;state[2]+=c;state[3]+=d;state[4]+=e;state[5]+=f;state[6]+=g;state[7]+=h;
        }
        static int rb_crypto_sha512_digest(const unsigned char *input, size_t length, char *output, size_t capacity, int sha384) {
            size_t digest_length = sha384 ? 48u : 64u;
            if ((!input && length) || !output || capacity < digest_length * 2u + 1u || length > UINT64_MAX / 8u) return 0;
            uint64_t state[8];
            if (sha384) { uint64_t initial[8]={UINT64_C(0xcbbb9d5dc1059ed8),UINT64_C(0x629a292a367cd507),UINT64_C(0x9159015a3070dd17),UINT64_C(0x152fecd8f70e5939),UINT64_C(0x67332667ffc00b31),UINT64_C(0x8eb44a8768581511),UINT64_C(0xdb0c2e0d64f98fa7),UINT64_C(0x47b5481dbefa4fa4)}; memcpy(state,initial,sizeof state); }
            else { uint64_t initial[8]={UINT64_C(0x6a09e667f3bcc908),UINT64_C(0xbb67ae8584caa73b),UINT64_C(0x3c6ef372fe94f82b),UINT64_C(0xa54ff53a5f1d36f1),UINT64_C(0x510e527fade682d1),UINT64_C(0x9b05688c2b3e6c1f),UINT64_C(0x1f83d9abfb41bd6b),UINT64_C(0x5be0cd19137e2179)}; memcpy(state,initial,sizeof state); }
            size_t full=length/128u; for(size_t i=0;i<full;++i) rb_crypto_sha512_block(state,input+i*128u);
            unsigned char tail[256]={0}; size_t remainder=length%128u; if(remainder) memcpy(tail,input+full*128u,remainder); tail[remainder]=0x80u; size_t padded=remainder<112u?128u:256u; uint64_t bits=(uint64_t)length*8u; for(unsigned i=0;i<8u;++i) tail[padded-1u-i]=(unsigned char)(bits>>(i*8u)); rb_crypto_sha512_block(state,tail); if(padded==256u) rb_crypto_sha512_block(state,tail+128u);
            unsigned char digest[64]; for(unsigned i=0;i<digest_length/8u;++i) for(unsigned j=0;j<8u;++j) digest[i*8u+j]=(unsigned char)(state[i]>>(56u-j*8u));
            return rb_crypto_hex_encode(digest,digest_length,output,capacity);
        }
        static int rb_crypto_sha384(const unsigned char *input,size_t length,char *output,size_t capacity){return rb_crypto_sha512_digest(input,length,output,capacity,1);}
        static int rb_crypto_sha512(const unsigned char *input,size_t length,char *output,size_t capacity){return rb_crypto_sha512_digest(input,length,output,capacity,0);}
        static uint32_t rb_crypto_crc32(const unsigned char *input,size_t length){if(!input&&length)return 0u;uint32_t crc=0xffffffffu;for(size_t i=0;i<length;++i){crc^=input[i];for(unsigned bit=0;bit<8u;++bit)crc=(crc>>1)^((0u-(crc&1u))&0xedb88320u);}return ~crc;}
        static const char *rb_crypto_base64_text(const char *input) { static char output[8192]; return input && rb_crypto_base64_encode((const unsigned char *)input, strlen(input), output, sizeof output) ? output : ""; }
        static const char *rb_crypto_base64_decode_text(const char *input) { static char output[4096]; size_t written = 0; if (!input || !rb_crypto_base64_decode(input, (unsigned char *)output, sizeof output - 1u, &written)) return ""; output[written] = 0; return output; }
        static const char *rb_crypto_hex_text(const char *input) { static char output[8192]; return input && rb_crypto_hex_encode((const unsigned char *)input, strlen(input), output, sizeof output) ? output : ""; }
        static const char *rb_crypto_hex_decode_text(const char *input) { static char output[4096]; size_t written = 0; if (!input || !rb_crypto_hex_decode(input, (unsigned char *)output, sizeof output - 1u, &written)) return ""; output[written] = 0; return output; }
        static const char *rb_crypto_sha1_text(const char *input) { static char output[41]; return input && rb_crypto_sha1((const unsigned char *)input, strlen(input), output, sizeof output) ? output : ""; }
        static const char *rb_crypto_sha224_text(const char *input) { static char output[57]; return input && rb_crypto_sha224((const unsigned char *)input, strlen(input), output, sizeof output) ? output : ""; }
        static const char *rb_crypto_sha256_text(const char *input) { static char output[65]; return input && rb_crypto_sha256((const unsigned char *)input, strlen(input), output, sizeof output) ? output : ""; }
        static const char *rb_crypto_sha384_text(const char *input) { static char output[97]; return input && rb_crypto_sha384((const unsigned char *)input, strlen(input), output, sizeof output) ? output : ""; }
        static const char *rb_crypto_sha512_text(const char *input) { static char output[129]; return input && rb_crypto_sha512((const unsigned char *)input, strlen(input), output, sizeof output) ? output : ""; }
        static uint32_t rb_crypto_crc32_text(const char *input) { return input ? rb_crypto_crc32((const unsigned char *)input, strlen(input)) : 0u; }
        static uint32_t rb_hash_crc32(const char *input) { return rb_crypto_crc32_text(input); }
        static uint64_t rb_hash_fnv1a64(const char *input) {
            uint64_t hash = UINT64_C(14695981039346656037);
            if (!input) return hash;
            for (const unsigned char *cursor = (const unsigned char *)input; *cursor; ++cursor) { hash ^= *cursor; hash *= UINT64_C(1099511628211); }
            return hash;
        }
        static const char *rb_hash_sha256_hex(const char *input) { return rb_crypto_sha256_text(input); }
        static const char *rb_base64_encode(const char *input) { return rb_crypto_base64_text(input); }
        static const char *rb_base64_decode(const char *input) { return rb_crypto_base64_decode_text(input); }
        """;
}
