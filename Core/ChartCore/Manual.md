# ChartCore Manual

ChartCore builds charts on the indexed GraphicsCore framebuffer. It supports BASIC, C, and Pascal. SDL2 development headers/libraries and a display server are needed when running the generated program. ChartCore has no project dependency on GraphicsCore; generated C references the GraphicsCore drawing API, and the compiler composes both cores when available for the selected language.

## API

| C API | Behavior |
|---|---|
| `rb_chart_set_x_range(double minimum, double maximum, int ticks)` | Set the X range and number of intervals (1..50). Returns nonzero when valid. |
| `rb_chart_set_y_range(double minimum, double maximum, int ticks)` | Set the Y range and number of intervals (1..50). Returns nonzero when valid. |
| `rb_chart_set_type(const char *type)` | Choose `line`, `bar`, or `column`. |
| `rb_chart_add_series(const char *label, uint32_t colorIndex)` | Add a labeled series with a 0..255 GraphicsCore palette index; returns a zero-based series ID or -1. |
| `rb_chart_add_value(int series, double x, double y)` | Append an X/Y value; returns nonzero on success. Each series stores up to 512 points; at most 8 series are supported. |
| `rb_chart_set_legend(int enabled)` | Enable or disable the legend. |
| `rb_chart_draw(void)` | Initialize the graphics screen if it is not already open, then draw axes, tick marks/labels, data, and legend and present the window. |
| `rb_chart_save_png(const char *path)` | Save the current indexed framebuffer as an 8-bit palette PNG. Draw the chart first. |
| `rb_chart_reset(void)` | Clear series and restore the default ranges, tick counts, chart type, and legend. |

Axis ranges default to 0..10 with five intervals. Line charts connect points in insertion order. Bar charts draw horizontal bars to the X value at each Y position; column charts draw vertical bars to the Y value at each X position. Out-of-range points are omitted. Series colors use the active GraphicsCore palette. PNG files preserve the complete 8-bit palette framebuffer.

## BASIC example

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
