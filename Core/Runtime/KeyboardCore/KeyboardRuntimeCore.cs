namespace RuntimeCore.Keyboard;

public sealed class KeyboardRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = ["rb_keyboard_wait_key", "rb_keyboard_is_down", "rb_keyboard_start_text_input", "rb_keyboard_stop_text_input", "rb_keyboard_read_character"];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings,
            ["awk-bounded"] = DefineAwkBindings,
            ["ratfor-c11"] = DefineRatforBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "keyboard", "Keyboard", "Cross-platform SDL keyboard state, key waiting, and text-input helpers.", [], Functions,
        RequiresGraphics: true, SupportedLanguageIds: ["basic", "c", "pascal", "awk-bounded", "ratfor-c11"],
        ApiFunctionsByLanguage: new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = Functions,
            ["c"] = Functions,
            ["pascal"] = Functions,
            ["awk-bounded"] = [Functions[4]],
            ["ratfor-c11"] = [Functions[4]]
        });

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", ["KEYBOARDWAITKEY", "KEYBOARDISDOWN", "KEYBOARDSTARTTEXTINPUT", "KEYBOARDSTOPTEXTINPUT", "KEYBOARDREADCHAR$"]);
    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", ["rb_keyboard_wait_key", "rb_keyboard_is_down", "rb_keyboard_start_text_input", "rb_keyboard_stop_text_input", "rb_keyboard_read_character"]);
    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", ["KeyboardWaitKey", "KeyboardIsDown", "KeyboardStartTextInput", "KeyboardStopTextInput", "KeyboardReadCharacter"]);
    private static RuntimeLanguageBinding DefineAwkBindings() => CharacterBinding("awk-bounded", "KEYBOARD_READ_CHARACTER");
    private static RuntimeLanguageBinding DefineRatforBindings() => CharacterBinding("ratfor-c11", "KEYBOARD_READ_CHARACTER");

    private static RuntimeLanguageBinding CharacterBinding(string languageId, string name) => new(languageId, [], [
        new(RuntimeLanguageMemberKind.Function, name, [], "String", "Wait for and return the next typed UTF-8 character. Returns an empty string if the window closes first.", Functions[4])
    ]);

    private static RuntimeLanguageBinding FeatureBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "Integer";
        string boolean = languageId == "c" ? "int" : "Boolean";
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [], integer, "Wait indefinitely for a key-pressed event and return its SDL keycode.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("keyCode", integer)], boolean, "Return whether the supplied SDL keycode is currently held down.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [], boolean, "Enable SDL text-input events.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [], boolean, "Disable SDL text-input events.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [], languageId == "c" ? "const char *" : "String", "Wait for and return the next typed UTF-8 character. Returns an empty string if the window closes first.", Functions[4]),
            new(RuntimeLanguageMemberKind.Constant, "KEYBOARD_KEY_BACKSPACE", [], integer, "SDL backspace keycode."),
            new(RuntimeLanguageMemberKind.Constant, "KEYBOARD_KEY_TAB", [], integer, "SDL tab keycode."),
            new(RuntimeLanguageMemberKind.Constant, "KEYBOARD_KEY_ENTER", [], integer, "SDL enter keycode."),
            new(RuntimeLanguageMemberKind.Constant, "KEYBOARD_KEY_ESCAPE", [], integer, "SDL escape keycode."),
            new(RuntimeLanguageMemberKind.Constant, "KEYBOARD_KEY_SPACE", [], integer, "SDL space keycode."),
            new(RuntimeLanguageMemberKind.Constant, "KEYBOARD_KEY_LEFT", [], integer, "SDL left-arrow keycode."),
            new(RuntimeLanguageMemberKind.Constant, "KEYBOARD_KEY_RIGHT", [], integer, "SDL right-arrow keycode."),
            new(RuntimeLanguageMemberKind.Constant, "KEYBOARD_KEY_UP", [], integer, "SDL up-arrow keycode."),
            new(RuntimeLanguageMemberKind.Constant, "KEYBOARD_KEY_DOWN", [], integer, "SDL down-arrow keycode.")
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <SDL2/SDL.h>
        #include <stdio.h>
        #include <string.h>
        #define KEYBOARD_KEY_BACKSPACE 8
        #define KEYBOARD_KEY_TAB 9
        #define KEYBOARD_KEY_ENTER 13
        #define KEYBOARD_KEY_ESCAPE 27
        #define KEYBOARD_KEY_SPACE 32
        #define KEYBOARD_KEY_LEFT 1073741904
        #define KEYBOARD_KEY_RIGHT 1073741903
        #define KEYBOARD_KEY_UP 1073741906
        #define KEYBOARD_KEY_DOWN 1073741905
        static int rb_keyboard_wait_key(void) {
            if (!rb_event_init()) return 0;
            int code;
            do { code = rb_event_wait(); } while (code && code != EVENT_KEY_PRESSED && !rb_event_quit_requested());
            return code == EVENT_KEY_PRESSED ? rb_event_current_key() : 0;
        }
        static int rb_keyboard_is_down(int key_code) {
            if (!rb_event_init()) return 0;
            SDL_PumpEvents();
            int count = 0;
            const Uint8 *state = SDL_GetKeyboardState(&count);
            SDL_Scancode scan = SDL_GetScancodeFromKey((SDL_Keycode)key_code);
            return scan >= 0 && scan < count && state[scan] != 0;
        }
        static int rb_keyboard_start_text_input(void) { if (!rb_event_init()) return 0; SDL_StartTextInput(); return 1; }
        static int rb_keyboard_stop_text_input(void) { if (!SDL_WasInit(SDL_INIT_VIDEO)) return 0; SDL_StopTextInput(); return 1; }
        static char rb_keyboard_pending_text[SDL_TEXTINPUTEVENT_TEXT_SIZE];
        static char rb_keyboard_character[SDL_TEXTINPUTEVENT_TEXT_SIZE];
        static const char *rb_keyboard_read_character(void) {
            if (!rb_event_init()) return "";
            while (rb_keyboard_pending_text[0] == 0 && !rb_event_quit_requested()) {
                int code = rb_event_wait();
                if (code == EVENT_TEXT_INPUT) snprintf(rb_keyboard_pending_text, sizeof rb_keyboard_pending_text, "%s", rb_event_current_text());
                else if (code == 0 && rb_event_quit_requested()) break;
            }
            if (rb_keyboard_pending_text[0] == 0) return "";
            const unsigned char first = (unsigned char)rb_keyboard_pending_text[0];
            size_t length = first < 0x80 ? 1 : first < 0xE0 ? 2 : first < 0xF0 ? 3 : 4;
            size_t pending_length = strlen(rb_keyboard_pending_text);
            if (length > pending_length) length = pending_length;
            memcpy(rb_keyboard_character, rb_keyboard_pending_text, length);
            rb_keyboard_character[length] = 0;
            memmove(rb_keyboard_pending_text, rb_keyboard_pending_text + length, pending_length - length + 1);
            return rb_keyboard_character;
        }
        """;
}
