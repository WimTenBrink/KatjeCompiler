namespace RuntimeCore.Event;

public sealed class EventRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_event_init", "rb_event_bind", "rb_event_bind_line", "rb_event_unbind", "rb_event_poll", "rb_event_wait",
        "rb_event_poll_line", "rb_event_wait_line", "rb_event_current_code", "rb_event_current_key", "rb_event_current_modifiers",
        "rb_event_current_mouse_x", "rb_event_current_mouse_y", "rb_event_current_mouse_buttons", "rb_event_current_text",
        "rb_event_quit_requested", "rb_event_shutdown"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "event", "Event", "Cross-platform SDL system, keyboard, and mouse event binding and dispatch for Windows and Linux.", [], Functions,
        RequiresGraphics: true, SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", [
        "EVENTINIT", "EVENTBIND", "EVENTBINDCALLBACK", "EVENTUNBIND", "EVENTPOLL", "EVENTWAIT", "EVENTPOLLCALLBACK", "EVENTWAITCALLBACK",
        "EVENTCURRENTCODE", "EVENTCURRENTKEY", "EVENTCURRENTMODIFIERS", "EVENTCURRENTMOUSEX", "EVENTCURRENTMOUSEY",
        "EVENTCURRENTMOUSEBUTTONS", "EVENTTEXT$", "EVENTQUITREQUESTED", "EVENTSHUTDOWN"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", [
        "EventInit", "EventBind", "EventBindLine", "EventUnbind", "EventPoll", "EventWait", "EventPollLine", "EventWaitLine",
        "EventCurrentCode", "EventCurrentKey", "EventCurrentModifiers", "EventCurrentMouseX", "EventCurrentMouseY",
        "EventCurrentMouseButtons", "EventText", "EventQuitRequested", "EventShutdown"]);

    private static RuntimeLanguageBinding FeatureBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "Integer";
        string text = languageId == "c" ? "const char *" : "String";
        string boolean = languageId == "c" ? "int" : "Boolean";
        string handler = languageId switch { "basic" => "Integer (BASIC line number)", "c" => "void (*)(void)", _ => "Procedure" };
        IReadOnlyList<RuntimeLanguageParameter> callbackParameters = languageId == "basic"
            ? [new("eventCode", integer)]
            : [new("eventCode", integer), new("handler", handler)];
        RuntimeLanguageMember[] members = [
            new(RuntimeLanguageMemberKind.Function, names[0], [], boolean, "Initialize the event window and SDL event source.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("eventCode", integer), new("handler", handler)], boolean, languageId == "basic" ? "Associate an event with a BASIC GOSUB line." : "Associate an event code with a parameterless handler procedure.", languageId == "basic" ? Functions[2] : Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], callbackParameters, boolean, languageId == "basic" ? "Register a built-in no-op callback for event polling." : "Associate an event code with a parameterless handler procedure.", languageId == "basic" ? Functions[1] : Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("eventCode", integer)], integer, "Remove handlers for an event code and return the number removed.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [], integer, "Process the next pending event; BASIC returns its bound GOSUB line, other languages return its event code.", languageId == "basic" ? Functions[6] : Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [], integer, "Wait without a timeout for an event; BASIC returns its bound GOSUB line, other languages return its event code.", languageId == "basic" ? Functions[7] : Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [], integer, "Poll the event queue and return the next event code, or zero when the queue is empty.", languageId == "basic" ? Functions[4] : Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [], integer, "Wait without a timeout for an event and return its code.", languageId == "basic" ? Functions[5] : Functions[7]),
            new(RuntimeLanguageMemberKind.Function, names[8], [], integer, "Return the event code currently being dispatched.", Functions[8]),
            new(RuntimeLanguageMemberKind.Function, names[9], [], integer, "Return the keycode associated with the current keyboard event.", Functions[9]),
            new(RuntimeLanguageMemberKind.Function, names[10], [], integer, "Return the SDL keyboard modifier mask for the current keyboard event.", Functions[10]),
            new(RuntimeLanguageMemberKind.Function, names[11], [], integer, "Return the current mouse X position in graphics coordinates.", Functions[11]),
            new(RuntimeLanguageMemberKind.Function, names[12], [], integer, "Return the current mouse Y position in bottom-left graphics coordinates.", Functions[12]),
            new(RuntimeLanguageMemberKind.Function, names[13], [], integer, "Return the current SDL mouse-button bit mask.", Functions[13]),
            new(RuntimeLanguageMemberKind.Function, names[14], [], text, "Return the UTF-8 text from the current text-input event, or an empty string.", Functions[14]),
            new(RuntimeLanguageMemberKind.Function, names[15], [], integer, "Return nonzero after a quit or window-close event.", Functions[15]),
            new(RuntimeLanguageMemberKind.Function, names[16], [], boolean, "Close the event window and release SDL resources.", Functions[16]),
            .. EventConstants(integer)
        ];
        return new RuntimeLanguageBinding(languageId, [], members);
    }

    private static RuntimeLanguageMember[] EventConstants(string integer)
    {
        string[] names = ["EVENT_SYSTEM_QUIT", "EVENT_SYSTEM_WINDOW_CLOSE", "EVENT_SYSTEM_FOCUS_GAINED", "EVENT_SYSTEM_FOCUS_LOST", "EVENT_SYSTEM_RESIZED",
            "EVENT_KEY_PRESSED", "EVENT_KEY_RELEASED", "EVENT_TEXT_INPUT", "EVENT_MOUSE_MOVED", "EVENT_MOUSE_BUTTON_PRESSED", "EVENT_MOUSE_BUTTON_RELEASED", "EVENT_MOUSE_WHEEL"];
        return names.Select(name => new RuntimeLanguageMember(RuntimeLanguageMemberKind.Constant, name, [], integer,
            "Cross-platform event code used with EventBind.")).ToArray();
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <SDL2/SDL.h>
        #include <stdint.h>
        #include <stdio.h>
        #include <string.h>
        #define EVENT_SYSTEM_QUIT 1
        #define EVENT_SYSTEM_WINDOW_CLOSE 2
        #define EVENT_SYSTEM_FOCUS_GAINED 3
        #define EVENT_SYSTEM_FOCUS_LOST 4
        #define EVENT_SYSTEM_RESIZED 5
        #define EVENT_KEY_PRESSED 100
        #define EVENT_KEY_RELEASED 101
        #define EVENT_TEXT_INPUT 102
        #define EVENT_MOUSE_MOVED 200
        #define EVENT_MOUSE_BUTTON_PRESSED 201
        #define EVENT_MOUSE_BUTTON_RELEASED 202
        #define EVENT_MOUSE_WHEEL 203
        #define RB_EVENT_MAX_HANDLERS 64
        typedef void (*rb_event_handler)(void);
        typedef struct { int code; rb_event_handler callback; int basic_line; } rb_event_registration;
        static rb_event_registration rb_event_handlers[RB_EVENT_MAX_HANDLERS];
        static int rb_event_handler_count;
        static int rb_event_initialized;
        static int rb_event_code;
        static int rb_event_key;
        static int rb_event_modifiers;
        static int rb_event_mouse_x;
        static int rb_event_mouse_y;
        static int rb_event_mouse_buttons;
        static int rb_event_quit;
        static char rb_event_text[SDL_TEXTINPUTEVENT_TEXT_SIZE];
        static void rb_event_basic_noop(void) { }
        static int rb_event_init(void) {
            if (rb_event_initialized) return 1;
            if (!rb_graphics_init()) return 0;
            SDL_StartTextInput();
            rb_event_initialized = 1;
            return 1;
        }
        static int rb_event_map(const SDL_Event *event) {
            switch (event->type) {
                case SDL_QUIT: return EVENT_SYSTEM_QUIT;
                case SDL_WINDOWEVENT:
                    switch (event->window.event) {
                        case SDL_WINDOWEVENT_CLOSE: return EVENT_SYSTEM_WINDOW_CLOSE;
                        case SDL_WINDOWEVENT_FOCUS_GAINED: return EVENT_SYSTEM_FOCUS_GAINED;
                        case SDL_WINDOWEVENT_FOCUS_LOST: return EVENT_SYSTEM_FOCUS_LOST;
                        case SDL_WINDOWEVENT_RESIZED: case SDL_WINDOWEVENT_SIZE_CHANGED: return EVENT_SYSTEM_RESIZED;
                        default: return 0;
                    }
                case SDL_KEYDOWN: return EVENT_KEY_PRESSED;
                case SDL_KEYUP: return EVENT_KEY_RELEASED;
                case SDL_TEXTINPUT: return EVENT_TEXT_INPUT;
                case SDL_MOUSEMOTION: return EVENT_MOUSE_MOVED;
                case SDL_MOUSEBUTTONDOWN: return EVENT_MOUSE_BUTTON_PRESSED;
                case SDL_MOUSEBUTTONUP: return EVENT_MOUSE_BUTTON_RELEASED;
                case SDL_MOUSEWHEEL: return EVENT_MOUSE_WHEEL;
                default: return 0;
            }
        }
        static int rb_event_next(int wait) {
            if (!rb_event_init()) return 0;
            SDL_Event event;
            for (;;) {
                int received = wait ? SDL_WaitEvent(&event) : SDL_PollEvent(&event);
                if (!received) return 0;
                int code = rb_event_map(&event);
                if (!code) continue;
                rb_event_code = code;
                if (code == EVENT_SYSTEM_QUIT || code == EVENT_SYSTEM_WINDOW_CLOSE) rb_event_quit = 1;
                if (code == EVENT_KEY_PRESSED || code == EVENT_KEY_RELEASED) {
                    rb_event_key = (int)event.key.keysym.sym;
                    rb_event_modifiers = (int)event.key.keysym.mod;
                }
                if (code == EVENT_TEXT_INPUT) snprintf(rb_event_text, sizeof rb_event_text, "%s", event.text.text);
                else rb_event_text[0] = '\0';
                if (code == EVENT_MOUSE_MOVED) {
                    rb_event_mouse_x = event.motion.x - rb_graphics_origin_x();
                    rb_event_mouse_y = rb_graphics_height() - 1 - event.motion.y - rb_graphics_origin_y();
                    rb_event_mouse_buttons = (int)event.motion.state;
                } else if (code == EVENT_MOUSE_BUTTON_PRESSED || code == EVENT_MOUSE_BUTTON_RELEASED) {
                    rb_event_mouse_x = event.button.x - rb_graphics_origin_x();
                    rb_event_mouse_y = rb_graphics_height() - 1 - event.button.y - rb_graphics_origin_y();
                    rb_event_mouse_buttons = (int)SDL_GetMouseState(NULL, NULL);
                } else if (code == EVENT_MOUSE_WHEEL) rb_event_mouse_buttons = 0;
                (void)rb_event_code;
                (void)rb_event_key;
                (void)rb_event_modifiers;
                (void)rb_event_mouse_x;
                (void)rb_event_mouse_y;
                (void)rb_event_mouse_buttons;
                return code;
            }
        }
        static int rb_event_bind(int event_code, rb_event_handler callback) {
            if (event_code <= 0 || !callback) return 0;
            for (int i = 0; i < rb_event_handler_count; ++i)
                if (rb_event_handlers[i].code == event_code && rb_event_handlers[i].callback == callback) return 1;
            if (rb_event_handler_count >= RB_EVENT_MAX_HANDLERS) return 0;
            rb_event_handlers[rb_event_handler_count++] = (rb_event_registration){event_code, callback, 0};
            return 1;
        }
        static int rb_event_bind_line(int event_code, int handler_line) {
            if (event_code <= 0 || handler_line < 1 || handler_line > 65535) return 0;
            for (int i = 0; i < rb_event_handler_count; ++i)
                if (rb_event_handlers[i].code == event_code && rb_event_handlers[i].basic_line == handler_line) return 1;
            if (rb_event_handler_count >= RB_EVENT_MAX_HANDLERS) return 0;
            rb_event_handlers[rb_event_handler_count++] = (rb_event_registration){event_code, NULL, handler_line};
            return 1;
        }
        static int rb_event_unbind(int event_code) {
            if (event_code <= 0) return 0;
            int removed = 0;
            for (int i = 0; i < rb_event_handler_count;) {
                if (rb_event_handlers[i].code == event_code) {
                    rb_event_handlers[i] = rb_event_handlers[--rb_event_handler_count];
                    ++removed;
                } else ++i;
            }
            return removed;
        }
        static void rb_event_dispatch(int event_code) {
            for (int i = 0; i < rb_event_handler_count; ++i)
                if (rb_event_handlers[i].code == event_code && rb_event_handlers[i].callback) rb_event_handlers[i].callback();
        }
        static int rb_event_poll(void) { int code = rb_event_next(0); if (code) rb_event_dispatch(code); return code; }
        static int rb_event_wait(void) { int code = rb_event_next(1); if (code) rb_event_dispatch(code); return code; }
        static int rb_event_poll_line(void) {
            int code = rb_event_next(0);
            if (!code) return 0;
            rb_event_dispatch(code);
            for (int i = 0; i < rb_event_handler_count; ++i)
                if (rb_event_handlers[i].code == code && rb_event_handlers[i].basic_line) return rb_event_handlers[i].basic_line;
            return 0;
        }
        static int rb_event_wait_line(void) {
            int code = rb_event_next(1);
            if (!code) return 0;
            rb_event_dispatch(code);
            for (int i = 0; i < rb_event_handler_count; ++i)
                if (rb_event_handlers[i].code == code && rb_event_handlers[i].basic_line) return rb_event_handlers[i].basic_line;
            return 0;
        }
        static int rb_event_current_code(void) { return rb_event_code; }
        static int rb_event_current_key(void) { return rb_event_key; }
        static int rb_event_current_modifiers(void) { return rb_event_modifiers; }
        static int rb_event_current_mouse_x(void) { return rb_event_mouse_x; }
        static int rb_event_current_mouse_y(void) { return rb_event_mouse_y; }
        static int rb_event_current_mouse_buttons(void) { return rb_event_mouse_buttons; }
        static const char *rb_event_current_text(void) { return rb_event_text; }
        static int rb_event_quit_requested(void) { return rb_event_quit; }
        static int rb_event_shutdown(void) {
            if (rb_event_initialized) SDL_StopTextInput();
            rb_event_initialized = 0;
            rb_event_handler_count = 0;
            rb_graphics_close();
            return 1;
        }
        """;
}
