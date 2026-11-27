# ChartCore runtime for C

Use GraphicsCore palette indices for series colors. `rb_chart_draw` initializes GraphicsCore if necessary and presents the chart; `rb_chart_save_png` writes the current framebuffer as an 8-bit indexed PNG.

```c
rb_chart_reset();
rb_chart_set_x_range(0, 4, 4);
rb_chart_set_y_range(0, 10, 5);
rb_chart_set_type("line");
int sales = rb_chart_add_series("Sales", 12);
rb_chart_add_value(sales, 0, 2);
rb_chart_add_value(sales, 1, 5);
rb_chart_add_value(sales, 2, 4);
rb_chart_add_value(sales, 3, 8);
rb_chart_draw();
rb_chart_save_png("chart.png");
```
