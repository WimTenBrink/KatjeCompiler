# Make a ZIP file and compress a file

```basic
ARCHIVE = ZIPCREATE("hello.zip")
ADDED = ZIPADDTEXT("welcome.txt", "Hello from BASIC!")
FINISHED = ZIPCLOSE()
COMPRESSED = DEFLATECOMPRESSFILE("notes.txt", "notes.deflate")
RESTORED = DEFLATEDECOMPRESSFILE("notes.deflate", "notes-copy.txt")
PRINT "Archive opened: "; ARCHIVE
PRINT "Text added: "; ADDED
PRINT "Archive finished: "; FINISHED
PRINT "Compressed: "; COMPRESSED
PRINT "Restored: "; RESTORED
```

Place a file named `notes.txt` beside the program before running it. The ZIP archive contains `welcome.txt`; the separate DEFLATE example creates `notes.deflate` and a restored copy.
