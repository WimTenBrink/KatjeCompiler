namespace RuntimeCore.Mouse;

public sealed class MouseRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = ["rb_mouse_x", "rb_mouse_y", "rb_mouse_buttons", "rb_mouse_set_position", "rb_mouse_show_cursor"];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "mouse", "Mouse", "Cross-platform SDL mouse position, button state, cursor visibility, and limited positioning control.", [], Functions,
        RequiresGraphics: true, SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", ["MOUSEX", "MOUSEY", "MOUSEBUTTONS", "MOUSESETPOSITION", "MOUSESHOWCURSOR"]);
    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", Functions);
    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", ["MouseX", "MouseY", "MouseButtons", "MouseSetPosition", "MouseShowCursor"]);

    private static RuntimeLanguageBinding FeatureBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "Integer";
        string boolean = languageId == "c" ? "int" : "Boolean";
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [], integer, "Return the current mouse X coordinate in graphics-window pixels.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [], integer, "Return the current mouse Y coordinate in bottom-left graphics coordinates.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [], integer, "Return the SDL mouse-button bit mask.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("x", integer), new("y", integer)], boolean, "Move the pointer within the focused graphics window using bottom-left coordinates.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [new("visible", integer)], boolean, "Show or hide the mouse cursor.", Functions[4]),
            new(RuntimeLanguageMemberKind.Constant, "MOUSE_BUTTON_LEFT", [], integer, "SDL left mouse-button number (1)."),
            new(RuntimeLanguageMemberKind.Constant, "MOUSE_BUTTON_MIDDLE", [], integer, "SDL middle mouse-button number (2)."),
            new(RuntimeLanguageMemberKind.Constant, "MOUSE_BUTTON_RIGHT", [], integer, "SDL right mouse-button number (3).")
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <SDL2/SDL.h>
        #define MOUSE_BUTTON_LEFT 1
        #define MOUSE_BUTTON_MIDDLE 2
        #define MOUSE_BUTTON_RIGHT 3
        static int rb_mouse_x(void) {
            if (!rb_event_init()) return 0;
            int x = 0;
            SDL_GetMouseState(&x, NULL);
            return x - rb_graphics_origin_x();
        }
        static int rb_mouse_y(void) {
            if (!rb_event_init()) return 0;
            int y = 0, height = 0;
            SDL_Window *window = SDL_GetMouseFocus();
            if (!window) return 0;
            SDL_GetWindowSize(window, NULL, &height);
            SDL_GetMouseState(NULL, &y);
            return height - 1 - y - rb_graphics_origin_y();
        }
        static int rb_mouse_buttons(void) {
            if (!rb_event_init()) return 0;
            return (int)SDL_GetMouseState(NULL, NULL);
        }
        static int rb_mouse_set_position(int x, int y) {
            if (!rb_event_init()) return 0;
            SDL_Window *window = SDL_GetMouseFocus();
            if (!window) return 0;
            int width = 0, height = 0;
            SDL_GetWindowSize(window, &width, &height);
            int screen_x = x + rb_graphics_origin_x();
            int screen_y = y + rb_graphics_origin_y();
            if (screen_x < 0 || screen_y < 0 || screen_x >= width || screen_y >= height) return 0;
            SDL_WarpMouseInWindow(window, screen_x, height - 1 - screen_y);
            return 1;
        }
        static int rb_mouse_show_cursor(int visible) { if (!rb_event_init()) return 0; return SDL_ShowCursor(visible != 0) >= 0; }
        """;
}
