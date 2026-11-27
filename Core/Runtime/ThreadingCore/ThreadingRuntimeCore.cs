namespace RuntimeCore.Threading;

public sealed class ThreadingRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_thread_start", "rb_thread_join", "rb_thread_is_running", "rb_thread_set_affinity", "rb_thread_cpu_count",
        "rb_thread_post_event", "rb_thread_poll_event", "rb_thread_event_code", "rb_thread_event_value"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "threading", "Threading", "Create and join local worker threads, set CPU affinity, and exchange bounded integer events with the main thread on Windows and Linux.", [], Functions,
        SupportedLanguageIds: ["c", "pascal"]);

    private static RuntimeLanguageBinding DefineCBindings() => CreateBinding("c", Functions);
    private static RuntimeLanguageBinding DefinePascalBindings() => CreateBinding("pascal", [
        "ThreadStart", "ThreadJoin", "ThreadIsRunning", "ThreadSetAffinity", "ThreadCpuCount",
        "ThreadPostEvent", "ThreadPollEvent", "ThreadEventCode", "ThreadEventValue"]);

    private static RuntimeLanguageBinding CreateBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "Integer";
        string handler = languageId == "c" ? "void (*)(void)" : "Procedure";
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("worker", handler)], integer, "Start a parameterless worker procedure on a new thread and return its handle, or zero.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("thread", integer)], integer, "Wait for a worker to finish and release its handle.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("thread", integer)], integer, "Return nonzero while the worker is running.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("thread", integer), new("cpuIndex", integer)], integer, "Pin a worker to one online CPU index; returns nonzero on success.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [], integer, "Return the number of online logical CPUs.", Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [new("eventCode", integer), new("value", integer)], integer, "Post an event from a worker to the shared bounded queue; the main thread retrieves it by polling.", Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [], integer, "Poll one queued event on the caller thread and return its code, or zero if empty.", Functions[6]),
            new(RuntimeLanguageMemberKind.Function, names[7], [], integer, "Return the current event code set by ThreadPollEvent.", Functions[7]),
            new(RuntimeLanguageMemberKind.Function, names[8], [], integer, "Return the integer value attached to the current event.", Functions[8])
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #ifndef _WIN32
        #define _GNU_SOURCE
        #endif
        #include <stdint.h>
        #include <stdlib.h>
        #include <string.h>
        #include <stdatomic.h>
        #ifdef _WIN32
        #include <windows.h>
        #define RB_THREAD_MAX_WORKERS 32
        typedef void (*rb_thread_callback)(void);
        typedef struct { HANDLE native; DWORD id; int active; atomic_int finished; rb_thread_callback callback; } rb_thread_worker;
        static SRWLOCK rb_thread_event_lock = SRWLOCK_INIT;
        #define rb_thread_lock() AcquireSRWLockExclusive(&rb_thread_event_lock)
        #define rb_thread_unlock() ReleaseSRWLockExclusive(&rb_thread_event_lock)
        #else
        #include <pthread.h>
        #include <sched.h>
        #include <unistd.h>
        #define RB_THREAD_MAX_WORKERS 32
        typedef void (*rb_thread_callback)(void);
        typedef struct { pthread_t native; int active; atomic_int finished; rb_thread_callback callback; } rb_thread_worker;
        static pthread_mutex_t rb_thread_event_lock = PTHREAD_MUTEX_INITIALIZER;
        #define rb_thread_lock() pthread_mutex_lock(&rb_thread_event_lock)
        #define rb_thread_unlock() pthread_mutex_unlock(&rb_thread_event_lock)
        #endif
        #define RB_THREAD_EVENT_CAPACITY 256
        static rb_thread_worker rb_thread_workers[RB_THREAD_MAX_WORKERS];
        static int rb_thread_event_codes[RB_THREAD_EVENT_CAPACITY];
        static int rb_thread_event_values[RB_THREAD_EVENT_CAPACITY];
        static int rb_thread_event_head;
        static int rb_thread_event_count;
        static int rb_thread_current_code;
        static int rb_thread_current_value;
        #ifdef _WIN32
        static DWORD rb_thread_entry(LPVOID argument) {
            rb_thread_worker *worker = (rb_thread_worker *)argument; worker->callback(); atomic_store(&worker->finished, 1); return 0;
        }
        #else
        static void *rb_thread_entry(void *argument) {
            rb_thread_worker *worker = (rb_thread_worker *)argument; worker->callback(); atomic_store(&worker->finished, 1); return NULL;
        }
        #endif
        static int rb_thread_start(rb_thread_callback callback) {
            if (!callback) return 0;
            int slot = -1; for (int i = 0; i < RB_THREAD_MAX_WORKERS; ++i) if (!rb_thread_workers[i].active) { slot = i; break; }
            if (slot < 0) return 0;
            rb_thread_worker *worker = &rb_thread_workers[slot]; worker->callback = callback; atomic_store(&worker->finished, 0);
        #ifdef _WIN32
            worker->native = CreateThread(NULL, 0, (LPTHREAD_START_ROUTINE)rb_thread_entry, worker, 0, &worker->id); if (!worker->native) return 0;
        #else
            if (pthread_create(&worker->native, NULL, rb_thread_entry, worker) != 0) return 0;
        #endif
            worker->active = 1; return slot + 1;
        }
        static int rb_thread_slot(int handle) { return handle >= 1 && handle <= RB_THREAD_MAX_WORKERS && rb_thread_workers[handle - 1].active ? handle - 1 : -1; }
        static int rb_thread_join(int handle) {
            int slot = rb_thread_slot(handle); if (slot < 0) return 0;
            rb_thread_worker *worker = &rb_thread_workers[slot];
        #ifdef _WIN32
            if (WaitForSingleObject(worker->native, INFINITE) != WAIT_OBJECT_0) return 0; CloseHandle(worker->native); worker->native = NULL;
        #else
            if (pthread_join(worker->native, NULL) != 0) return 0;
        #endif
            worker->active = 0; worker->callback = NULL; return 1;
        }
        static int rb_thread_is_running(int handle) {
            int slot = rb_thread_slot(handle); return slot >= 0 && !atomic_load(&rb_thread_workers[slot].finished);
        }
        static int rb_thread_cpu_count(void) {
        #ifdef _WIN32
            SYSTEM_INFO info; GetSystemInfo(&info); return (int)info.dwNumberOfProcessors;
        #else
            long count = sysconf(_SC_NPROCESSORS_ONLN); return count > 0 && count <= 2147483647L ? (int)count : 1;
        #endif
        }
        static int rb_thread_set_affinity(int handle, int cpu_index) {
            int slot = rb_thread_slot(handle); if (slot < 0 || cpu_index < 0 || cpu_index >= rb_thread_cpu_count()) return 0;
        #ifdef _WIN32
            if (cpu_index >= (int)(sizeof(DWORD_PTR) * 8)) return 0;
            return SetThreadAffinityMask(rb_thread_workers[slot].native, ((DWORD_PTR)1) << cpu_index) != 0;
        #else
            cpu_set_t set; CPU_ZERO(&set); CPU_SET(cpu_index, &set); return pthread_setaffinity_np(rb_thread_workers[slot].native, sizeof set, &set) == 0;
        #endif
        }
        static int rb_thread_post_event(int code, int value) {
            if (code <= 0) return 0;
            rb_thread_lock();
            if (rb_thread_event_count >= RB_THREAD_EVENT_CAPACITY) { rb_thread_unlock(); return 0; }
            int tail = (rb_thread_event_head + rb_thread_event_count) % RB_THREAD_EVENT_CAPACITY;
            rb_thread_event_codes[tail] = code; rb_thread_event_values[tail] = value; ++rb_thread_event_count;
            rb_thread_unlock(); return 1;
        }
        static int rb_thread_poll_event(void) {
            rb_thread_lock();
            if (!rb_thread_event_count) { rb_thread_current_code = 0; rb_thread_current_value = 0; rb_thread_unlock(); return 0; }
            rb_thread_current_code = rb_thread_event_codes[rb_thread_event_head]; rb_thread_current_value = rb_thread_event_values[rb_thread_event_head];
            rb_thread_event_head = (rb_thread_event_head + 1) % RB_THREAD_EVENT_CAPACITY; --rb_thread_event_count;
            rb_thread_unlock(); return rb_thread_current_code;
        }
        static int rb_thread_event_code(void) { return rb_thread_current_code; }
        static int rb_thread_event_value(void) { return rb_thread_current_value; }
        """;
}
