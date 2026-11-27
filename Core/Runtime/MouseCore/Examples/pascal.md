```pascal
program MouseExample;
procedure OnMove;
begin
  Writeln(MouseX(), ',', MouseY());
end;
procedure OnQuit;
begin
  Writeln('Window close requested');
end;
begin
  EventInit();
  EventBind(EVENT_MOUSE_MOVED, OnMove);
  EventBind(EVENT_SYSTEM_QUIT, OnQuit);
  EventBind(EVENT_SYSTEM_WINDOW_CLOSE, OnQuit);
  while EventQuitRequested() = 0 do begin
    EventWait();
  end;
  EventShutdown();
end.
```
