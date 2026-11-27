namespace RuntimeCore.Serial;

public sealed class SerialRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_serial_port_count", "rb_serial_port_name", "rb_serial_open", "rb_serial_set_timeout",
        "rb_serial_write", "rb_serial_read", "rb_serial_close", "rb_serial_last_error"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "serial", "Serial", "Detect local serial ports and exchange UTF-8 text with microcontrollers using configurable baud rates and bounded receive timeouts.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", [
        "SERIALPORTCOUNT", "SERIALPORT$", "SERIALOPEN", "SERIALTIMEOUT", "SERIALWRITE", "SERIALREAD$", "SERIALCLOSE", "SERIALERROR"]);
    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", Functions);
    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", [
        "SerialPortCount", "SerialPort", "SerialOpen", "SerialTimeout", "SerialWrite", "SerialRead", "SerialClose", "SerialError"]);

    private static RuntimeLanguageBinding FeatureBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "Integer";
        string text = languageId == "c" ? "const char *" : "String";
        string boolean = languageId == "c" ? "int" : "Boolean";
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [], integer, "Return the number of detected serial ports.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("index", integer)], text, "Return a serial port name by zero-based index, or an empty string.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("port", text), new("baudRate", integer)], integer, "Open a serial port as 8 data bits, no parity, one stop bit; return a handle or zero.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("connection", integer), new("timeoutMilliseconds", integer)], boolean, "Set receive timeout from 1 to 600000 milliseconds.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [new("connection", integer), new("text", text)], integer, "Write UTF-8 text and return bytes written.", Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [new("connection", integer), new("maximumBytes", integer), new("timeoutMilliseconds", integer)], text, "Read up to 4095 bytes of UTF-8 text, waiting no longer than the requested timeout.", Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [new("connection", integer)], boolean, "Close a serial connection and release its handle.", Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [], integer, "Return the last serial-port error code (zero means success).", Functions[7]),
            new(RuntimeLanguageMemberKind.Constant, "SERIAL_DEFAULT_BAUD", [], integer, "Common microcontroller baud rate (9600)."),
            new(RuntimeLanguageMemberKind.Constant, "SERIAL_FAST_BAUD", [], integer, "Common microcontroller baud rate (115200).")
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stdint.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #ifdef _WIN32
        #include <windows.h>
        #define RB_SERIAL_MAX_PORTS 128
        #define RB_SERIAL_MAX_CONNECTIONS 16
        typedef struct { HANDLE handle; int active; int timeout_ms; } rb_serial_connection;
        #else
        #include <dirent.h>
        #include <fcntl.h>
        #include <termios.h>
        #include <unistd.h>
        #include <errno.h>
        #include <sys/select.h>
        #include <sys/stat.h>
        #define RB_SERIAL_MAX_PORTS 128
        #define RB_SERIAL_MAX_CONNECTIONS 16
        typedef struct { int descriptor; int active; int timeout_ms; } rb_serial_connection;
        #endif
        #define SERIAL_DEFAULT_BAUD 9600
        #define SERIAL_FAST_BAUD 115200
        static char rb_serial_ports[RB_SERIAL_MAX_PORTS][256];
        static int rb_serial_ports_count;
        static rb_serial_connection rb_serial_connections[RB_SERIAL_MAX_CONNECTIONS];
        static char rb_serial_text[4096];
        static int rb_serial_error;
        #ifndef _WIN32
        static int rb_serial_port_compare(const void *left, const void *right) { return strcmp((const char *)left, (const char *)right); }
        static int rb_serial_is_port_name(const char *name) {
            return strncmp(name, "ttyS", 4) == 0 || strncmp(name, "ttyUSB", 6) == 0 || strncmp(name, "ttyACM", 6) == 0 ||
                strncmp(name, "ttyAMA", 6) == 0 || strncmp(name, "rfcomm", 6) == 0 || strncmp(name, "cu.", 3) == 0;
        }
        #endif
        static int rb_serial_refresh_ports(void) {
            rb_serial_ports_count = 0;
        #ifdef _WIN32
            char port_name[16], target[4096];
            for (int i = 1; i <= 256 && rb_serial_ports_count < RB_SERIAL_MAX_PORTS; ++i) {
                snprintf(port_name, sizeof port_name, "COM%d", i);
                if (QueryDosDeviceA(port_name, target, (DWORD)sizeof target)) snprintf(rb_serial_ports[rb_serial_ports_count++], sizeof rb_serial_ports[0], "%s", port_name);
            }
        #else
            DIR *directory = opendir("/dev"); if (!directory) { rb_serial_error = errno; return 0; }
            struct dirent *entry;
            while ((entry = readdir(directory)) != NULL && rb_serial_ports_count < RB_SERIAL_MAX_PORTS) if (rb_serial_is_port_name(entry->d_name)) {
                snprintf(rb_serial_ports[rb_serial_ports_count++], sizeof rb_serial_ports[0], "/dev/%s", entry->d_name);
            }
            closedir(directory); qsort(rb_serial_ports, (size_t)rb_serial_ports_count, sizeof rb_serial_ports[0], rb_serial_port_compare);
        #endif
            rb_serial_error = 0; return rb_serial_ports_count;
        }
        static int rb_serial_port_count(void) { return rb_serial_refresh_ports(); }
        static const char *rb_serial_port_name(int index) {
            rb_serial_refresh_ports(); return index >= 0 && index < rb_serial_ports_count ? rb_serial_ports[index] : "";
        }
        #ifndef _WIN32
        static speed_t rb_serial_baud(int baud) {
            switch (baud) {
                case 300: return B300; case 600: return B600; case 1200: return B1200; case 2400: return B2400; case 4800: return B4800;
                case 9600: return B9600; case 19200: return B19200; case 38400: return B38400; case 57600: return B57600; case 115200: return B115200;
        #ifdef B230400
                case 230400: return B230400;
        #endif
                default: return (speed_t)0;
            }
        }
        #endif
        static int rb_serial_open(const char *port, int baud) {
            if (!port || !port[0] || baud < 1) { rb_serial_error = -1; return 0; }
            int slot = -1; for (int i = 0; i < RB_SERIAL_MAX_CONNECTIONS; ++i) if (!rb_serial_connections[i].active) { slot = i; break; }
            if (slot < 0) { rb_serial_error = -2; return 0; }
        #ifdef _WIN32
            char path[512]; if (!strncmp(port, "COM", 3)) snprintf(path, sizeof path, "\\\\.\\%s", port); else snprintf(path, sizeof path, "%s", port);
            HANDLE device = CreateFileA(path, GENERIC_READ | GENERIC_WRITE, 0, NULL, OPEN_EXISTING, 0, NULL);
            if (device == INVALID_HANDLE_VALUE) { rb_serial_error = (int)GetLastError(); return 0; }
            DCB settings; memset(&settings, 0, sizeof settings); settings.DCBlength = sizeof settings;
            if (!GetCommState(device, &settings)) { rb_serial_error = (int)GetLastError(); CloseHandle(device); return 0; }
            settings.BaudRate = (DWORD)baud; settings.ByteSize = 8; settings.Parity = NOPARITY; settings.StopBits = ONESTOPBIT; settings.fBinary = TRUE;
            if (!SetCommState(device, &settings)) { rb_serial_error = (int)GetLastError(); CloseHandle(device); return 0; }
            rb_serial_connections[slot].handle = device;
        #else
            speed_t speed = rb_serial_baud(baud); if (!speed) { rb_serial_error = -3; return 0; }
            int descriptor = open(port, O_RDWR | O_NOCTTY | O_NONBLOCK);
            if (descriptor < 0) { rb_serial_error = errno; return 0; }
            struct termios settings; if (tcgetattr(descriptor, &settings) != 0) { rb_serial_error = errno; close(descriptor); return 0; }
            settings.c_iflag &= ~(IGNBRK | BRKINT | PARMRK | ISTRIP | INLCR | IGNCR | ICRNL | IXON);
            settings.c_oflag &= ~OPOST;
            settings.c_lflag &= ~(ECHO | ECHONL | ICANON | ISIG | IEXTEN);
            settings.c_cflag |= CLOCAL | CREAD; settings.c_cflag &= ~(PARENB | CSTOPB | CSIZE); settings.c_cflag |= CS8;
            if (cfsetispeed(&settings, speed) != 0 || cfsetospeed(&settings, speed) != 0 || tcsetattr(descriptor, TCSANOW, &settings) != 0) { rb_serial_error = errno; close(descriptor); return 0; }
            tcflush(descriptor, TCIOFLUSH); rb_serial_connections[slot].descriptor = descriptor;
        #endif
            rb_serial_connections[slot].active = 1; rb_serial_connections[slot].timeout_ms = 1000; rb_serial_error = 0; return slot + 1;
        }
        static int rb_serial_set_timeout(int handle, int timeout_ms) {
            if (handle < 1 || handle > RB_SERIAL_MAX_CONNECTIONS || !rb_serial_connections[handle - 1].active || timeout_ms < 1 || timeout_ms > 600000) { rb_serial_error = -1; return 0; }
            rb_serial_connections[handle - 1].timeout_ms = timeout_ms; rb_serial_error = 0; return 1;
        }
        static int rb_serial_write(int handle, const char *text) {
            if (handle < 1 || handle > RB_SERIAL_MAX_CONNECTIONS || !rb_serial_connections[handle - 1].active || !text) { rb_serial_error = -1; return 0; }
            size_t length = strlen(text); if (length > 1048576u) { rb_serial_error = -1; return 0; }
            size_t sent = 0;
            while (sent < length) {
        #ifdef _WIN32
                DWORD written = 0; DWORD chunk = (DWORD)(length - sent > 32767u ? 32767u : length - sent);
                if (!WriteFile(rb_serial_connections[handle - 1].handle, text + sent, chunk, &written, NULL) || written == 0) { rb_serial_error = (int)GetLastError(); return (int)sent; }
                sent += written;
        #else
                ssize_t written = write(rb_serial_connections[handle - 1].descriptor, text + sent, length - sent);
                if (written < 0 && errno == EINTR) continue;
                if (written <= 0) { rb_serial_error = errno; return (int)sent; }
                sent += (size_t)written;
        #endif
            }
            rb_serial_error = 0; return (int)sent;
        }
        static const char *rb_serial_read(int handle, int maximum_bytes, int timeout_ms) {
            rb_serial_text[0] = '\0';
            if (handle < 1 || handle > RB_SERIAL_MAX_CONNECTIONS || !rb_serial_connections[handle - 1].active || maximum_bytes < 1 || timeout_ms < 0 || timeout_ms > 600000) { rb_serial_error = -1; return rb_serial_text; }
            if (timeout_ms == 0) timeout_ms = rb_serial_connections[handle - 1].timeout_ms;
            if (maximum_bytes > (int)sizeof rb_serial_text - 1) maximum_bytes = (int)sizeof rb_serial_text - 1;
        #ifdef _WIN32
            COMMTIMEOUTS timeouts; memset(&timeouts, 0, sizeof timeouts); timeouts.ReadIntervalTimeout = MAXDWORD; timeouts.ReadTotalTimeoutConstant = (DWORD)timeout_ms;
            HANDLE device = rb_serial_connections[handle - 1].handle; if (!SetCommTimeouts(device, &timeouts)) { rb_serial_error = (int)GetLastError(); return rb_serial_text; }
            DWORD count = 0; if (!ReadFile(device, rb_serial_text, (DWORD)maximum_bytes, &count, NULL)) { rb_serial_error = (int)GetLastError(); return rb_serial_text; }
        #else
            int descriptor = rb_serial_connections[handle - 1].descriptor; fd_set read_set; FD_ZERO(&read_set); FD_SET(descriptor, &read_set);
            struct timeval timeout; timeout.tv_sec = timeout_ms / 1000; timeout.tv_usec = (timeout_ms % 1000) * 1000;
            int ready = select(descriptor + 1, &read_set, NULL, NULL, &timeout); if (ready <= 0) { rb_serial_error = ready == 0 ? 0 : errno; return rb_serial_text; }
            ssize_t count = read(descriptor, rb_serial_text, (size_t)maximum_bytes); if (count < 0) { rb_serial_error = errno; return rb_serial_text; }
        #endif
            rb_serial_text[count] = '\0'; rb_serial_error = 0; return rb_serial_text;
        }
        static int rb_serial_close(int handle) {
            if (handle < 1 || handle > RB_SERIAL_MAX_CONNECTIONS || !rb_serial_connections[handle - 1].active) { rb_serial_error = -1; return 0; }
        #ifdef _WIN32
            if (!CloseHandle(rb_serial_connections[handle - 1].handle)) { rb_serial_error = (int)GetLastError(); return 0; }
        #else
            if (close(rb_serial_connections[handle - 1].descriptor) != 0) { rb_serial_error = errno; return 0; }
        #endif
            memset(&rb_serial_connections[handle - 1], 0, sizeof(rb_serial_connection)); rb_serial_error = 0; return 1;
        }
        static int rb_serial_last_error(void) { return rb_serial_error; }
        """;
}
