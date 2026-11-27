namespace RuntimeCore.Chart;

public sealed class ChartRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_chart_set_x_range", "rb_chart_set_y_range", "rb_chart_set_type", "rb_chart_add_series",
        "rb_chart_add_value", "rb_chart_set_legend", "rb_chart_draw", "rb_chart_save_png", "rb_chart_reset"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "chart", "Chart", "SDL graphics-backed line, bar, and column charts with axes, tick labels, legends, and indexed PNG export.", [], Functions,
        RequiresGraphics: true, SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", "Double", "String", "Integer",
        ["CHARTXRANGE", "CHARTYRANGE", "CHARTTYPE", "CHARTSERIES", "CHARTVALUE", "CHARTLEGEND", "CHARTDRAW", "CHARTSAVEPNG", "CHARTRESET"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "double", "const char *", "uint32_t", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", "Double", "const char *", "LongWord",
        ["ChartXRange", "ChartYRange", "ChartType", "ChartSeries", "ChartValue", "ChartLegend", "ChartDraw", "ChartSavePNG", "ChartReset"]);

    private static RuntimeLanguageBinding FeatureBinding(string languageId, string real, string text, string color, IReadOnlyList<string> names) =>
        new(languageId, [],
        [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("minimum", real), new("maximum", real), new("ticks", "Integer")], "Boolean", "Set an inclusive X-axis range and tick count; returns nonzero when valid.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("minimum", real), new("maximum", real), new("ticks", "Integer")], "Boolean", "Set an inclusive Y-axis range and tick count; returns nonzero when valid.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("type", text)], "Boolean", "Select line, bar, or column chart rendering.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("label", text), new("color", color)], "Integer", "Add a named series using a graphics palette index; returns its zero-based ID or -1.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [new("series", "Integer"), new("x", real), new("y", real)], "Boolean", "Append one X/Y value to a series.", Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [new("enabled", "Integer")], "Boolean", "Enable or disable the chart legend; returns nonzero on success.", Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [], "Boolean", "Initialize the graphics screen if needed and draw the chart.", Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [new("path", text)], "Boolean", "Save the current chart framebuffer as an 8-bit indexed PNG.", Functions[7]),
            new(RuntimeLanguageMemberKind.Function, names[8], [], "Boolean", "Remove all series and restore defaults; returns nonzero on success.", Functions[8])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <math.h>
        #include <stdio.h>
        #include <stdint.h>
        #include <string.h>
        #include <ctype.h>
        #define RB_CHART_MAX_SERIES 8
        #define RB_CHART_MAX_VALUES 512
        typedef struct { double x, y; } rb_chart_point;
        typedef struct { char label[64]; uint32_t color; int count; rb_chart_point points[RB_CHART_MAX_VALUES]; } rb_chart_series;
        static rb_chart_series rb_chart_series_data[RB_CHART_MAX_SERIES];
        static int rb_chart_series_count;
        static double rb_chart_x_min, rb_chart_x_max = 10.0, rb_chart_y_min, rb_chart_y_max = 10.0;
        static int rb_chart_x_ticks = 5, rb_chart_y_ticks = 5, rb_chart_legend = 1, rb_chart_kind;
        static int rb_chart_set_x_range(double minimum, double maximum, int ticks) {
            if (!isfinite(minimum) || !isfinite(maximum) || !isfinite(maximum - minimum) || maximum <= minimum || ticks < 1 || ticks > 50) return 0;
            rb_chart_x_min = minimum; rb_chart_x_max = maximum; rb_chart_x_ticks = ticks; return 1;
        }
        static int rb_chart_set_y_range(double minimum, double maximum, int ticks) {
            if (!isfinite(minimum) || !isfinite(maximum) || !isfinite(maximum - minimum) || maximum <= minimum || ticks < 1 || ticks > 50) return 0;
            rb_chart_y_min = minimum; rb_chart_y_max = maximum; rb_chart_y_ticks = ticks; return 1;
        }
        static int rb_chart_set_type(const char *type) {
            if (!type) return 0;
            char normalized[16]; size_t length = strlen(type);
            if (length >= sizeof normalized) return 0;
            for (size_t i = 0; i <= length; ++i) normalized[i] = (char)tolower((unsigned char)type[i]);
            if (strcmp(normalized, "line") == 0) rb_chart_kind = 0;
            else if (strcmp(normalized, "bar") == 0) rb_chart_kind = 1;
            else if (strcmp(normalized, "column") == 0) rb_chart_kind = 2;
            else return 0;
            return 1;
        }
        static int rb_chart_add_series(const char *label, uint32_t color) {
            if (rb_chart_series_count >= RB_CHART_MAX_SERIES || !label || color > 255u) return -1;
            rb_chart_series *series = &rb_chart_series_data[rb_chart_series_count];
            snprintf(series->label, sizeof series->label, "%s", label);
            series->color = color; series->count = 0; return rb_chart_series_count++;
        }
        static int rb_chart_add_value(int series_id, double x, double y) {
            if (series_id < 0 || series_id >= rb_chart_series_count || !isfinite(x) || !isfinite(y)) return 0;
            rb_chart_series *series = &rb_chart_series_data[series_id];
            if (series->count >= RB_CHART_MAX_VALUES) return 0;
            series->points[series->count++] = (rb_chart_point){x, y}; return 1;
        }
        static int rb_chart_set_legend(int enabled) { rb_chart_legend = enabled != 0; return 1; }
        static int rb_chart_reset(void) {
            memset(rb_chart_series_data, 0, sizeof rb_chart_series_data); rb_chart_series_count = 0;
            rb_chart_x_min = rb_chart_y_min = 0.0; rb_chart_x_max = rb_chart_y_max = 10.0;
            rb_chart_x_ticks = rb_chart_y_ticks = 5; rb_chart_legend = 1; rb_chart_kind = 0; return 1;
        }
        static const uint8_t rb_chart_font[37][5] = {
            {0x3E,0x51,0x49,0x45,0x3E},{0x00,0x42,0x7F,0x40,0x00},{0x42,0x61,0x51,0x49,0x46},{0x21,0x41,0x45,0x4B,0x31},{0x18,0x14,0x12,0x7F,0x10},
            {0x27,0x45,0x45,0x45,0x39},{0x3C,0x4A,0x49,0x49,0x30},{0x01,0x71,0x09,0x05,0x03},{0x36,0x49,0x49,0x49,0x36},{0x06,0x49,0x49,0x29,0x1E},
            {0x7E,0x11,0x11,0x11,0x7E},{0x7F,0x49,0x49,0x49,0x36},{0x3E,0x41,0x41,0x41,0x22},{0x7F,0x41,0x41,0x22,0x1C},{0x7F,0x49,0x49,0x49,0x41},
            {0x7F,0x09,0x09,0x09,0x01},{0x3E,0x41,0x49,0x49,0x7A},{0x7F,0x08,0x08,0x08,0x7F},{0x00,0x41,0x7F,0x41,0x00},{0x20,0x40,0x41,0x3F,0x01},
            {0x7F,0x08,0x14,0x22,0x41},{0x7F,0x40,0x40,0x40,0x40},{0x7F,0x02,0x0C,0x02,0x7F},{0x7F,0x04,0x08,0x10,0x7F},{0x3E,0x41,0x41,0x41,0x3E},
            {0x7F,0x09,0x09,0x09,0x06},{0x3E,0x41,0x51,0x21,0x5E},{0x7F,0x09,0x19,0x29,0x46},{0x46,0x49,0x49,0x49,0x31},{0x01,0x01,0x7F,0x01,0x01},
            {0x3F,0x40,0x40,0x40,0x3F},{0x1F,0x20,0x40,0x20,0x1F},{0x3F,0x40,0x38,0x40,0x3F},{0x63,0x14,0x08,0x14,0x63},{0x07,0x08,0x70,0x08,0x07},
            {0x61,0x51,0x49,0x45,0x43},{0x00,0x00,0x00,0x00,0x00}
        };
        static void rb_chart_text(int x, int y, const char *text, uint32_t color) {
            if (!text) return;
            for (; *text; ++text, x += 6) {
                unsigned char ch = (unsigned char)*text;
                int index = ch >= '0' && ch <= '9' ? ch - '0' : ch >= 'A' && ch <= 'Z' ? ch - 'A' + 10 : ch >= 'a' && ch <= 'z' ? ch - 'a' + 10 : 36;
                if (ch == ' ') continue;
                if (ch == '.') { rb_graphics_pixel(x + 2, y, color); continue; }
                if (ch == '-') { rb_graphics_line(x, y + 3, x + 4, y + 3, color); continue; }
                for (int column = 0; column < 5; ++column) for (int row = 0; row < 7; ++row)
                    if (rb_chart_font[index][column] & (1u << row)) rb_graphics_pixel(x + column, y + 6 - row, color);
            }
        }
        static int rb_chart_map_x(double value, int left, int width) { return left + (int)lround((value - rb_chart_x_min) * width / (rb_chart_x_max - rb_chart_x_min)); }
        static int rb_chart_map_y(double value, int bottom, int height) { return bottom + (int)lround((value - rb_chart_y_min) * height / (rb_chart_y_max - rb_chart_y_min)); }
        static int rb_chart_clamp_x(int x, int left, int right) { return x < left ? left : x > right ? right : x; }
        static int rb_chart_clamp_y(int y, int bottom, int top) { return y < bottom ? bottom : y > top ? top : y; }
        static void rb_chart_fill_rect(int left, int bottom, int right, int top, uint32_t color) {
            left = rb_chart_clamp_x(left, 0, rb_graphics_width() - 1); right = rb_chart_clamp_x(right, 0, rb_graphics_width() - 1);
            bottom = rb_chart_clamp_y(bottom, 0, rb_graphics_height() - 1); top = rb_chart_clamp_y(top, 0, rb_graphics_height() - 1);
            if (right < left) { int swap = left; left = right; right = swap; }
            if (top < bottom) { int swap = bottom; bottom = top; top = swap; }
            for (int y = bottom; y <= top; ++y) rb_graphics_line(left, y, right, y, color);
        }
        static int rb_chart_draw(void) {
            if (!rb_graphics_init()) return 0;
            int screen_width = rb_graphics_width(), screen_height = rb_graphics_height();
            int left = 58, right = screen_width - 16, bottom = 32, top = screen_height - (rb_chart_legend && rb_chart_series_count ? 50 : 24);
            if (right - left < 16 || top - bottom < 16) return 0;
            int origin_x = rb_graphics_origin_x(), origin_y = rb_graphics_origin_y();
            rb_graphics_set_origin(0, 0);
            rb_graphics_clear(15);
            int axis_x = rb_chart_x_min <= 0.0 && rb_chart_x_max >= 0.0 ? rb_chart_map_x(0.0, left, right - left) : left;
            int axis_y = rb_chart_y_min <= 0.0 && rb_chart_y_max >= 0.0 ? rb_chart_map_y(0.0, bottom, top - bottom) : bottom;
            axis_x = rb_chart_clamp_x(axis_x, left, right); axis_y = rb_chart_clamp_y(axis_y, bottom, top);
            rb_graphics_line(left, axis_y, right, axis_y, 0); rb_graphics_line(axis_x, bottom, axis_x, top, 0);
            for (int i = 0; i <= rb_chart_x_ticks; ++i) {
                double value = rb_chart_x_min + (rb_chart_x_max - rb_chart_x_min) * i / rb_chart_x_ticks;
                int x = left + (right - left) * i / rb_chart_x_ticks; char label[32]; snprintf(label, sizeof label, "%.5g", value);
                rb_graphics_line(x, axis_y - 3, x, axis_y + 3, 0); rb_chart_text(x - (int)strlen(label) * 3, bottom - 13, label, 0);
            }
            for (int i = 0; i <= rb_chart_y_ticks; ++i) {
                double value = rb_chart_y_min + (rb_chart_y_max - rb_chart_y_min) * i / rb_chart_y_ticks;
                int y = bottom + (top - bottom) * i / rb_chart_y_ticks; char label[32]; snprintf(label, sizeof label, "%.5g", value);
                rb_graphics_line(axis_x - 3, y, axis_x + 3, y, 0); rb_chart_text(left - (int)strlen(label) * 6 - 4, y - 3, label, 0);
            }
            for (int s = 0; s < rb_chart_series_count; ++s) {
                rb_chart_series *series = &rb_chart_series_data[s];
                int base_x = rb_chart_x_min <= 0.0 && rb_chart_x_max >= 0.0 ? rb_chart_map_x(0.0, left, right - left) : left;
                int base_y = rb_chart_y_min <= 0.0 && rb_chart_y_max >= 0.0 ? rb_chart_map_y(0.0, bottom, top - bottom) : bottom;
                for (int i = 0; i < series->count; ++i) {
                    rb_chart_point point = series->points[i];
                    if (point.x < rb_chart_x_min || point.x > rb_chart_x_max || point.y < rb_chart_y_min || point.y > rb_chart_y_max) continue;
                    int x = rb_chart_clamp_x(rb_chart_map_x(point.x, left, right - left), left, right);
                    int y = rb_chart_clamp_y(rb_chart_map_y(point.y, bottom, top - bottom), bottom, top);
                    if (rb_chart_kind == 0) {
                        if (i > 0) { rb_chart_point previous = series->points[i - 1]; if (previous.x >= rb_chart_x_min && previous.x <= rb_chart_x_max && previous.y >= rb_chart_y_min && previous.y <= rb_chart_y_max) rb_graphics_line(rb_chart_map_x(previous.x, left, right - left), rb_chart_map_y(previous.y, bottom, top - bottom), x, y, series->color); }
                        rb_chart_fill_rect(x - 2, y - 2, x + 2, y + 2, series->color);
                    } else if (rb_chart_kind == 1) rb_chart_fill_rect(base_x, y - 4, x, y + 4, series->color);
                    else rb_chart_fill_rect(x - 4, base_y, x + 4, y, series->color);
                }
            }
            if (rb_chart_legend) {
                int x = left, y = screen_height - 18;
                for (int s = 0; s < rb_chart_series_count; ++s) {
                    rb_chart_series *series = &rb_chart_series_data[s]; rb_graphics_line(x, y + 3, x + 12, y + 3, series->color);
                    rb_chart_text(x + 16, y, series->label, 0); x += 24 + (int)strlen(series->label) * 6;
                    if (x > right - 30) break;
                }
            }
            rb_graphics_set_origin(origin_x, origin_y);
            rb_graphics_present(); return 1;
        }
        static int rb_chart_save_png(const char *path) { return rb_graphics_save_png(path); }
        """;
}
