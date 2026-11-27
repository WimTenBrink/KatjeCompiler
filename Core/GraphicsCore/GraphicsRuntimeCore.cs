namespace RuntimeCore.Graphics;

public sealed class GraphicsRuntimeCore : IRuntimeCore
{
    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["c"] = DefineCBindings, ["pascal"] = DefinePascalBindings
        };

    private static readonly string[] Functions = ["rb_graphics_mode", "rb_graphics_init", "rb_graphics_clear", "rb_graphics_set_palette", "rb_graphics_pixel", "rb_graphics_line", "rb_graphics_draw_bmp", "rb_graphics_present", "rb_graphics_wait", "rb_graphics_close", "rb_graphics_set_origin", "rb_graphics_width", "rb_graphics_height", "rb_graphics_save_png", "rb_graphics_origin_x", "rb_graphics_origin_y"];

    public RuntimeCoreDefinition Definition { get; } = new(
        "graphics", "Graphics", "SDL2-backed 8-bit indexed-color window, bottom-left coordinates, palette, pixel, line, BMP image, PNG output, and event-loop functions.", [], Functions,
        RequiresGraphics: true, SupportedLanguageIds: ["basic", "c", "pascal"]);

    public IReadOnlyDictionary<string, RuntimeLanguageBinding> DefineLanguageBindings() =>
        new Dictionary<string, RuntimeLanguageBinding>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings(),
            ["c"] = DefineCBindings(),
            ["pascal"] = DefinePascalBindings()
        };

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding(
        "basic", "Integer", "String", "Integer",
        ["SCREENMODE", "GRAPHICSINIT", "CLS", "PALETTE", "PSET", "LINE", "DRAWBMP", "PRESENT", "WAITKEY", "GRAPHICSCLOSE", "GRAPHICSORIGIN", "GRAPHICSWIDTH", "GRAPHICSHEIGHT", "GRAPHICSSAVEPNG", "GRAPHICSORIGINX", "GRAPHICSORIGINY"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", "int", "const char *", "uint32_t", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding(
        "pascal", "Integer", "const char *", "uint32_t",
        ["GraphicsMode", "GraphicsInit", "GraphicsClear", "GraphicsPalette", "GraphicsPixel", "GraphicsLine", "GraphicsDrawBMP", "GraphicsPresent", "GraphicsWait", "GraphicsClose", "GraphicsSetOrigin", "GraphicsWidth", "GraphicsHeight", "GraphicsSavePNG", "GraphicsOriginX", "GraphicsOriginY"]);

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
            new(RuntimeLanguageMemberKind.Procedure, names[9], [], GeneratedCName: Functions[9]),
            new(RuntimeLanguageMemberKind.Procedure, names[10], [new("x", integer), new("y", integer)], null, "Set the logical origin; positive X points right and positive Y points up.", Functions[10]),
            new(RuntimeLanguageMemberKind.Function, names[11], [], integer, "Return the active screen width in pixels.", Functions[11]),
            new(RuntimeLanguageMemberKind.Function, names[12], [], integer, "Return the active screen height in pixels.", Functions[12]),
            new(RuntimeLanguageMemberKind.Function, names[13], [new("path", text)], "Boolean", "Save the indexed framebuffer as an 8-bit PNG file.", Functions[13]),
            new(RuntimeLanguageMemberKind.Function, names[14], [], integer, "Return the X coordinate of the configured origin.", Functions[14]),
            new(RuntimeLanguageMemberKind.Function, names[15], [], integer, "Return the Y coordinate of the configured origin.", Functions[15])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => $$"""
        #define SDL_MAIN_HANDLED
        #include <SDL2/SDL.h>
        #include <stdlib.h>
        #include <stdint.h>
        #include <stdio.h>
        #include <string.h>
        static SDL_Window *rb_graphics_window;
        static SDL_Renderer *rb_graphics_renderer;
        static SDL_Texture *rb_graphics_texture;
        static uint8_t *rb_graphics_pixels;
        static uint32_t *rb_graphics_frame;
        static uint32_t rb_graphics_palette[256];
        static int rb_graphics_screen_width = {{context.ScreenWidth}};
        static int rb_graphics_screen_height = {{context.ScreenHeight}};
        static int rb_graphics_origin_offset_x;
        static int rb_graphics_origin_offset_y;
        static int rb_graphics_open;
        static void rb_graphics_init_palette(void) {
            static const uint8_t base[16][3] = { {0,0,0},{0,0,170},{170,0,0},{170,0,170},{0,170,0},{0,170,170},{170,170,0},{170,170,170},{0,0,0},{0,0,255},{255,0,0},{255,0,255},{0,255,0},{0,255,255},{255,255,0},{255,255,255} };
            for (int i = 0; i < 16; ++i) rb_graphics_palette[i] = 0xFF000000u | ((uint32_t)base[i][0] << 16) | ((uint32_t)base[i][1] << 8) | base[i][2];
            static const uint8_t levels[6] = {0, 95, 135, 175, 215, 255};
            int index = 16;
            for (int red = 0; red < 6; ++red) for (int green = 0; green < 6; ++green) for (int blue = 0; blue < 6; ++blue)
                rb_graphics_palette[index++] = 0xFF000000u | ((uint32_t)levels[red] << 16) | ((uint32_t)levels[green] << 8) | levels[blue];
            for (int gray = 0; gray < 24; ++gray) { uint32_t value = (uint32_t)(8 + gray * 10); rb_graphics_palette[232 + gray] = 0xFF000000u | (value << 16) | (value << 8) | value; }
        }
        static int rb_graphics_color_index(uint8_t red, uint8_t green, uint8_t blue) {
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
            rb_graphics_window = SDL_CreateWindow("KatjeCompiler Program", SDL_WINDOWPOS_CENTERED, SDL_WINDOWPOS_CENTERED, width, height, SDL_WINDOW_SHOWN);
            if (!rb_graphics_window) return 0;
            rb_graphics_renderer = SDL_CreateRenderer(rb_graphics_window, -1, SDL_RENDERER_ACCELERATED | SDL_RENDERER_PRESENTVSYNC);
            if (!rb_graphics_renderer) rb_graphics_renderer = SDL_CreateRenderer(rb_graphics_window, -1, 0);
            if (!rb_graphics_renderer) return 0;
            rb_graphics_texture = SDL_CreateTexture(rb_graphics_renderer, SDL_PIXELFORMAT_ARGB8888, SDL_TEXTUREACCESS_STREAMING, width, height);
            if (!rb_graphics_texture) return 0;
            rb_graphics_pixels = calloc((size_t)width * (size_t)height, sizeof *rb_graphics_pixels);
            rb_graphics_frame = malloc((size_t)width * (size_t)height * sizeof *rb_graphics_frame);
            if (!rb_graphics_pixels || !rb_graphics_frame) { free(rb_graphics_pixels); free(rb_graphics_frame); rb_graphics_pixels = NULL; rb_graphics_frame = NULL; return 0; }
            rb_graphics_screen_width = width; rb_graphics_screen_height = height; rb_graphics_origin_offset_x = 0; rb_graphics_origin_offset_y = 0; rb_graphics_open = 1; return 1;
        }
        static int rb_graphics_init(void) { return rb_graphics_open ? 1 : rb_graphics_mode(rb_graphics_screen_width, rb_graphics_screen_height); }
        static void rb_graphics_clear(uint32_t color) { if (rb_graphics_pixels) for (size_t i = 0; i < (size_t)rb_graphics_screen_width * (size_t)rb_graphics_screen_height; ++i) rb_graphics_pixels[i] = (uint8_t)color; }
        static void rb_graphics_set_origin(int x, int y) { rb_graphics_origin_offset_x = x; rb_graphics_origin_offset_y = y; }
        static int rb_graphics_width(void) { return rb_graphics_screen_width; }
        static int rb_graphics_height(void) { return rb_graphics_screen_height; }
        static int rb_graphics_origin_x(void) { return rb_graphics_origin_offset_x; }
        static int rb_graphics_origin_y(void) { return rb_graphics_origin_offset_y; }
        static void rb_graphics_set_palette(int index, uint8_t red, uint8_t green, uint8_t blue) {
            if (index < 0 || index > 255) return;
            rb_graphics_palette[index] = 0xFF000000u | ((uint32_t)red << 16) | ((uint32_t)green << 8) | blue;
        }
        static void rb_graphics_pixel(int x, int y, uint32_t color) {
            int64_t screen_x = (int64_t)x + rb_graphics_origin_offset_x;
            int64_t screen_y = (int64_t)rb_graphics_screen_height - 1 - ((int64_t)y + rb_graphics_origin_offset_y);
            if (rb_graphics_pixels && screen_x >= 0 && screen_y >= 0 && screen_x < rb_graphics_screen_width && screen_y < rb_graphics_screen_height)
                rb_graphics_pixels[(size_t)screen_y * (size_t)rb_graphics_screen_width + (size_t)screen_x] = (uint8_t)color;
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
                int64_t logical_y = (int64_t)y + surface->h - 1 - source_y + rb_graphics_origin_offset_y;
                int64_t target_y = (int64_t)rb_graphics_screen_height - 1 - logical_y;
                if (target_y < 0 || target_y >= rb_graphics_screen_height) continue;
                const uint32_t *source_row = (const uint32_t *)((const uint8_t *)surface->pixels + (size_t)source_y * (size_t)surface->pitch);
                for (int source_x = 0; source_x < surface->w; ++source_x) {
                    int64_t target_x = (int64_t)x + source_x + rb_graphics_origin_offset_x;
                    if (target_x >= 0 && target_x < rb_graphics_screen_width) {
                        uint32_t color = source_row[source_x];
                        int index = rb_graphics_color_index((uint8_t)(color >> 16), (uint8_t)(color >> 8), (uint8_t)color);
                        rb_graphics_pixels[(size_t)target_y * (size_t)rb_graphics_screen_width + (size_t)target_x] = (uint8_t)index;
                    }
                }
            }
            if (SDL_MUSTLOCK(surface)) SDL_UnlockSurface(surface);
            SDL_FreeSurface(surface); return 1;
        }
        static void rb_graphics_present(void) {
            if (!rb_graphics_open) return;
            size_t count = (size_t)rb_graphics_screen_width * (size_t)rb_graphics_screen_height;
            for (size_t i = 0; i < count; ++i) rb_graphics_frame[i] = rb_graphics_palette[rb_graphics_pixels[i]];
            SDL_UpdateTexture(rb_graphics_texture, NULL, rb_graphics_frame, rb_graphics_screen_width * (int)sizeof *rb_graphics_frame);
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
        static void rb_graphics_png_u32(uint8_t *target, uint32_t value) {
            target[0] = (uint8_t)(value >> 24); target[1] = (uint8_t)(value >> 16); target[2] = (uint8_t)(value >> 8); target[3] = (uint8_t)value;
        }
        static int rb_graphics_png_chunk(FILE *file, const char type[4], const uint8_t *data, uint32_t length) {
            uint8_t header[8], crc_input[4]; rb_graphics_png_u32(header, length); memcpy(header + 4, type, 4);
            if (fwrite(header, 1, sizeof header, file) != sizeof header || (length && fwrite(data, 1, length, file) != length)) return 0;
            uint32_t crc = 0xFFFFFFFFu;
            for (int i = 4; i < 8; ++i) { crc ^= header[i]; for (int bit = 0; bit < 8; ++bit) crc = (crc >> 1) ^ (0xEDB88320u & (uint32_t)-(int32_t)(crc & 1u)); }
            for (uint32_t i = 0; i < length; ++i) { crc ^= data[i]; for (int bit = 0; bit < 8; ++bit) crc = (crc >> 1) ^ (0xEDB88320u & (uint32_t)-(int32_t)(crc & 1u)); }
            rb_graphics_png_u32(crc_input, ~crc); return fwrite(crc_input, 1, sizeof crc_input, file) == sizeof crc_input;
        }
        static int rb_graphics_save_png(const char *path) {
            if (!rb_graphics_pixels || !path || !*path) return 0;
            size_t row_size = (size_t)rb_graphics_screen_width + 1u;
            if ((size_t)rb_graphics_screen_height > SIZE_MAX / row_size) return 0;
            size_t raw_size = row_size * (size_t)rb_graphics_screen_height;
            size_t blocks = (raw_size + 65534u) / 65535u;
            if (raw_size > SIZE_MAX - 6u - blocks * 5u) return 0;
            size_t compressed_size = 2u + raw_size + blocks * 5u + 4u;
            uint8_t *raw = malloc(raw_size), *compressed = malloc(compressed_size);
            if (!raw || !compressed) { free(raw); free(compressed); return 0; }
            for (int y = 0; y < rb_graphics_screen_height; ++y) { size_t offset = (size_t)y * row_size; raw[offset] = 0; memcpy(raw + offset + 1u, rb_graphics_pixels + (size_t)y * (size_t)rb_graphics_screen_width, (size_t)rb_graphics_screen_width); }
            size_t source = 0, target = 0; compressed[target++] = 0x78; compressed[target++] = 0x01;
            while (source < raw_size) {
                uint16_t count = (uint16_t)((raw_size - source) > 65535u ? 65535u : (raw_size - source));
                compressed[target++] = source + count == raw_size ? 1 : 0;
                compressed[target++] = (uint8_t)count; compressed[target++] = (uint8_t)(count >> 8);
                uint16_t inverse = (uint16_t)~count; compressed[target++] = (uint8_t)inverse; compressed[target++] = (uint8_t)(inverse >> 8);
                memcpy(compressed + target, raw + source, count); target += count; source += count;
            }
            uint32_t a = 1, b = 0; for (size_t i = 0; i < raw_size; ++i) { a = (a + raw[i]) % 65521u; b = (b + a) % 65521u; }
            uint32_t adler = (b << 16) | a; rb_graphics_png_u32(compressed + target, adler); target += 4;
            FILE *file = fopen(path, "wb"); if (!file) { free(raw); free(compressed); return 0; }
            static const uint8_t signature[8] = {137,80,78,71,13,10,26,10}; uint8_t ihdr[13], palette[768];
            rb_graphics_png_u32(ihdr, (uint32_t)rb_graphics_screen_width); rb_graphics_png_u32(ihdr + 4, (uint32_t)rb_graphics_screen_height);
            ihdr[8] = 8; ihdr[9] = 3; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
            for (int i = 0; i < 256; ++i) { uint32_t color = rb_graphics_palette[i]; palette[i * 3] = (uint8_t)(color >> 16); palette[i * 3 + 1] = (uint8_t)(color >> 8); palette[i * 3 + 2] = (uint8_t)color; }
            int ok = fwrite(signature, 1, sizeof signature, file) == sizeof signature
                && rb_graphics_png_chunk(file, "IHDR", ihdr, sizeof ihdr)
                && rb_graphics_png_chunk(file, "PLTE", palette, sizeof palette)
                && rb_graphics_png_chunk(file, "IDAT", compressed, (uint32_t)target)
                && rb_graphics_png_chunk(file, "IEND", NULL, 0);
            if (fclose(file) != 0) ok = 0;
            free(raw); free(compressed); return ok;
        }
        """;
}
