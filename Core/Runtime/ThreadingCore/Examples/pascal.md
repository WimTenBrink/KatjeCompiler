```pascal
program ThreadExample;
var worker: Integer;
procedure Calculate;
var localTotal, index: Integer;
begin
  localTotal := 0;
  for index := 1 to 1000 do localTotal := localTotal + index;
  ThreadPostEvent(1, localTotal);
end;
begin
  worker := ThreadStart(Calculate);
  if worker <> 0 then
  begin
    ThreadJoin(worker);
    if ThreadPollEvent() = 1 then Writeln('Total: ', ThreadEventValue());
  end;
end.
```
