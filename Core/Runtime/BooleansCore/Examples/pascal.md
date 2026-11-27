```pascal
program BooleanExample;
var value: Boolean;
begin
  if ParseBoolean('true', value) then writeln(BooleanToString(value));
end.
```
