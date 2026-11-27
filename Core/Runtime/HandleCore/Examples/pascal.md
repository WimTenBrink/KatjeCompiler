```pascal
program HandleDemo;
var
  Items, Ok: Integer;
begin
  Items := HandleCreate(HANDLE_STRING_INTEGER);
  Ok := HandleSetStringInteger(Items, 'apples', 12);
  if HandleHasStringKey(Items, 'apples') = 1 then
    writeln(HandleGetStringInteger(Items, 'apples'));
  Ok := HandleSetStringInteger(Items, 'apples', 15);
  writeln(HandleCount(Items));
  Ok := HandleDeleteStringKey(Items, 'apples');
  Ok := HandleDestroy(Items)
end.
```
