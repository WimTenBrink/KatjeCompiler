```pascal
program ArgumentsExample;
begin
  writeln('Argument count: ', ParamCount());
  if ParamCount() > 0 then writeln('First argument: ', ParamStr(1));
end.
```
