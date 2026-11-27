namespace RuntimeCore.Network;

public sealed class NetworkRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_network_open", "rb_network_listen", "rb_network_accept", "rb_network_set_timeout", "rb_network_write", "rb_network_read", "rb_network_close", "rb_network_last_error"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "network", "Network", "Bounded-handle TCP and UDP client sockets with text send/receive, per-operation I/O timeouts, and portable error reporting.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", ["NETOPEN", "NETLISTEN", "NETACCEPT", "NETTIMEOUT", "NETWRITE", "NETREAD$", "NETCLOSE", "NETERROR"]);
    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", Functions);
    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", ["NetOpen", "NetListen", "NetAccept", "NetTimeout", "NetWrite", "NetRead", "NetClose", "NetError"]);

    private static RuntimeLanguageBinding FeatureBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "Integer";
        string text = languageId == "c" ? "const char *" : "String";
        string boolean = languageId == "c" ? "int" : "Boolean";
        RuntimeLanguageMember[] members = [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("host", text), new("port", integer), new("protocol", integer)], integer, "Open a TCP (1) or UDP (2) client connection; return a handle or zero.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("port", integer)], integer, "Listen for incoming TCP clients on all local interfaces; return a nonblocking listener handle or zero.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("listener", integer)], integer, "Accept one pending client without blocking; return its connection handle or zero when none is waiting.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("connection", integer), new("timeoutMilliseconds", integer)], boolean, "Set send/receive timeout from 1 to 600000 milliseconds.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [new("connection", integer), new("text", text)], integer, "Send UTF-8 text and return bytes sent; use NetError after zero/failure.", Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [new("connection", integer), new("maximumBytes", integer)], text, "Receive up to 4095 bytes of UTF-8 text; returns an empty string on timeout, close, or failure.", Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [new("connection", integer)], boolean, "Close a client or listener handle.", Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [], integer, "Return the last socket error code for the current platform (zero means success).", Functions[7]),
            new(RuntimeLanguageMemberKind.Constant, "NETWORK_TCP", [], integer, "TCP stream protocol (1)."),
            new(RuntimeLanguageMemberKind.Constant, "NETWORK_UDP", [], integer, "UDP datagram protocol (2).")
        ];
        return new RuntimeLanguageBinding(languageId, [], members);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #ifndef _WIN32
        #define _GNU_SOURCE
        #endif
        #include <stdint.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #ifdef _WIN32
        #define WIN32_LEAN_AND_MEAN
        #include <winsock2.h>
        #include <ws2tcpip.h>
        #pragma comment(lib, "Ws2_32.lib")
        typedef SOCKET rb_network_socket;
        typedef int rb_network_socklen;
        #define RB_NETWORK_INVALID_SOCKET INVALID_SOCKET
        #define rb_network_close_socket closesocket
        #else
        #include <sys/types.h>
        #include <sys/socket.h>
        #include <sys/time.h>
        #include <fcntl.h>
        #include <netdb.h>
        #include <unistd.h>
        #include <errno.h>
        #ifndef MSG_NOSIGNAL
        #define MSG_NOSIGNAL 0
        #endif
        typedef int rb_network_socket;
        typedef socklen_t rb_network_socklen;
        #define RB_NETWORK_INVALID_SOCKET (-1)
        #define rb_network_close_socket close
        #endif
        #define RB_NETWORK_MAX_CONNECTIONS 16
        #define NETWORK_TCP 1
        #define NETWORK_UDP 2
        typedef struct { rb_network_socket socket; int active; int timeout_ms; int is_listener; } rb_network_connection;
        static rb_network_connection rb_network_connections[RB_NETWORK_MAX_CONNECTIONS];
        static char rb_network_text[4096];
        static int rb_network_error;
        #ifdef _WIN32
        static int rb_network_started;
        #endif
        static int rb_network_start(void) {
        #ifdef _WIN32
            if (rb_network_started) return 1;
            WSADATA data; int status = WSAStartup(MAKEWORD(2, 2), &data); if (status != 0) { rb_network_error = status; return 0; } rb_network_started = 1;
        #endif
            return 1;
        }
        static int rb_network_set_nonblocking(rb_network_socket socket_value) {
        #ifdef _WIN32
            u_long enabled = 1; if (ioctlsocket(socket_value, FIONBIO, &enabled) != 0) { rb_network_error = WSAGetLastError(); return 0; }
        #else
            int flags = fcntl(socket_value, F_GETFL, 0); if (flags < 0 || fcntl(socket_value, F_SETFL, flags | O_NONBLOCK) != 0) { rb_network_error = errno; return 0; }
        #endif
            return 1;
        }
        static int rb_network_set_blocking(rb_network_socket socket_value) {
        #ifdef _WIN32
            u_long disabled = 0; if (ioctlsocket(socket_value, FIONBIO, &disabled) != 0) { rb_network_error = WSAGetLastError(); return 0; }
        #else
            int flags = fcntl(socket_value, F_GETFL, 0); if (flags < 0 || fcntl(socket_value, F_SETFL, flags & ~O_NONBLOCK) != 0) { rb_network_error = errno; return 0; }
        #endif
            return 1;
        }
        static int rb_network_set_socket_timeout(rb_network_socket socket_value, int timeout_ms) {
        #ifdef _WIN32
            DWORD timeout = (DWORD)timeout_ms;
            if (setsockopt(socket_value, SOL_SOCKET, SO_RCVTIMEO, (const char *)&timeout, (int)sizeof timeout) != 0 ||
                setsockopt(socket_value, SOL_SOCKET, SO_SNDTIMEO, (const char *)&timeout, (int)sizeof timeout) != 0) { rb_network_error = WSAGetLastError(); return 0; }
        #else
            struct timeval timeout; timeout.tv_sec = timeout_ms / 1000; timeout.tv_usec = (timeout_ms % 1000) * 1000;
            if (setsockopt(socket_value, SOL_SOCKET, SO_RCVTIMEO, &timeout, sizeof timeout) != 0 ||
                setsockopt(socket_value, SOL_SOCKET, SO_SNDTIMEO, &timeout, sizeof timeout) != 0) { rb_network_error = errno; return 0; }
        #endif
            return 1;
        }
        static int rb_network_open(const char *host, int port, int protocol) {
            if (!host || !host[0] || port < 1 || port > 65535 || (protocol != NETWORK_TCP && protocol != NETWORK_UDP)) { rb_network_error = -1; return 0; }
            int slot = -1; for (int i = 0; i < RB_NETWORK_MAX_CONNECTIONS; ++i) if (!rb_network_connections[i].active) { slot = i; break; } if (slot < 0) { rb_network_error = -2; return 0; }
            if (!rb_network_start()) return 0;
            char service[16]; snprintf(service, sizeof service, "%d", port); struct addrinfo hints; memset(&hints, 0, sizeof hints); hints.ai_family = AF_UNSPEC; hints.ai_socktype = protocol == NETWORK_TCP ? SOCK_STREAM : SOCK_DGRAM; hints.ai_protocol = protocol == NETWORK_TCP ? IPPROTO_TCP : IPPROTO_UDP;
            struct addrinfo *addresses = NULL; int status = getaddrinfo(host, service, &hints, &addresses); if (status != 0) { rb_network_error = status; return 0; }
            rb_network_socket connected = RB_NETWORK_INVALID_SOCKET;
            for (struct addrinfo *item = addresses; item; item = item->ai_next) {
                rb_network_socket candidate = socket(item->ai_family, item->ai_socktype, item->ai_protocol); if (candidate == RB_NETWORK_INVALID_SOCKET) continue;
                if (!rb_network_set_socket_timeout(candidate, 5000)) { rb_network_close_socket(candidate); continue; }
                if (connect(candidate, item->ai_addr, (rb_network_socklen)item->ai_addrlen) == 0) { connected = candidate; break; }
        #ifdef _WIN32
                rb_network_error = WSAGetLastError();
        #else
                rb_network_error = errno;
        #endif
                rb_network_close_socket(candidate);
            }
            freeaddrinfo(addresses); if (connected == RB_NETWORK_INVALID_SOCKET) return 0;
            rb_network_connections[slot].socket = connected; rb_network_connections[slot].active = 1; rb_network_connections[slot].timeout_ms = 5000; rb_network_error = 0; return slot + 1;
        }
        static int rb_network_listen(int port) {
            if (port < 1 || port > 65535) { rb_network_error = -1; return 0; }
            int slot = -1; for (int i = 0; i < RB_NETWORK_MAX_CONNECTIONS; ++i) if (!rb_network_connections[i].active) { slot = i; break; }
            if (slot < 0) { rb_network_error = -2; return 0; }
            if (!rb_network_start()) return 0;
            char service[16]; snprintf(service, sizeof service, "%d", port);
            struct addrinfo hints; memset(&hints, 0, sizeof hints); hints.ai_family = AF_UNSPEC; hints.ai_socktype = SOCK_STREAM; hints.ai_protocol = IPPROTO_TCP; hints.ai_flags = AI_PASSIVE;
            struct addrinfo *addresses = NULL; int status = getaddrinfo(NULL, service, &hints, &addresses); if (status != 0) { rb_network_error = status; return 0; }
            rb_network_socket listener = RB_NETWORK_INVALID_SOCKET;
            for (struct addrinfo *item = addresses; item; item = item->ai_next) {
                rb_network_socket candidate = socket(item->ai_family, item->ai_socktype, item->ai_protocol); if (candidate == RB_NETWORK_INVALID_SOCKET) continue;
                int reuse = 1;
        #ifdef _WIN32
                setsockopt(candidate, SOL_SOCKET, SO_REUSEADDR, (const char *)&reuse, (int)sizeof reuse);
        #else
                setsockopt(candidate, SOL_SOCKET, SO_REUSEADDR, &reuse, sizeof reuse);
        #endif
                if (bind(candidate, item->ai_addr, (rb_network_socklen)item->ai_addrlen) == 0 && listen(candidate, 16) == 0 && rb_network_set_nonblocking(candidate)) { listener = candidate; break; }
        #ifdef _WIN32
                rb_network_error = WSAGetLastError();
        #else
                rb_network_error = errno;
        #endif
                rb_network_close_socket(candidate);
            }
            freeaddrinfo(addresses); if (listener == RB_NETWORK_INVALID_SOCKET) return 0;
            rb_network_connections[slot].socket = listener; rb_network_connections[slot].active = 1; rb_network_connections[slot].timeout_ms = 5000;
            rb_network_connections[slot].is_listener = 1; rb_network_error = 0; return slot + 1;
        }
        static int rb_network_accept(int handle) {
            if (handle < 1 || handle > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[handle - 1].active || !rb_network_connections[handle - 1].is_listener) { rb_network_error = -1; return 0; }
            int slot = -1; for (int i = 0; i < RB_NETWORK_MAX_CONNECTIONS; ++i) if (!rb_network_connections[i].active) { slot = i; break; }
            if (slot < 0) { rb_network_error = -2; return 0; }
            rb_network_socket client = accept(rb_network_connections[handle - 1].socket, NULL, NULL);
            if (client == RB_NETWORK_INVALID_SOCKET) {
        #ifdef _WIN32
                int error = WSAGetLastError(); if (error == WSAEWOULDBLOCK) { rb_network_error = 0; return 0; } rb_network_error = error;
        #else
                if (errno == EAGAIN || errno == EWOULDBLOCK || errno == EINTR) { rb_network_error = 0; return 0; } rb_network_error = errno;
        #endif
                return 0;
            }
            if (!rb_network_set_blocking(client) || !rb_network_set_socket_timeout(client, 5000)) { rb_network_close_socket(client); return 0; }
            rb_network_connections[slot].socket = client; rb_network_connections[slot].active = 1; rb_network_connections[slot].timeout_ms = 5000;
            rb_network_error = 0; return slot + 1;
        }
        static int rb_network_set_timeout(int handle, int timeout_ms) {
            if (handle < 1 || handle > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[handle - 1].active || timeout_ms < 1 || timeout_ms > 600000) { rb_network_error = -1; return 0; }
            rb_network_connection *connection = &rb_network_connections[handle - 1]; if (connection->is_listener || !rb_network_set_socket_timeout(connection->socket, timeout_ms)) return 0;
            connection->timeout_ms = timeout_ms; rb_network_error = 0; return 1;
        }
        static int rb_network_write(int handle, const char *text) {
            if (handle < 1 || handle > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[handle - 1].active || !text) { rb_network_error = -1; return 0; }
            rb_network_connection *connection = &rb_network_connections[handle - 1]; if (connection->is_listener || !rb_network_set_socket_timeout(connection->socket, connection->timeout_ms)) return 0;
            size_t length = strlen(text); if (length > 1048576u) { rb_network_error = -1; return 0; }
            size_t sent = 0; while (sent < length) {
        #ifdef _WIN32
                int count = send(connection->socket, text + sent, (int)(length - sent > 32767u ? 32767u : length - sent), 0);
        #else
                ssize_t count = send(connection->socket, text + sent, length - sent, MSG_NOSIGNAL);
        #endif
                if (count <= 0) {
        #ifdef _WIN32
                    rb_network_error = WSAGetLastError();
        #else
                    rb_network_error = errno;
        #endif
                    return (int)sent;
                }
                sent += (size_t)count;
            }
            rb_network_error = 0; return (int)sent;
        }
        static const char *rb_network_read(int handle, int maximum_bytes) {
            rb_network_text[0] = '\0';
            if (handle < 1 || handle > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[handle - 1].active || maximum_bytes < 1) { rb_network_error = -1; return rb_network_text; }
            if (maximum_bytes > (int)sizeof rb_network_text - 1) maximum_bytes = (int)sizeof rb_network_text - 1;
            rb_network_connection *connection = &rb_network_connections[handle - 1]; if (connection->is_listener || !rb_network_set_socket_timeout(connection->socket, connection->timeout_ms)) return rb_network_text;
        #ifdef _WIN32
            int count = recv(connection->socket, rb_network_text, maximum_bytes, 0);
        #else
            ssize_t count = recv(connection->socket, rb_network_text, (size_t)maximum_bytes, 0);
        #endif
            if (count < 0) {
        #ifdef _WIN32
                rb_network_error = WSAGetLastError();
        #else
                rb_network_error = errno;
        #endif
                return rb_network_text;
            }
            rb_network_text[count] = '\0'; rb_network_error = 0; return rb_network_text;
        }
        static int rb_network_close(int handle) {
            if (handle < 1 || handle > RB_NETWORK_MAX_CONNECTIONS || !rb_network_connections[handle - 1].active) { rb_network_error = -1; return 0; }
            rb_network_close_socket(rb_network_connections[handle - 1].socket); memset(&rb_network_connections[handle - 1], 0, sizeof(rb_network_connection)); rb_network_error = 0; return 1;
        }
        static int rb_network_last_error(void) { return rb_network_error; }
        """;
}
