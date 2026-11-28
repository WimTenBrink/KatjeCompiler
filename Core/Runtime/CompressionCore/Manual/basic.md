# ZIP and DEFLATE for BASIC

`ZIPCREATE(path)` starts a new archive. Add a file from disk with `ZIPADDFILE(archiveName, sourcePath)` or add a UTF-8 text file with `ZIPADDTEXT(archiveName, text)`, then call `ZIPCLOSE()` to write the directory and finish the archive. One archive can be open at a time; it supports up to 64 entries, 255-byte names, and 64 MiB per file. Duplicate names are rejected and ZIP64 archives are not supported.

`DEFLATECOMPRESSFILE(sourcePath, destinationPath)` writes a zlib-wrapped DEFLATE stream. `DEFLATEDECOMPRESSFILE(sourcePath, destinationPath)` restores that stream and rejects output larger than 64 MiB. All operations return nonzero on success. Archive names and text are UTF-8. The runtime requires Clang and the zlib development library; the Visual Studio C compiler is not supported for these functions.


