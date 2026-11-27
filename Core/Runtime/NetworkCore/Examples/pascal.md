```pascal
program NetworkExample;
var connection: Integer;
    replyText: String;
begin
  { Replace the host and port with a reachable text service. }
  connection := NetOpen('127.0.0.1', 9000, NETWORK_TCP);
  if connection = 0 then
    Writeln('Connect error: ', NetError())
  else
  begin
    NetTimeout(connection, 2000);
    NetWrite(connection, 'hello from KatjeCompiler');
    replyText := NetRead(connection, 512);
    Writeln('Reply: ', replyText);
    NetClose(connection);
  end;
end.
```