# Make a ZIP file and compress a file

```pascal
BEGIN
  WriteLn('Creating archive: ', ZipCreate('hello.zip'));
  WriteLn('Adding text: ', ZipAddText('welcome.txt', 'Hello from Pascal!'));
  WriteLn('Finishing archive: ', ZipClose());
  WriteLn('Compressed: ', DeflateCompressFile('notes.txt', 'notes.deflate'));
  WriteLn('Restored: ', DeflateDecompressFile('notes.deflate', 'notes-copy.txt'));
END.
```

Place `notes.txt` beside the program first. A true result means the operation succeeded.
