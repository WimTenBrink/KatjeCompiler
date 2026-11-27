```pascal
program TcpServer;
var listener, eventCode: Integer;
procedure OnData;
begin
  Writeln('Client ', NetworkEventClient(), ': ', NetworkEventText());
end;
begin
  listener := NetListen(9000);
  if listener = 0 then Halt;
  NetworkEventWatch(listener);
  NetworkEventBind(NETWORK_EVENT_DATA, OnData);
  repeat
    eventCode := NetworkEventPoll(1000);
  until eventCode = NETWORK_EVENT_DISCONNECTED;
  NetClose(listener);
end.
```
