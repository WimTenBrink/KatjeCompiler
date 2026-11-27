namespace RuntimeCore.SerialEvent;

public sealed class SerialEventRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_serial_event_bind", "rb_serial_event_unbind", "rb_serial_event_poll",
        "rb_serial_event_current_handle", "rb_serial_event_current_text"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "serial-event", "Serial Event", "Poll an open serial handle for incoming UTF-8 data and dispatch the data callback on the polling thread.", ["serial"], Functions,
        SupportedLanguageIds: ["c", "pascal"]);

    private static RuntimeLanguageBinding DefineCBindings() => CreateBinding("c", Functions);
    private static RuntimeLanguageBinding DefinePascalBindings() => CreateBinding("pascal", [
        "SerialEventBind", "SerialEventUnbind", "SerialEventPoll", "SerialEventCurrentHandle", "SerialEventText"]);

    private static RuntimeLanguageBinding CreateBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "Integer";
        string text = languageId == "c" ? "const char *" : "String";
        string handler = languageId == "c" ? "void (*)(void)" : "Procedure";
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("handler", handler)], integer, "Register a parameterless callback for incoming serial data.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [], integer, "Remove the currently registered serial data handler.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("connection", integer), new("timeoutMilliseconds", integer)], integer, "Wait up to the timeout for incoming data; dispatch one callback and return 1, or return 0 when no data arrives.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [], integer, "Return the serial connection handle associated with the current callback.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [], text, "Return the incoming UTF-8 text chunk associated with the current callback.", Functions[4]),
            new(RuntimeLanguageMemberKind.Constant, "SERIAL_EVENT_DATA", [], integer, "Incoming serial data (1).")
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <string.h>
        #define SERIAL_EVENT_DATA 1
        typedef void (*rb_serial_event_callback)(void);
        static rb_serial_event_callback rb_serial_event_handler;
        static int rb_serial_event_handle;
        static char rb_serial_event_text[4096];
        static int rb_serial_event_bind(rb_serial_event_callback callback) {
            if (!callback) return 0; rb_serial_event_handler = callback; return 1;
        }
        static int rb_serial_event_unbind(void) { rb_serial_event_handler = NULL; return 1; }
        static int rb_serial_event_poll(int handle, int timeout_ms) {
            const char *incoming = rb_serial_read(handle, (int)sizeof rb_serial_event_text - 1, timeout_ms);
            size_t length = incoming ? strlen(incoming) : 0;
            if (!length) return 0;
            if (length >= sizeof rb_serial_event_text) length = sizeof rb_serial_event_text - 1;
            memcpy(rb_serial_event_text, incoming, length); rb_serial_event_text[length] = '\0'; rb_serial_event_handle = handle;
            if (rb_serial_event_handler) rb_serial_event_handler();
            return 1;
        }
        static int rb_serial_event_current_handle(void) { return rb_serial_event_handle; }
        static const char *rb_serial_event_current_text(void) { return rb_serial_event_text; }
        """;
}
