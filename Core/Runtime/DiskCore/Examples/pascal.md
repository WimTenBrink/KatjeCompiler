```pascal
program DiskExample;
var searchHandle: Integer;
begin
  searchHandle := DiskFindFirst(DiskRoot(0), '*.*', DISK_ATTRIBUTE_DIRECTORY);
  if searchHandle <> 0 then
  begin
    repeat
      Writeln(DiskFindName(searchHandle), ' attributes=', DiskFindAttributes(searchHandle),
        ' size=', DiskFindSize(searchHandle):0:0);
    until not DiskFindNext(searchHandle);
    DiskFindClose(searchHandle);
  end;
end.
```