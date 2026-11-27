```pascal
program KeyboardExample;
var keyCode: Integer;
begin
  EventInit();
  Writeln('Press a key; close the window to quit.');
  keyCode := KeyboardWaitKey();
  Writeln(keyCode);
  EventShutdown();
end.
```
