```pascal
program SerialExample;
var connection: Integer;
    replyText: String;
begin
  if SerialPortCount() = 0 then
    Writeln('No serial ports detected')
  else
  begin
    connection := SerialOpen(SerialPort(0), SERIAL_DEFAULT_BAUD);
    if connection = 0 then
      Writeln('Serial open error: ', SerialError())
    else
    begin
      SerialTimeout(connection, 1000);
      SerialWrite(connection, 'status?');
      replyText := SerialRead(connection, 256, 0);
      Writeln('Reply: ', replyText);
      SerialClose(connection);
    end;
  end;
end.
```