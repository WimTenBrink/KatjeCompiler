namespace RuntimeCore.SysInfo;

public sealed class SysInfoRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_sysinfo_os_name", "rb_sysinfo_os_version", "rb_sysinfo_host_name", "rb_sysinfo_cpu_count",
        "rb_sysinfo_total_memory", "rb_sysinfo_available_memory", "rb_sysinfo_network_count", "rb_sysinfo_network_name",
        "rb_sysinfo_network_address", "rb_sysinfo_disk_count", "rb_sysinfo_disk_root", "rb_sysinfo_disk_total_bytes", "rb_sysinfo_disk_free_bytes"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "sysinfo", "System Information", "Read-only operating-system, memory, processor, network-interface, and mounted-disk information.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", [
        "SYSINFOOS$", "SYSINFOOSVERSION$", "SYSINFOHOSTNAME$", "SYSINFOCPUCOUNT", "SYSINFOTOTALMEMORY", "SYSINFOAVAILABLEMEMORY",
        "SYSINFONETWORKCOUNT", "SYSINFONETWORKNAME$", "SYSINFONETWORKADDRESS$", "SYSINFODISKCOUNT", "SYSINFODISKROOT$",
        "SYSINFODISKTOTALBYTES", "SYSINFODISKFREEBYTES"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", [
        "SysInfoOS", "SysInfoOSVersion", "SysInfoHostName", "SysInfoCpuCount", "SysInfoTotalMemory", "SysInfoAvailableMemory",
        "SysInfoNetworkCount", "SysInfoNetworkName", "SysInfoNetworkAddress", "SysInfoDiskCount", "SysInfoDiskRoot",
        "SysInfoDiskTotalBytes", "SysInfoDiskFreeBytes"]);

    private static RuntimeLanguageBinding FeatureBinding(string languageId, IReadOnlyList<string> names)
    {
        string number = languageId == "c" ? "double" : "Double";
        string integer = languageId == "c" ? "int" : "Integer";
        string text = languageId == "c" ? "const char *" : "String";
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [], text, "Return a short operating-system name (Windows or Linux).", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [], text, "Return the operating-system version or release string.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [], text, "Return the local host name.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [], integer, "Return the number of logical processors.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [], number, "Return total physical memory in bytes.", Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [], number, "Return available physical memory in bytes.", Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [], integer, "Return the number of IPv4 network-interface entries.", Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [new("index", integer)], text, "Return an IPv4 interface name by zero-based index, or an empty string.", Functions[7]),
            new(RuntimeLanguageMemberKind.Function, names[8], [new("index", integer)], text, "Return an IPv4 address by zero-based interface index, or an empty string.", Functions[8]),
            new(RuntimeLanguageMemberKind.Function, names[9], [], integer, "Return the number of available disk roots (Windows drives or Linux root).", Functions[9]),
            new(RuntimeLanguageMemberKind.Function, names[10], [new("index", integer)], text, "Return a disk root by zero-based index, or an empty string.", Functions[10]),
            new(RuntimeLanguageMemberKind.Function, names[11], [new("index", integer)], number, "Return total bytes on a disk root, or zero when unavailable.", Functions[11]),
            new(RuntimeLanguageMemberKind.Function, names[12], [new("index", integer)], number, "Return free bytes on a disk root, or zero when unavailable.", Functions[12])
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stdint.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #ifdef _WIN32
        #define WIN32_LEAN_AND_MEAN
        #include <winsock2.h>
        #include <ws2tcpip.h>
        #include <windows.h>
        #include <iphlpapi.h>
        #pragma comment(lib, "iphlpapi.lib")
        #else
        #include <unistd.h>
        #include <sys/utsname.h>
        #include <sys/sysinfo.h>
        #include <sys/statvfs.h>
        #include <ifaddrs.h>
        #include <net/if.h>
        #include <arpa/inet.h>
        #endif
        static char rb_sysinfo_text[1024];
        static const char *rb_sysinfo_os_name(void) {
        #ifdef _WIN32
            return "Windows";
        #else
            return "Linux";
        #endif
        }
        static const char *rb_sysinfo_os_version(void) {
        #ifdef _WIN32
            typedef LONG (WINAPI *rb_rtl_get_version)(OSVERSIONINFOEXW *);
            HMODULE module = GetModuleHandleA("ntdll.dll");
            rb_rtl_get_version get_version = module ? (rb_rtl_get_version)GetProcAddress(module, "RtlGetVersion") : NULL;
            OSVERSIONINFOEXW info; memset(&info, 0, sizeof info); info.dwOSVersionInfoSize = sizeof info;
            if (!get_version || get_version(&info) != 0) return "Windows";
            snprintf(rb_sysinfo_text, sizeof rb_sysinfo_text, "%lu.%lu build %lu", (unsigned long)info.dwMajorVersion, (unsigned long)info.dwMinorVersion, (unsigned long)info.dwBuildNumber);
        #else
            struct utsname info; if (uname(&info) != 0) return "Linux";
            snprintf(rb_sysinfo_text, sizeof rb_sysinfo_text, "%s %s", info.sysname, info.release);
        #endif
            return rb_sysinfo_text;
        }
        static const char *rb_sysinfo_host_name(void) {
        #ifdef _WIN32
            DWORD length = sizeof rb_sysinfo_text; if (!GetComputerNameA(rb_sysinfo_text, &length)) rb_sysinfo_text[0] = '\0';
        #else
            if (gethostname(rb_sysinfo_text, sizeof rb_sysinfo_text) != 0) rb_sysinfo_text[0] = '\0';
            rb_sysinfo_text[sizeof rb_sysinfo_text - 1] = '\0';
        #endif
            return rb_sysinfo_text;
        }
        static int rb_sysinfo_cpu_count(void) {
        #ifdef _WIN32
            SYSTEM_INFO info; GetSystemInfo(&info); return (int)info.dwNumberOfProcessors;
        #else
            long count = sysconf(_SC_NPROCESSORS_ONLN); return count > 0 && count < 2147483647L ? (int)count : 0;
        #endif
        }
        static double rb_sysinfo_total_memory(void) {
        #ifdef _WIN32
            MEMORYSTATUSEX info; memset(&info, 0, sizeof info); info.dwLength = sizeof info; return GlobalMemoryStatusEx(&info) ? (double)info.ullTotalPhys : 0.0;
        #else
            struct sysinfo info; return sysinfo(&info) == 0 ? (double)info.totalram * (double)info.mem_unit : 0.0;
        #endif
        }
        static double rb_sysinfo_available_memory(void) {
        #ifdef _WIN32
            MEMORYSTATUSEX info; memset(&info, 0, sizeof info); info.dwLength = sizeof info; return GlobalMemoryStatusEx(&info) ? (double)info.ullAvailPhys : 0.0;
        #else
            FILE *file = fopen("/proc/meminfo", "r");
            if (file) {
                char line[256]; unsigned long long available_kb = 0;
                while (fgets(line, sizeof line, file)) if (sscanf(line, "MemAvailable: %llu kB", &available_kb) == 1) { fclose(file); return (double)available_kb * 1024.0; }
                fclose(file);
            }
            struct sysinfo info; return sysinfo(&info) == 0 ? (double)(info.freeram + info.bufferram) * (double)info.mem_unit : 0.0;
        #endif
        }
        static int rb_sysinfo_network_count(void) {
        #ifdef _WIN32
            ULONG size = 0; GetAdaptersAddresses(AF_INET, GAA_FLAG_SKIP_ANYCAST | GAA_FLAG_SKIP_MULTICAST | GAA_FLAG_SKIP_DNS_SERVER, NULL, NULL, &size);
            IP_ADAPTER_ADDRESSES *list = (IP_ADAPTER_ADDRESSES *)malloc(size); if (!list) return 0;
            int count = 0; if (GetAdaptersAddresses(AF_INET, GAA_FLAG_SKIP_ANYCAST | GAA_FLAG_SKIP_MULTICAST | GAA_FLAG_SKIP_DNS_SERVER, NULL, list, &size) == NO_ERROR)
                for (IP_ADAPTER_ADDRESSES *item = list; item; item = item->Next) if (item->OperStatus == IfOperStatusUp && item->FirstUnicastAddress) ++count;
            free(list); return count;
        #else
            struct ifaddrs *list = NULL; if (getifaddrs(&list) != 0) return 0; int count = 0;
            for (struct ifaddrs *item = list; item; item = item->ifa_next) if (item->ifa_addr && item->ifa_addr->sa_family == AF_INET && (item->ifa_flags & IFF_UP)) ++count;
            freeifaddrs(list); return count;
        #endif
        }
        static const char *rb_sysinfo_network_field(int index, int want_address) {
            if (index < 0) return "";
        #ifdef _WIN32
            ULONG size = 0; GetAdaptersAddresses(AF_INET, GAA_FLAG_SKIP_ANYCAST | GAA_FLAG_SKIP_MULTICAST | GAA_FLAG_SKIP_DNS_SERVER, NULL, NULL, &size);
            IP_ADAPTER_ADDRESSES *list = (IP_ADAPTER_ADDRESSES *)malloc(size); if (!list) return "";
            int current = 0; rb_sysinfo_text[0] = '\0';
            if (GetAdaptersAddresses(AF_INET, GAA_FLAG_SKIP_ANYCAST | GAA_FLAG_SKIP_MULTICAST | GAA_FLAG_SKIP_DNS_SERVER, NULL, list, &size) == NO_ERROR)
                for (IP_ADAPTER_ADDRESSES *item = list; item; item = item->Next) if (item->OperStatus == IfOperStatusUp && item->FirstUnicastAddress) {
                    if (current++ != index) continue;
                    if (!want_address) snprintf(rb_sysinfo_text, sizeof rb_sysinfo_text, "%s", item->AdapterName);
                    else { struct sockaddr_in *address = (struct sockaddr_in *)item->FirstUnicastAddress->Address.lpSockaddr; if (!inet_ntop(AF_INET, &address->sin_addr, rb_sysinfo_text, sizeof rb_sysinfo_text)) rb_sysinfo_text[0] = '\0'; }
                    break;
                }
            free(list);
        #else
            struct ifaddrs *list = NULL; if (getifaddrs(&list) != 0) return ""; int current = 0; rb_sysinfo_text[0] = '\0';
            for (struct ifaddrs *item = list; item; item = item->ifa_next) if (item->ifa_addr && item->ifa_addr->sa_family == AF_INET && (item->ifa_flags & IFF_UP)) {
                if (current++ != index) continue;
                if (!want_address) snprintf(rb_sysinfo_text, sizeof rb_sysinfo_text, "%s", item->ifa_name);
                else if (!inet_ntop(AF_INET, &((struct sockaddr_in *)item->ifa_addr)->sin_addr, rb_sysinfo_text, sizeof rb_sysinfo_text)) rb_sysinfo_text[0] = '\0';
                break;
            }
            freeifaddrs(list);
        #endif
            return rb_sysinfo_text;
        }
        static const char *rb_sysinfo_network_name(int index) { return rb_sysinfo_network_field(index, 0); }
        static const char *rb_sysinfo_network_address(int index) { return rb_sysinfo_network_field(index, 1); }
        static int rb_sysinfo_disk_count(void) {
        #ifdef _WIN32
            DWORD mask = GetLogicalDrives(); int count = 0; for (int i = 0; i < 26; ++i) if (mask & (1u << i)) ++count; return count;
        #else
            return 1;
        #endif
        }
        static const char *rb_sysinfo_disk_root(int index) {
        #ifdef _WIN32
            DWORD mask = GetLogicalDrives(); if (index < 0) return "";
            for (int i = 0; i < 26; ++i) if (mask & (1u << i)) { if (index-- == 0) { rb_sysinfo_text[0] = (char)('A' + i); rb_sysinfo_text[1] = ':'; rb_sysinfo_text[2] = '\\'; rb_sysinfo_text[3] = '\0'; return rb_sysinfo_text; } }
            return "";
        #else
            return index == 0 ? "/" : "";
        #endif
        }
        static double rb_sysinfo_disk_total_bytes(int index) {
            const char *root = rb_sysinfo_disk_root(index); if (!root[0]) return 0.0;
        #ifdef _WIN32
            ULARGE_INTEGER available, total, free_bytes; return GetDiskFreeSpaceExA(root, &available, &total, &free_bytes) ? (double)total.QuadPart : 0.0;
        #else
            struct statvfs info; return statvfs(root, &info) == 0 ? (double)info.f_blocks * (double)info.f_frsize : 0.0;
        #endif
        }
        static double rb_sysinfo_disk_free_bytes(int index) {
            const char *root = rb_sysinfo_disk_root(index); if (!root[0]) return 0.0;
        #ifdef _WIN32
            ULARGE_INTEGER available, total, free_bytes; return GetDiskFreeSpaceExA(root, &available, &total, &free_bytes) ? (double)free_bytes.QuadPart : 0.0;
        #else
            struct statvfs info; return statvfs(root, &info) == 0 ? (double)info.f_bavail * (double)info.f_frsize : 0.0;
        #endif
        }
        """;
}
