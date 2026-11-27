# ChartCore runtime for Pascal

Pascal calls map to ChartCore generated-C functions. Chart types are the strings `'line'`, `'bar'`, and `'column'`; series colors are GraphicsCore palette indices.

```pascal
var
  Sales: Integer;
begin
  ChartReset();
  ChartXRange(0, 4, 4);
  ChartYRange(0, 10, 5);
  ChartType('line');
  Sales := ChartSeries('Sales', 12);
  ChartValue(Sales, 0, 2);
  ChartValue(Sales, 1, 5);
  ChartValue(Sales, 2, 4);
  ChartValue(Sales, 3, 8);
  ChartDraw();
  ChartSavePNG('chart.png');
end.
```
