# ThreadingCore for Pascal

Declare a parameterless worker `procedure` with its own local `VAR` section and pass its name to `ThreadStart(Worker)`. The procedure runs on a worker thread and returns a handle, or zero on failure. `ThreadIsRunning(handle)` checks completion; `ThreadJoin(handle)` waits for completion and releases the handle. Do not join from the worker itself.

Worker procedures may use their parameters and locally declared variables only; direct references to program-global variables are rejected by the Pascal translator. Communicate with the main thread using `ThreadPostEvent(eventCode, integerValue)`. The main thread calls `ThreadPollEvent()` and reads `ThreadEventCode()` / `ThreadEventValue()`. The queue holds 256 events and posting fails when full. `ThreadCpuCount()` reports available logical CPUs; `ThreadSetAffinity(handle, zeroBasedCpuIndex)` requests affinity to one CPU.

This core creates threads, not separate processes. Event payloads are currently integer code/value pairs.
