# ZIP and DEFLATE for Pascal

`ZipCreate(path)` starts a new archive. Add a file from disk with `ZipAddFile(archiveName, sourcePath)` or add a UTF-8 text file with `ZipAddText(archiveName, text)`, then call `ZipClose()` to write the directory and finish the archive. One archive can be open at a time; it supports up to 64 entries, 255-byte names, and 64 MiB per file. Duplicate names are rejected and ZIP64 archives are not supported.

`DeflateCompressFile(sourcePath, destinationPath)` writes a zlib-wrapped DEFLATE stream. `DeflateDecompressFile(sourcePath, destinationPath)` restores that stream and rejects output larger than 64 MiB. All operations return true on success. Archive names and text are UTF-8. Programs using this core need Clang and the zlib development library at build time; the Visual Studio C compiler is not supported.


