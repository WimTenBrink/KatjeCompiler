```basic
OK = ChartReset()
OK = ChartXRange(0, 4, 4)
OK = ChartYRange(0, 10, 5)
OK = ChartType("line")
S = ChartSeries("Sales", 12)
OK = ChartValue(S, 0, 2)
OK = ChartValue(S, 1, 5)
OK = ChartValue(S, 2, 4)
OK = ChartValue(S, 3, 8)
OK = ChartDraw()
OK = ChartSavePNG("chart.png")
```