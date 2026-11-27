namespace RuntimeCore.NetworkEvent;

public sealed class NetworkEventRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_network_event_watch", "rb_network_event_bind", "rb_network_event_bind_line", "rb_network_event_unbind",
        "rb_network_event_poll", "rb_network_event_poll_line", "rb_network_event_current_code", "rb_network_event_current_client", "rb_network_event_current_text"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "network-event", "Network Event", "Poll nonblocking TCP server listeners and dispatch connected, data, and disconnected events on the calling thread.", ["network"], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBasicBindings() => CreateBinding("basic", [
        "NETEVENTWATCH", "NETEVENTBIND", "NETEVENTBINDCALLBACK", "NETEVENTUNBIND", "NETEVENTPOLL", "NETEVENTPOLLCALLBACK",
        "NETEVENTCURRENTCODE", "NETEVENTCLIENT", "NETEVENTTEXT$"]);
    private static RuntimeLanguageBinding DefineCBindings() => CreateBinding("c", [
        "rb_network_event_watch", "rb_network_event_bind", "rb_network_event_bind_line", "rb_network_event_unbind",
        "rb_network_event_poll", "rb_network_event_poll_line", "rb_network_event_current_code", "rb_network_event_current_client", "rb_network_event_current_text"]);
    private static RuntimeLanguageBinding DefinePascalBindings() => CreateBinding("pascal", [
        "NetworkEventWatch", "NetworkEventBind", "NetworkEventBindLine", "NetworkEventUnbind", "NetworkEventPoll", "NetworkEventPollLine",
        "NetworkEventCurrentCode", "NetworkEventClient", "NetworkEventText"]);

    private static RuntimeLanguageBinding CreateBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "Integer";
        string text = languageId == "c" ? "const char *" : "String";
        string handler = languageId switch { "basic" => "Integer (BASIC line number)", "c" => "void (*)(void)", _ => "Procedure" };
        string lineHandler = languageId == "c" ? "int" : "Integer";
        string pollName = languageId == "basic" ? Functions[5] : Functions[4];
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("listener", integer)], integer, "Register a TCP listener returned by NetListen for event polling.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("eventCode", integer), new("handler", handler)], integer, "Bind an event code to a callback (or BASIC GOSUB line).", languageId == "basic" ? Functions[2] : Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], languageId == "basic" ? [new("eventCode", integer)] : [new("eventCode", integer), new("handlerLine", lineHandler)], integer,
                languageId == "basic" ? "Register a no-op callback for this event code." : "Bind a numbered handler line to this event code.", languageId == "basic" ? Functions[1] : Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("eventCode", integer)], integer, "Remove handlers registered for this network event code.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [new("timeoutMilliseconds", integer)], integer, "Poll listeners and clients; returns the next event code, or a BASIC handler line where applicable.", pollName),
            new(RuntimeLanguageMemberKind.Function, names[5], [new("timeoutMilliseconds", integer)], integer, "Poll and dispatch callbacks, or return the next event code without waiting.", languageId == "basic" ? Functions[4] : Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [], integer, "Return the currently dispatched network event code.", Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [], integer, "Return the client connection handle associated with the current event.", Functions[7]),
            new(RuntimeLanguageMemberKind.Function, names[8], [], text, "Return the UTF-8 data received with the current data event.", Functions[8]),
            new(RuntimeLanguageMemberKind.Constant, "NETWORK_EVENT_CONNECTED", [], integer, "A client connected (1)."),
            new(RuntimeLanguageMemberKind.Constant, "NETWORK_EVENT_DATA", [], integer, "Data arrived from a client (2)."),
            new(RuntimeLanguageMemberKind.Constant, "NETWORK_EVENT_DISCONNECTED", [], integer, "A client disconnected (3).")
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stdint.h>
        #include <stdio.h>
        #include <string.h>
        #ifdef _WIN32
        #include <winsock2.h>
        #else
        #include <sys/select.h>
        #include <errno.h>
        #endif
        #define NETWORK_EVENT_CONNECTED 1
        #define NETWORK_EVENT_DATA 2
        #define NETWORK_EVENT_DISCONNECTED 3
        #define RB_NETWORK_EVENT_MAX_WATCHES 16
        #define RB_NETWORK_EVENT_MAX_HANDLERS 64
        typedef void (*rb_network_event_callback)(void);
        typedef struct { int code; rb_network_event_callback callback; int basic_line; } rb_network_event_handler;
        static int rb_network_event_watches[RB_NETWORK_EVENT_MAX_WATCHES];
        static int rb_network_event_watch_count;
        static int rb_network_event_clients[RB_NETWORK_MAX_CONNECTIONS];
        static int rb_network_event_client_count;
        static rb_network_event_handler rb_network_event_handlers[RB_NETWORK_EVENT_MAX_HANDLERS];
        static int rb_network_event_handler_count;
        static int rb_network_event_code;
        static int rb_network_event_client;
        static char rb_network_event_text[4096];
        static void rb_network_event_noop(void) { }
        static int rb_network_event_watch(int listener) {
            if (listener < 1 || listener > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[listener - 1].active || !rb_network_connections[listener - 1].is_listener) return 0;
            for (int i = 0; i < rb_network_event_watch_count; ++i) if (rb_network_event_watches[i] == listener) return 1;
            if (rb_network_event_watch_count >= RB_NETWORK_EVENT_MAX_WATCHES) return 0;
            rb_network_event_watches[rb_network_event_watch_count++] = listener; return 1;
        }
        static int rb_network_event_bind(int code, rb_network_event_callback callback) {
            if (code < NETWORK_EVENT_CONNECTED || code > NETWORK_EVENT_DISCONNECTED || !callback || rb_network_event_handler_count >= RB_NETWORK_EVENT_MAX_HANDLERS) return 0;
            rb_network_event_handlers[rb_network_event_handler_count++] = (rb_network_event_handler){code, callback, 0}; return 1;
        }
        static int rb_network_event_bind_line(int code, int line) {
            if (code < NETWORK_EVENT_CONNECTED || code > NETWORK_EVENT_DISCONNECTED || line < 1 || line > 65535 || rb_network_event_handler_count >= RB_NETWORK_EVENT_MAX_HANDLERS) return 0;
            rb_network_event_handlers[rb_network_event_handler_count++] = (rb_network_event_handler){code, NULL, line}; return 1;
        }
        static int rb_network_event_unbind(int code) {
            if (code < NETWORK_EVENT_CONNECTED || code > NETWORK_EVENT_DISCONNECTED) return 0;
            int removed = 0;
            for (int i = 0; i < rb_network_event_handler_count;) {
                if (rb_network_event_handlers[i].code == code) { rb_network_event_handlers[i] = rb_network_event_handlers[--rb_network_event_handler_count]; ++removed; }
                else ++i;
            }
            return removed;
        }
        static void rb_network_event_dispatch(int code) {
            for (int i = 0; i < rb_network_event_handler_count; ++i)
                if (rb_network_event_handlers[i].code == code && rb_network_event_handlers[i].callback) rb_network_event_handlers[i].callback();
        }
        static int rb_network_event_next(int timeout_ms, int line_mode) {
            if (timeout_ms < 0 || timeout_ms > 600000 || rb_network_event_watch_count == 0) return 0;
            fd_set readable; FD_ZERO(&readable);
        #ifdef _WIN32
            SOCKET max_socket = 0;
        #else
            int max_socket = -1;
        #endif
            for (int i = 0; i < rb_network_event_watch_count; ++i) {
                int handle = rb_network_event_watches[i]; if (handle < 1 || handle > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[handle - 1].active) continue;
                rb_network_socket socket_value = rb_network_connections[handle - 1].socket; FD_SET(socket_value, &readable);
        #ifndef _WIN32
                if (socket_value > max_socket) max_socket = socket_value;
        #endif
            }
            for (int i = 0; i < rb_network_event_client_count; ++i) {
                int handle = rb_network_event_clients[i]; if (handle < 1 || handle > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[handle - 1].active) continue;
                rb_network_socket socket_value = rb_network_connections[handle - 1].socket; FD_SET(socket_value, &readable);
        #ifndef _WIN32
                if (socket_value > max_socket) max_socket = socket_value;
        #endif
            }
            struct timeval timeout; timeout.tv_sec = timeout_ms / 1000; timeout.tv_usec = (timeout_ms % 1000) * 1000;
            int ready = select(
        #ifdef _WIN32
                0,
        #else
                max_socket + 1,
        #endif
                &readable, NULL, NULL, &timeout);
            if (ready <= 0) return 0;
            for (int i = 0; i < rb_network_event_watch_count; ++i) {
                int listener_handle = rb_network_event_watches[i];
                if (listener_handle < 1 || listener_handle > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[listener_handle - 1].active) continue;
                if (!FD_ISSET(rb_network_connections[listener_handle - 1].socket, &readable)) continue;
                int client_handle = rb_network_accept(listener_handle);
                if (client_handle) {
                    if (rb_network_event_client_count < RB_NETWORK_MAX_CONNECTIONS) rb_network_event_clients[rb_network_event_client_count++] = client_handle;
                    else rb_network_close(client_handle);
                    rb_network_event_code = NETWORK_EVENT_CONNECTED; rb_network_event_client = client_handle; rb_network_event_text[0] = '\0';
                    rb_network_event_dispatch(rb_network_event_code);
                    if (line_mode) { for (int j = 0; j < rb_network_event_handler_count; ++j) if (rb_network_event_handlers[j].code == rb_network_event_code && rb_network_event_handlers[j].basic_line) return rb_network_event_handlers[j].basic_line; return 0; }
                    return rb_network_event_code;
                }
            }
            for (int i = 0; i < rb_network_event_client_count; ++i) {
                int client_handle = rb_network_event_clients[i];
                if (client_handle < 1 || client_handle > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[client_handle - 1].active) continue;
                rb_network_socket socket_value = rb_network_connections[client_handle - 1].socket;
                if (!FD_ISSET(socket_value, &readable)) continue;
        #ifdef _WIN32
                int count = recv(socket_value, rb_network_event_text, (int)sizeof rb_network_event_text - 1, 0);
        #else
                ssize_t count = recv(socket_value, rb_network_event_text, sizeof rb_network_event_text - 1, 0);
        #endif
                if (count > 0) { rb_network_event_code = NETWORK_EVENT_DATA; rb_network_event_client = client_handle; rb_network_event_text[count] = '\0'; }
                else {
                    rb_network_event_code = NETWORK_EVENT_DISCONNECTED; rb_network_event_client = client_handle; rb_network_event_text[0] = '\0';
                    rb_network_close(client_handle); rb_network_event_clients[i] = rb_network_event_clients[--rb_network_event_client_count]; --i;
                }
                rb_network_event_dispatch(rb_network_event_code);
                if (line_mode) { for (int j = 0; j < rb_network_event_handler_count; ++j) if (rb_network_event_handlers[j].code == rb_network_event_code && rb_network_event_handlers[j].basic_line) return rb_network_event_handlers[j].basic_line; return 0; }
                return rb_network_event_code;
            }
            return 0;
        }
        static int rb_network_event_poll(int timeout_ms) { return rb_network_event_next(timeout_ms, 0); }
        static int rb_network_event_poll_line(int timeout_ms) { return rb_network_event_next(timeout_ms, 1); }
        static int rb_network_event_current_code(void) { return rb_network_event_code; }
        static int rb_network_event_current_client(void) { return rb_network_event_client; }
        static const char *rb_network_event_current_text(void) { return rb_network_event_text; }
        """;
}
