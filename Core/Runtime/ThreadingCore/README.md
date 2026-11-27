# ThreadingCore

ThreadingCore provides bounded worker threads on Windows and Linux, CPU-count and worker-affinity operations, and a bounded integer event queue for worker-to-main communication. Workers are parameterless procedures; keep their state local to the procedure. Use `ThreadPostEvent` to communicate a code/value pair and poll from the main thread. The event queue has capacity 256; posting fails when full. Join every worker to release its handle.

This initial implementation is thread-based. It does not create separate operating-system processes, share mutable application variables, or marshal callbacks from worker threads to the main thread. C code cannot be statically prevented from referencing globals; Pascal worker procedures are compiler-checked to reject direct global-variable references.
