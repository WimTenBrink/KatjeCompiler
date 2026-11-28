```pascal
program IdentityExample;
var id: String;
begin
  id := UUID();
  if id = '' then begin Writeln('Secure random bytes are unavailable'); Halt(1); end;
  Writeln('New identifier: ', id);
  Writeln('Valid format: ', UUIDValid(id));
end.
```
