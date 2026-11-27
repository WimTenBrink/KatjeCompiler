# SysInfoCore

SysInfoCore reports operating-system name/version, host name, logical processor count, total and available physical memory, IPv4 interface names/addresses, and disk-root totals/free space on Windows and Linux. It supports BASIC, C, and Pascal and depends only on the platform APIs and the RuntimeCore contract.

String results use a shared temporary buffer and should be copied before another SysInfo string call. Network indices are zero-based. Disk roots are Windows drive roots or `/` on Linux; byte counts are returned as `double` values to cover large disks.
