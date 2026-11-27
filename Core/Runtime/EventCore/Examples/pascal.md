```pascal
program EventExample;
procedure OnKey;
begin
  Writeln(EventCurrentKey());
end;
procedure OnQuit;
begin
  Writeln('Window close requested');
end;
begin
  EventInit();
  EventBind(EVENT_KEY_PRESSED, OnKey);
  EventBind(EVENT_SYSTEM_QUIT, OnQuit);
  EventBind(EVENT_SYSTEM_WINDOW_CLOSE, OnQuit);
  while EventQuitRequested() = 0 do begin
    EventWait();
  end;
  EventShutdown();
end.
```
