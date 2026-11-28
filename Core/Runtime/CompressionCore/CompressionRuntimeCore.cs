namespace RuntimeCore.Compression;

public sealed class CompressionRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_zip_create", "rb_zip_add_file", "rb_zip_add_text", "rb_zip_close",
        "rb_deflate_compress_file", "rb_deflate_decompress_file"];
    private static readonly string[] BasicNames = ["ZIPCREATE", "ZIPADDFILE", "ZIPADDTEXT", "ZIPCLOSE", "DEFLATECOMPRESSFILE", "DEFLATEDECOMPRESSFILE"];
    private static readonly string[] PascalNames = ["ZipCreate", "ZipAddFile", "ZipAddText", "ZipClose", "DeflateCompressFile", "DeflateDecompressFile"];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = () => DefineBinding("basic", BasicNames, "String", "Integer", "Boolean"),
            ["c"] = () => DefineBinding("c", Functions, "const char *", "int", "int"),
            ["pascal"] = () => DefineBinding("pascal", PascalNames, "String", "Integer", "Boolean")
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "compression", "ZIP and DEFLATE", "Create ZIP archives and compress or decompress files with the DEFLATE format.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBinding(string languageId, IReadOnlyList<string> names, string text, string integer, string boolean)
    {
        RuntimeLanguageMember Member(int index, IReadOnlyList<RuntimeLanguageParameter> parameters, string result, string description) =>
            new(RuntimeLanguageMemberKind.Function, names[index], parameters, result, description, Functions[index]);
        RuntimeLanguageParameter Path(string name) => new(name, text);
        return new RuntimeLanguageBinding(languageId, [], [
            Member(0, [Path("archivePath")], boolean, "Start a new ZIP archive. Only one archive can be open at a time."),
            Member(1, [Path("archiveName"), Path("sourcePath")], boolean, "Compress a file into the open archive under the supplied archive name."),
            Member(2, [Path("archiveName"), Path("text")], boolean, "Compress a text value into the open archive as a UTF-8 file."),
            Member(3, [], boolean, "Write the ZIP directory and close the active archive."),
            Member(4, [Path("sourcePath"), Path("destinationPath")], boolean, "Compress one file into a zlib-wrapped DEFLATE stream."),
            Member(5, [Path("sourcePath"), Path("destinationPath")], boolean, "Decompress a zlib-wrapped DEFLATE file. Output is limited to 64 MiB.")
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stdio.h>
        #include <stdlib.h>
        #include <stdint.h>
        #include <limits.h>
        #include <string.h>
        #include <zlib.h>
        #define RB_ZIP_ENTRY_LIMIT 64
        #define RB_ZIP_NAME_LIMIT 255
        #define RB_ZIP_FILE_LIMIT (64u * 1024u * 1024u)
        typedef struct { char name[RB_ZIP_NAME_LIMIT + 1]; uint32_t crc; uint32_t compressed; uint32_t original; uint32_t offset; } rb_zip_entry;
        static FILE *rb_zip_file;
        static int rb_zip_failed;
        static unsigned rb_zip_count;
        static rb_zip_entry rb_zip_entries[RB_ZIP_ENTRY_LIMIT];
        static int rb_zip_u16(FILE *file, uint16_t value) { unsigned char bytes[2] = {(unsigned char)value, (unsigned char)(value >> 8)}; return fwrite(bytes, 1, 2, file) == 2; }
        static int rb_zip_u32(FILE *file, uint32_t value) { unsigned char bytes[4] = {(unsigned char)value, (unsigned char)(value >> 8), (unsigned char)(value >> 16), (unsigned char)(value >> 24)}; return fwrite(bytes, 1, 4, file) == 4; }
        static int rb_zip_create(const char *path) {
            if (rb_zip_file || !path || !*path) return 0;
            rb_zip_file = fopen(path, "wb"); if (!rb_zip_file) return 0;
            rb_zip_failed = 0; rb_zip_count = 0; return 1;
        }
        static int rb_zip_add_bytes(const char *archive_name, const unsigned char *input, size_t length) {
            if (!rb_zip_file || rb_zip_failed || !archive_name || !*archive_name || strlen(archive_name) > RB_ZIP_NAME_LIMIT ||
                (!input && length) || length > RB_ZIP_FILE_LIMIT || length > UINT_MAX || rb_zip_count >= RB_ZIP_ENTRY_LIMIT) return 0;
            for (unsigned i = 0; i < rb_zip_count; ++i) if (strcmp(rb_zip_entries[i].name, archive_name) == 0) return 0;
            uLong bound = compressBound((uLong)length);
            if (bound > UINT_MAX) return 0;
            unsigned char *compressed = (unsigned char *)malloc((size_t)bound ? (size_t)bound : 1u);
            if (!compressed) return 0;
            z_stream stream; memset(&stream, 0, sizeof stream);
            int status = deflateInit2(&stream, Z_DEFAULT_COMPRESSION, Z_DEFLATED, -MAX_WBITS, 8, Z_DEFAULT_STRATEGY);
            if (status != Z_OK) { free(compressed); return 0; }
            stream.next_in = (Bytef *)input; stream.avail_in = (uInt)length;
            stream.next_out = compressed; stream.avail_out = (uInt)bound;
            status = deflate(&stream, Z_FINISH);
            if (status != Z_STREAM_END) { deflateEnd(&stream); free(compressed); return 0; }
            uLong compressed_size = stream.total_out; deflateEnd(&stream);
            long offset = ftell(rb_zip_file);
            if (offset < 0 || (unsigned long)offset > UINT32_MAX || compressed_size > UINT32_MAX) { free(compressed); return 0; }
            rb_zip_entry *entry = &rb_zip_entries[rb_zip_count];
            size_t name_length = strlen(archive_name);
            entry->crc = (uint32_t)crc32(0L, input, (uInt)length);
            entry->compressed = (uint32_t)compressed_size; entry->original = (uint32_t)length; entry->offset = (uint32_t)offset;
            memcpy(entry->name, archive_name, name_length + 1u);
            int ok = rb_zip_u32(rb_zip_file, 0x04034b50u) && rb_zip_u16(rb_zip_file, 20) && rb_zip_u16(rb_zip_file, 0x0800) &&
                rb_zip_u16(rb_zip_file, 8) && rb_zip_u16(rb_zip_file, 0) && rb_zip_u16(rb_zip_file, 0) && rb_zip_u32(rb_zip_file, entry->crc) &&
                rb_zip_u32(rb_zip_file, entry->compressed) && rb_zip_u32(rb_zip_file, entry->original) && rb_zip_u16(rb_zip_file, (uint16_t)name_length) &&
                rb_zip_u16(rb_zip_file, 0) && fwrite(archive_name, 1, name_length, rb_zip_file) == name_length &&
                fwrite(compressed, 1, (size_t)compressed_size, rb_zip_file) == compressed_size;
            free(compressed);
            if (!ok) { rb_zip_failed = 1; return 0; }
            ++rb_zip_count; return 1;
        }
        static int rb_zip_add_file(const char *archive_name, const char *path) {
            if (!path || !*path) return 0;
            FILE *input = fopen(path, "rb"); if (!input) return 0;
            if (fseek(input, 0, SEEK_END) != 0) { fclose(input); return 0; }
            long size = ftell(input);
            if (size < 0 || (unsigned long)size > RB_ZIP_FILE_LIMIT || fseek(input, 0, SEEK_SET) != 0) { fclose(input); return 0; }
            size_t length = (size_t)size;
            unsigned char *bytes = (unsigned char *)malloc(length ? length : 1u);
            if (!bytes) { fclose(input); return 0; }
            int read_ok = fread(bytes, 1, length, input) == length;
            int close_ok = fclose(input) == 0;
            int ok = read_ok && close_ok && rb_zip_add_bytes(archive_name, bytes, length);
            free(bytes); return ok;
        }
        static int rb_zip_add_text(const char *archive_name, const char *text) {
            return text && rb_zip_add_bytes(archive_name, (const unsigned char *)text, strlen(text));
        }
        static int rb_zip_close(void) {
            if (!rb_zip_file) return 0;
            int ok = !rb_zip_failed;
            long central_offset = ftell(rb_zip_file);
            if (central_offset < 0 || (unsigned long)central_offset > UINT32_MAX) ok = 0;
            for (unsigned i = 0; ok && i < rb_zip_count; ++i) {
                rb_zip_entry *entry = &rb_zip_entries[i]; uint16_t name_length = (uint16_t)strlen(entry->name);
                ok = rb_zip_u32(rb_zip_file, 0x02014b50u) && rb_zip_u16(rb_zip_file, 20) && rb_zip_u16(rb_zip_file, 20) && rb_zip_u16(rb_zip_file, 0x0800) &&
                    rb_zip_u16(rb_zip_file, 8) && rb_zip_u16(rb_zip_file, 0) && rb_zip_u16(rb_zip_file, 0) && rb_zip_u32(rb_zip_file, entry->crc) &&
                    rb_zip_u32(rb_zip_file, entry->compressed) && rb_zip_u32(rb_zip_file, entry->original) && rb_zip_u16(rb_zip_file, name_length) &&
                    rb_zip_u16(rb_zip_file, 0) && rb_zip_u16(rb_zip_file, 0) && rb_zip_u16(rb_zip_file, 0) && rb_zip_u16(rb_zip_file, 0) &&
                    rb_zip_u32(rb_zip_file, 0) && rb_zip_u32(rb_zip_file, entry->offset) && fwrite(entry->name, 1, name_length, rb_zip_file) == name_length;
            }
            long central_end = ftell(rb_zip_file);
            if (central_end < 0 || (unsigned long)central_end > UINT32_MAX || central_offset < 0) ok = 0;
            if (ok) {
                uint32_t central_size = (uint32_t)(central_end - central_offset);
                ok = rb_zip_u32(rb_zip_file, 0x06054b50u) && rb_zip_u16(rb_zip_file, 0) && rb_zip_u16(rb_zip_file, 0) &&
                    rb_zip_u16(rb_zip_file, (uint16_t)rb_zip_count) && rb_zip_u16(rb_zip_file, (uint16_t)rb_zip_count) &&
                    rb_zip_u32(rb_zip_file, central_size) && rb_zip_u32(rb_zip_file, (uint32_t)central_offset) && rb_zip_u16(rb_zip_file, 0);
            }
            if (fclose(rb_zip_file) != 0) ok = 0;
            rb_zip_file = NULL; rb_zip_count = 0; rb_zip_failed = 0; return ok;
        }
        static int rb_deflate_file(const char *source_path, const char *destination_path, int decompress) {
            if (!source_path || !*source_path || !destination_path || !*destination_path) return 0;
            FILE *source = fopen(source_path, "rb"); if (!source) return 0;
            if (fseek(source, 0, SEEK_END) != 0) { fclose(source); return 0; }
            long size = ftell(source);
            if (size < 0 || (unsigned long)size > RB_ZIP_FILE_LIMIT || fseek(source, 0, SEEK_SET) != 0) { fclose(source); return 0; }
            size_t input_size = (size_t)size;
            unsigned char *input = (unsigned char *)malloc(input_size ? input_size : 1u);
            if (!input) { fclose(source); return 0; }
            int read_ok = fread(input, 1, input_size, source) == input_size;
            int close_ok = fclose(source) == 0;
            if (!read_ok || !close_ok) { free(input); return 0; }
            size_t output_capacity = decompress ? RB_ZIP_FILE_LIMIT : (size_t)compressBound((uLong)input_size);
            unsigned char *output = (unsigned char *)malloc(output_capacity ? output_capacity : 1u);
            if (!output) { free(input); return 0; }
            uLongf output_size = (uLongf)output_capacity;
            int status = decompress ? uncompress(output, &output_size, input, (uLong)input_size)
                : compress2(output, &output_size, input, (uLong)input_size, Z_DEFAULT_COMPRESSION);
            free(input);
            if (status != Z_OK) { free(output); return 0; }
            FILE *destination = fopen(destination_path, "wb");
            if (!destination) { free(output); return 0; }
            int ok = fwrite(output, 1, (size_t)output_size, destination) == output_size;
            if (fclose(destination) != 0) ok = 0;
            free(output); return ok;
        }
        static int rb_deflate_compress_file(const char *source, const char *destination) { return rb_deflate_file(source, destination, 0); }
        static int rb_deflate_decompress_file(const char *source, const char *destination) { return rb_deflate_file(source, destination, 1); }
        """;
}
