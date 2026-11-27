namespace RuntimeCore.Graphics;

public sealed class GraphicsRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings
        };

    private static readonly string[] Functions = ["rb_graphics_mode", "rb_graphics_init", "rb_graphics_clear", "rb_graphics_set_palette", "rb_graphics_pixel", "rb_graphics_line", "rb_graphics_draw_bmp", "rb_graphics_present", "rb_graphics_wait", "rb_graphics_close"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "graphics", "Graphics", "SDL2-backed 8-bit indexed-color window, screen-mode, palette, pixel, line, BMP image, and event-loop functions.", [], Functions,
        RequiresGraphics: true, SupportedLanguageIds: ["basic", "c"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings(),
            ["c"] = DefineCBindings()
        };

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding(
        "basic", "Integer", "String", "Integer",
        ["SCREENMODE", "GRAPHICSINIT", "CLS", "PALETTE", "PSET", "LINE", "DRAWBMP", "PRESENT", "WAITKEY", "GRAPHICSCLOSE"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "int", "const char *", "uint32_t", Functions);

    private static RuntimeLanguageBinding FeatureBinding(
        string languageId, string integer, string text, string color, IReadOnlyList<string> names) =>
        new(languageId, [new("color-index", "uint32_t"), new("palette-index", "int")],
        [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("width", integer), new("height", integer)], "Boolean", GeneratedCName: Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [], "Boolean", GeneratedCName: Functions[1]),
            new(RuntimeLanguageMemberKind.Procedure, names[2], [new("color", color)], GeneratedCName: Functions[2]),
            new(RuntimeLanguageMemberKind.Procedure, names[3], [new("index", integer), new("red", "uint8_t"), new("green", "uint8_t"), new("blue", "uint8_t")], GeneratedCName: Functions[3]),
            new(RuntimeLanguageMemberKind.Procedure, names[4], [new("x", integer), new("y", integer), new("color", color)], GeneratedCName: Functions[4]),
            new(RuntimeLanguageMemberKind.Procedure, names[5], [new("x0", integer), new("y0", integer), new("x1", integer), new("y1", integer), new("color", color)], GeneratedCName: Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [new("path", text), new("x", integer), new("y", integer)], "Boolean", GeneratedCName: Functions[6]),
            new(RuntimeLanguageMemberKind.Procedure, names[7], [], GeneratedCName: Functions[7]),
            new(RuntimeLanguageMemberKind.Procedure, names[8], [], GeneratedCName: Functions[8]),
            new(RuntimeLanguageMemberKind.Procedure, names[9], [], GeneratedCName: Functions[9])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => $$"""
        #define SDL_MAIN_HANDLED
        #include <SDL2/SDL.h>
        #include <stdlib.h>
        #include <stdint.h>
        static SDL_Window *rb_graphics_window;
        static SDL_Renderer *rb_graphics_renderer;
        static SDL_Texture *rb_graphics_texture;
        static uint8_t *rb_graphics_pixels;
        static uint32_t *rb_graphics_frame;
        static uint32_t rb_graphics_palette[256];
        static int rb_graphics_palette_ready;
        static int rb_graphics_width = {{context.ScreenWidth}};
        static int rb_graphics_height = {{context.ScreenHeight}};
        static int rb_graphics_open;
        static void rb_graphics_init_palette(void) {
            static const uint8_t base[16][3] = { {0,0,0},{0,0,170},{170,0,0},{170,0,170},{0,170,0},{0,170,170},{170,170,0},{170,170,170},{0,0,0},{0,0,255},{255,0,0},{255,0,255},{0,255,0},{0,255,255},{255,255,0},{255,255,255} };
            for (int i = 0; i < 16; ++i) rb_graphics_palette[i] = 0xFF000000u | ((uint32_t)base[i][0] << 16) | ((uint32_t)base[i][1] << 8) | base[i][2];
            static const uint8_t levels[6] = {0, 95, 135, 175, 215, 255};
            int index = 16;
            for (int red = 0; red < 6; ++red) for (int green = 0; green < 6; ++green) for (int blue = 0; blue < 6; ++blue)
                rb_graphics_palette[index++] = 0xFF000000u | ((uint32_t)levels[red] << 16) | ((uint32_t)levels[green] << 8) | levels[blue];
            for (int gray = 0; gray < 24; ++gray) { uint32_t value = (uint32_t)(8 + gray * 10); rb_graphics_palette[232 + gray] = 0xFF000000u | (value << 16) | (value << 8) | value; }
            rb_graphics_palette_ready = 1;
        }
        static int rb_graphics_color_index(uint8_t red, uint8_t green, uint8_t blue) {
            if (!rb_graphics_palette_ready) rb_graphics_init_palette();
            uint32_t best_distance = UINT32_MAX;
            int best_index = 0;
            for (int index = 0; index < 256; ++index) {
                uint32_t color = rb_graphics_palette[index];
                int dr = (int)red - (int)((color >> 16) & 255u);
                int dg = (int)green - (int)((color >> 8) & 255u);
                int db = (int)blue - (int)(color & 255u);
                uint32_t distance = (uint32_t)(dr * dr + dg * dg + db * db);
                if (distance < best_distance) { best_distance = distance; best_index = index; }
            }
            return best_index;
        }
        static int rb_graphics_mode(int width, int height) {
            if (width < 1 || height < 1 || width > 8192 || height > 8192) return 0;
            if (!rb_graphics_open) { SDL_SetMainReady(); if (SDL_Init(SDL_INIT_VIDEO) != 0) return 0; }
            rb_graphics_init_palette();
            if (rb_graphics_texture) SDL_DestroyTexture(rb_graphics_texture);
            if (rb_graphics_renderer) SDL_DestroyRenderer(rb_graphics_renderer);
            if (rb_graphics_window) SDL_DestroyWindow(rb_graphics_window);
            free(rb_graphics_pixels); rb_graphics_pixels = NULL;
            free(rb_graphics_frame); rb_graphics_frame = NULL;
            rb_graphics_window = SDL_CreateWindow("KatjeCompiler Program", SDL_WINDOWPOS_CENTERED, SDL_WINDOWPOS_CENTERED, width, height, SDL_WINDOW_RESIZABLE);
            if (!rb_graphics_window) return 0;
            rb_graphics_renderer = SDL_CreateRenderer(rb_graphics_window, -1, SDL_RENDERER_ACCELERATED | SDL_RENDERER_PRESENTVSYNC);
            if (!rb_graphics_renderer) rb_graphics_renderer = SDL_CreateRenderer(rb_graphics_window, -1, 0);
            if (!rb_graphics_renderer) return 0;
            rb_graphics_texture = SDL_CreateTexture(rb_graphics_renderer, SDL_PIXELFORMAT_ARGB8888, SDL_TEXTUREACCESS_STREAMING, width, height);
            if (!rb_graphics_texture) return 0;
            rb_graphics_pixels = calloc((size_t)width * (size_t)height, sizeof *rb_graphics_pixels);
            rb_graphics_frame = malloc((size_t)width * (size_t)height * sizeof *rb_graphics_frame);
            if (!rb_graphics_pixels || !rb_graphics_frame) { free(rb_graphics_pixels); free(rb_graphics_frame); rb_graphics_pixels = NULL; rb_graphics_frame = NULL; return 0; }
            rb_graphics_width = width; rb_graphics_height = height; rb_graphics_open = 1; return 1;
        }
        static int rb_graphics_init(void) { return rb_graphics_mode(rb_graphics_width, rb_graphics_height); }
        static void rb_graphics_clear(uint32_t color) { if (rb_graphics_pixels) for (size_t i = 0; i < (size_t)rb_graphics_width * (size_t)rb_graphics_height; ++i) rb_graphics_pixels[i] = (uint8_t)color; }
        static void rb_graphics_set_palette(int index, uint8_t red, uint8_t green, uint8_t blue) {
            if (index < 0 || index > 255) return;
            if (!rb_graphics_palette_ready) rb_graphics_init_palette();
            rb_graphics_palette[index] = 0xFF000000u | ((uint32_t)red << 16) | ((uint32_t)green << 8) | blue;
        }
        static void rb_graphics_pixel(int x, int y, uint32_t color) {
            if (rb_graphics_pixels && x >= 0 && y >= 0 && x < rb_graphics_width && y < rb_graphics_height) rb_graphics_pixels[(size_t)y * (size_t)rb_graphics_width + (size_t)x] = (uint8_t)color;
        }
        static void rb_graphics_line(int x0, int y0, int x1, int y1, uint32_t color) {
            int dx = abs(x1-x0), sx = x0<x1?1:-1, dy = -abs(y1-y0), sy = y0<y1?1:-1, error = dx+dy;
            for (;;) { rb_graphics_pixel(x0,y0,color); if (x0==x1 && y0==y1) break; int twice=2*error; if(twice>=dy){error+=dy;x0+=sx;} if(twice<=dx){error+=dx;y0+=sy;} }
        }
        static int rb_graphics_draw_bmp(const char *path, int x, int y) {
            if (!rb_graphics_pixels || !path) return 0;
            SDL_Surface *loaded = SDL_LoadBMP(path); if (!loaded) return 0;
            SDL_Surface *surface = SDL_ConvertSurfaceFormat(loaded, SDL_PIXELFORMAT_ARGB8888, 0); SDL_FreeSurface(loaded);
            if (!surface) return 0;
            if (SDL_MUSTLOCK(surface) && SDL_LockSurface(surface) != 0) { SDL_FreeSurface(surface); return 0; }
            for (int source_y = 0; source_y < surface->h; ++source_y) {
                int target_y = y + source_y;
                if (target_y < 0 || target_y >= rb_graphics_height) continue;
                const uint32_t *source_row = (const uint32_t *)((const uint8_t *)surface->pixels + (size_t)source_y * (size_t)surface->pitch);
                for (int source_x = 0; source_x < surface->w; ++source_x) {
                    int target_x = x + source_x;
                    if (target_x >= 0 && target_x < rb_graphics_width) {
                        uint32_t color = source_row[source_x];
                        int index = rb_graphics_color_index((uint8_t)(color >> 16), (uint8_t)(color >> 8), (uint8_t)color);
                        rb_graphics_pixels[(size_t)target_y * (size_t)rb_graphics_width + (size_t)target_x] = (uint8_t)index;
                    }
                }
            }
            if (SDL_MUSTLOCK(surface)) SDL_UnlockSurface(surface);
            SDL_FreeSurface(surface); return 1;
        }
        static void rb_graphics_present(void) {
            if (!rb_graphics_open) return;
            size_t count = (size_t)rb_graphics_width * (size_t)rb_graphics_height;
            for (size_t i = 0; i < count; ++i) rb_graphics_frame[i] = rb_graphics_palette[rb_graphics_pixels[i]];
            SDL_UpdateTexture(rb_graphics_texture, NULL, rb_graphics_frame, rb_graphics_width * (int)sizeof *rb_graphics_frame);
            SDL_RenderClear(rb_graphics_renderer); SDL_RenderCopy(rb_graphics_renderer, rb_graphics_texture, NULL, NULL); SDL_RenderPresent(rb_graphics_renderer);
        }
        static void rb_graphics_wait(void) {
            SDL_Event event; while (rb_graphics_open) { while (SDL_PollEvent(&event)) if (event.type == SDL_QUIT) rb_graphics_open = 0; SDL_Delay(16); }
        }
        static void rb_graphics_close(void) {
            free(rb_graphics_pixels); rb_graphics_pixels = NULL;
            free(rb_graphics_frame); rb_graphics_frame = NULL;
            if (rb_graphics_texture) SDL_DestroyTexture(rb_graphics_texture);
            if (rb_graphics_renderer) SDL_DestroyRenderer(rb_graphics_renderer);
            if (rb_graphics_window) SDL_DestroyWindow(rb_graphics_window);
            rb_graphics_texture = NULL; rb_graphics_renderer = NULL; rb_graphics_window = NULL; rb_graphics_open = 0; SDL_Quit();
        }
        """;
}
