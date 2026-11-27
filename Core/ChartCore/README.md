# ChartCore

ChartCore provides simple line, horizontal-bar, and column charts with configurable axis ranges and ticks, palette-index series colors, optional legends, and 8-bit indexed PNG output. It renders through the generated C functions supplied by GraphicsCore. ChartCore references only the platform-neutral RuntimeCore contract; it does not declare a dependency on GraphicsCore.

The language API is available to BASIC, C, and Pascal. Call `ChartDraw`/`rb_chart_draw` to initialize GraphicsCore if needed and render the configured chart. See [Manual.md](Manual.md) for examples and limits.
