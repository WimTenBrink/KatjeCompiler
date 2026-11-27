```pascal
program SerialListener;
var portHandle: Integer;
procedure OnSerialData;
begin
  Writeln(SerialEventText());
end;
begin
  portHandle := SerialOpen(SerialPort(0), SERIAL_FAST_BAUD);
  if portHandle = 0 then Halt;
  SerialEventBind(OnSerialData);
  SerialEventPoll(portHandle, 1000);
  SerialEventUnbind();
  SerialClose(portHandle);
end.
```
