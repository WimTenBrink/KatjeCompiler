# SysInfoCore for C

Use `rb_sysinfo_os_name()`, `rb_sysinfo_os_version()`, and `rb_sysinfo_host_name()` for identity; `rb_sysinfo_cpu_count()`, `rb_sysinfo_total_memory()`, and `rb_sysinfo_available_memory()` for processor/memory values; and the `rb_sysinfo_network_*` and `rb_sysinfo_disk_*` functions for zero-based interface/root details. Returned strings share a temporary buffer. Memory/disk byte counts are `double` values.
