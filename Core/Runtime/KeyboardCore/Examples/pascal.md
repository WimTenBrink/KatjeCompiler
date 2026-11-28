```pascal
program KeyboardExample;
var character: String;
begin
  EventInit();
  Writeln('Type a character; close the window to quit.');
  character := KeyboardReadCharacter();
  if character <> '' then Writeln('You typed: ', character);
  EventShutdown();
end.
```
