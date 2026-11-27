namespace RuntimeCore.Disk;

public sealed class DiskRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_disk_root_count", "rb_disk_root_at", "rb_disk_find_first", "rb_disk_find_next", "rb_disk_find_name",
        "rb_disk_find_attributes", "rb_disk_find_size", "rb_disk_find_close"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings,
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "disk", "Disk", "Enumerate disk roots and incrementally find files and folders by wildcard and attribute filter on Windows and Linux.", [], Functions,
        SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBasicBindings() => FeatureBinding("basic", [
        "DISKROOTCOUNT", "DISKROOT$", "DISKFINDFIRST", "DISKFINDNEXT", "DISKFINDNAME$", "DISKFINDATTRIBUTES", "DISKFINDSIZE", "DISKFINDCLOSE"]);
    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", Functions);
    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", [
        "DiskRootCount", "DiskRoot", "DiskFindFirst", "DiskFindNext", "DiskFindName", "DiskFindAttributes", "DiskFindSize", "DiskFindClose"]);

    private static RuntimeLanguageBinding FeatureBinding(string languageId, IReadOnlyList<string> names)
    {
        string number = languageId == "c" ? "double" : "Double";
        string integer = languageId == "c" ? "int" : "Integer";
        string text = languageId == "c" ? "const char *" : "String";
        string boolean = languageId == "c" ? "int" : "Boolean";
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [], integer, "Return the number of disk roots: mounted drive letters on Windows, or one root on Linux.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("index", integer)], text, "Return a root path by zero-based index.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("folder", text), new("mask", text), new("requiredAttributes", integer)], integer, "Find the first matching entry and return a nonzero search handle, or zero.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("search", integer)], boolean, "Advance a search handle and return whether another matching entry exists.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [new("search", integer)], text, "Return the current entry name for a search handle.", Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [new("search", integer)], integer, "Return current entry flags: directory=1, hidden=2, read-only=4, regular file=8.", Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [new("search", integer)], number, "Return the current entry size in bytes, or zero for folders.", Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [new("search", integer)], boolean, "Close a search handle and release its resources.", Functions[7]),
            new(RuntimeLanguageMemberKind.Constant, "DISK_ATTRIBUTE_DIRECTORY", [], integer, "Entry is a directory (flag 1)."),
            new(RuntimeLanguageMemberKind.Constant, "DISK_ATTRIBUTE_HIDDEN", [], integer, "Entry is hidden (flag 2)."),
            new(RuntimeLanguageMemberKind.Constant, "DISK_ATTRIBUTE_READ_ONLY", [], integer, "Entry is read-only (flag 4)."),
            new(RuntimeLanguageMemberKind.Constant, "DISK_ATTRIBUTE_FILE", [], integer, "Entry is a regular file (flag 8).")
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <stdint.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #ifdef _WIN32
        #include <windows.h>
        typedef struct { HANDLE handle; WIN32_FIND_DATAA data; int required; int active; } rb_disk_search;
        #else
        #include <dirent.h>
        #include <fnmatch.h>
        #include <sys/stat.h>
        #include <unistd.h>
        typedef struct { DIR *directory; char folder[1024]; char mask[256]; char name[256]; int attributes; int required; double size; int active; } rb_disk_search;
        #endif
        #define RB_DISK_MAX_SEARCHES 16
        #define DISK_ATTRIBUTE_DIRECTORY 1
        #define DISK_ATTRIBUTE_HIDDEN 2
        #define DISK_ATTRIBUTE_READ_ONLY 4
        #define DISK_ATTRIBUTE_FILE 8
        static rb_disk_search rb_disk_searches[RB_DISK_MAX_SEARCHES];
        static char rb_disk_text[1024];
        static int rb_disk_root_count(void) {
        #ifdef _WIN32
            DWORD mask = GetLogicalDrives(); int count = 0; for (int i = 0; i < 26; ++i) if (mask & (1u << i)) ++count; return count;
        #else
            return 1;
        #endif
        }
        static const char *rb_disk_root_at(int index) {
            if (index < 0) return "";
        #ifdef _WIN32
            DWORD mask = GetLogicalDrives();
            for (int i = 0; i < 26; ++i) if (mask & (1u << i)) { if (index-- == 0) { rb_disk_text[0] = (char)('A' + i); rb_disk_text[1] = ':'; rb_disk_text[2] = '\\'; rb_disk_text[3] = '\0'; return rb_disk_text; } }
            return "";
        #else
            return index == 0 ? "/" : "";
        #endif
        }
        static int rb_disk_attributes(const char *folder, const char *name, double *size) {
        #ifdef _WIN32
            char path[2048]; snprintf(path, sizeof path, "%s\\%s", folder, name); DWORD attributes = GetFileAttributesA(path); if (attributes == INVALID_FILE_ATTRIBUTES) return 0;
            int result = (attributes & FILE_ATTRIBUTE_DIRECTORY ? DISK_ATTRIBUTE_DIRECTORY : DISK_ATTRIBUTE_FILE) |
                (attributes & FILE_ATTRIBUTE_HIDDEN ? DISK_ATTRIBUTE_HIDDEN : 0) | (attributes & FILE_ATTRIBUTE_READONLY ? DISK_ATTRIBUTE_READ_ONLY : 0);
            WIN32_FILE_ATTRIBUTE_DATA data; *size = 0.0; if (!(result & DISK_ATTRIBUTE_DIRECTORY) && GetFileAttributesExA(path, GetFileExInfoStandard, &data)) *size = (double)(((uint64_t)data.nFileSizeHigh << 32) | data.nFileSizeLow);
            return result;
        #else
            char path[2048]; struct stat info; snprintf(path, sizeof path, "%s/%s", folder, name); if (lstat(path, &info) != 0) return 0;
            int result = S_ISDIR(info.st_mode) ? DISK_ATTRIBUTE_DIRECTORY : S_ISREG(info.st_mode) ? DISK_ATTRIBUTE_FILE : 0;
            if (name[0] == '.') result |= DISK_ATTRIBUTE_HIDDEN; if (!(info.st_mode & S_IWUSR)) result |= DISK_ATTRIBUTE_READ_ONLY;
            *size = S_ISREG(info.st_mode) ? (double)info.st_size : 0.0; return result;
        #endif
        }
        static int rb_disk_matches(rb_disk_search *search, const char *name) {
        #ifdef _WIN32
            (void)search; (void)name; return 1;
        #else
            if (!strcmp(search->mask, "*.*")) snprintf(search->mask, sizeof search->mask, "*");
            return fnmatch(search->mask, name, 0) == 0;
        #endif
        }
        static int rb_disk_store_current(rb_disk_search *search, const char *name, double size, int attributes, int required) {
            while (name && name[0]) {
                if (strcmp(name, ".") && strcmp(name, "..") && rb_disk_matches(search, name)) {
                    if (attributes == 0 && size >= 0.0) attributes = rb_disk_attributes(search->folder, name, &size);
                    if (attributes && (attributes & required) == required) {
        #ifdef _WIN32
                        search->data.dwFileAttributes = search->data.dwFileAttributes;
        #else
                        snprintf(search->name, sizeof search->name, "%s", name); search->attributes = attributes; search->size = size;
        #endif
                        return 1;
                    }
                }
        #ifdef _WIN32
                if (!FindNextFileA(search->handle, &search->data)) return 0;
                name = search->data.cFileName; size = (double)(((uint64_t)search->data.nFileSizeHigh << 32) | search->data.nFileSizeLow);
                attributes = (search->data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY ? DISK_ATTRIBUTE_DIRECTORY : DISK_ATTRIBUTE_FILE) |
                    (search->data.dwFileAttributes & FILE_ATTRIBUTE_HIDDEN ? DISK_ATTRIBUTE_HIDDEN : 0) | (search->data.dwFileAttributes & FILE_ATTRIBUTE_READONLY ? DISK_ATTRIBUTE_READ_ONLY : 0);
        #else
                struct dirent *entry = readdir(search->directory); if (!entry) return 0;
                name = entry->d_name; attributes = 0; size = 0.0;
        #endif
            }
            return 0;
        }
        static int rb_disk_find_first(const char *folder, const char *mask, int required) {
            if (!folder || !folder[0] || !mask || !mask[0] || required < 0) return 0;
            int slot = -1; for (int i = 0; i < RB_DISK_MAX_SEARCHES; ++i) if (!rb_disk_searches[i].active) { slot = i; break; } if (slot < 0) return 0;
            rb_disk_search *search = &rb_disk_searches[slot]; memset(search, 0, sizeof *search); snprintf(search->folder, sizeof search->folder, "%s", folder); search->required = required;
        #ifdef _WIN32
            char pattern[2048]; snprintf(pattern, sizeof pattern, "%s\\%s", folder, mask); search->handle = FindFirstFileA(pattern, &search->data); if (search->handle == INVALID_HANDLE_VALUE) return 0;
            search->active = 1; int attributes = (search->data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY ? DISK_ATTRIBUTE_DIRECTORY : DISK_ATTRIBUTE_FILE) |
                (search->data.dwFileAttributes & FILE_ATTRIBUTE_HIDDEN ? DISK_ATTRIBUTE_HIDDEN : 0) | (search->data.dwFileAttributes & FILE_ATTRIBUTE_READONLY ? DISK_ATTRIBUTE_READ_ONLY : 0);
            double size = (double)(((uint64_t)search->data.nFileSizeHigh << 32) | search->data.nFileSizeLow);
            if (!rb_disk_store_current(search, search->data.cFileName, size, attributes, required)) { FindClose(search->handle); search->active = 0; return 0; }
        #else
            search->directory = opendir(folder); if (!search->directory) return 0; snprintf(search->mask, sizeof search->mask, "%s", !strcmp(mask, "*.*") ? "*" : mask); search->active = 1;
            struct dirent *entry = readdir(search->directory); if (!entry || !rb_disk_store_current(search, entry->d_name, 0.0, 0, required)) { closedir(search->directory); search->active = 0; return 0; }
        #endif
            return slot + 1;
        }
        static int rb_disk_find_next(int handle) {
            if (handle < 1 || handle > RB_DISK_MAX_SEARCHES || !rb_disk_searches[handle - 1].active) return 0;
            rb_disk_search *search = &rb_disk_searches[handle - 1];
        #ifdef _WIN32
            if (!FindNextFileA(search->handle, &search->data)) return 0;
            int attributes = (search->data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY ? DISK_ATTRIBUTE_DIRECTORY : DISK_ATTRIBUTE_FILE) |
                (search->data.dwFileAttributes & FILE_ATTRIBUTE_HIDDEN ? DISK_ATTRIBUTE_HIDDEN : 0) | (search->data.dwFileAttributes & FILE_ATTRIBUTE_READONLY ? DISK_ATTRIBUTE_READ_ONLY : 0);
            double size = (double)(((uint64_t)search->data.nFileSizeHigh << 32) | search->data.nFileSizeLow);
            return rb_disk_store_current(search, search->data.cFileName, size, attributes, search->required);
        #else
            struct dirent *entry; while ((entry = readdir(search->directory)) != NULL) if (rb_disk_store_current(search, entry->d_name, 0.0, 0, search->required)) return 1;
            return 0;
        #endif
        }
        static const char *rb_disk_find_name(int handle) {
            if (handle < 1 || handle > RB_DISK_MAX_SEARCHES || !rb_disk_searches[handle - 1].active) return "";
        #ifdef _WIN32
            return rb_disk_searches[handle - 1].data.cFileName;
        #else
            return rb_disk_searches[handle - 1].name;
        #endif
        }
        static int rb_disk_find_attributes(int handle) {
            if (handle < 1 || handle > RB_DISK_MAX_SEARCHES || !rb_disk_searches[handle - 1].active) return 0;
        #ifdef _WIN32
            WIN32_FIND_DATAA *data = &rb_disk_searches[handle - 1].data;
            return (data->dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY ? DISK_ATTRIBUTE_DIRECTORY : DISK_ATTRIBUTE_FILE) | (data->dwFileAttributes & FILE_ATTRIBUTE_HIDDEN ? DISK_ATTRIBUTE_HIDDEN : 0) | (data->dwFileAttributes & FILE_ATTRIBUTE_READONLY ? DISK_ATTRIBUTE_READ_ONLY : 0);
        #else
            return rb_disk_searches[handle - 1].attributes;
        #endif
        }
        static double rb_disk_find_size(int handle) {
            if (handle < 1 || handle > RB_DISK_MAX_SEARCHES || !rb_disk_searches[handle - 1].active) return 0.0;
        #ifdef _WIN32
            WIN32_FIND_DATAA *data = &rb_disk_searches[handle - 1].data; return data->dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY ? 0.0 : (double)(((uint64_t)data->nFileSizeHigh << 32) | data->nFileSizeLow);
        #else
            return rb_disk_searches[handle - 1].size;
        #endif
        }
        static int rb_disk_find_close(int handle) {
            if (handle < 1 || handle > RB_DISK_MAX_SEARCHES || !rb_disk_searches[handle - 1].active) return 0;
            rb_disk_search *search = &rb_disk_searches[handle - 1];
        #ifdef _WIN32
            FindClose(search->handle);
        #else
            closedir(search->directory);
        #endif
            memset(search, 0, sizeof *search); return 1;
        }
        """;
}
