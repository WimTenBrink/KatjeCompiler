```pascal
program StatisticsExample;
var data, i, roots: Integer;
begin
  data := StatDataCreate();
  StatDataAdd(data, 2.0);
  StatDataAdd(data, 4.0);
  StatDataAdd(data, 8.0);
  Writeln('Mean: ', StatMean(data):0:2);
  Writeln('Median: ', StatMedian(data):0:2);
  Writeln('Sample SD: ', StatStdDev(data, 1):0:2);
  roots := StatQuadratic(1.0, -3.0, 2.0);
  for i := 0 to roots - 1 do Writeln('Root: ', StatQuadraticRoot(i):0:2);
  StatDataDestroy(data);
end.
```
