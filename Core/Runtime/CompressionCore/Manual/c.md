# ZIP and DEFLATE for C

`rb_zip_create(path)` starts a new archive. Add a file from disk with `rb_zip_add_file(archiveName, sourcePath)` or add a UTF-8 text file with `rb_zip_add_text(archiveName, text)`, then call `rb_zip_close()` to write the directory and finish the archive. One archive can be open at a time; it supports up to 64 entries, 255-byte names, and 64 MiB per file. Duplicate names are rejected and ZIP64 archives are not supported.

`rb_deflate_compress_file(sourcePath, destinationPath)` writes a zlib-wrapped DEFLATE stream. `rb_deflate_decompress_file(sourcePath, destinationPath)` restores that stream and rejects output larger than 64 MiB. All operations return nonzero on success. Archive names and text are UTF-8. Programs using this core need Clang and the zlib development library at build time; the Visual Studio C compiler is not supported.


