```c
#include <stdio.h>

int main(void) {
    char host[256], os[64], version[128], interface_name[256], address[64];
    snprintf(os, sizeof os, "%s", rb_sysinfo_os_name());
    snprintf(version, sizeof version, "%s", rb_sysinfo_os_version());
    snprintf(host, sizeof host, "%s", rb_sysinfo_host_name());
    printf("%s %s on %s (%d CPUs)\n", os, version, host, rb_sysinfo_cpu_count());
    printf("Available memory: %.0f bytes\n", rb_sysinfo_available_memory());
    for (int i = 0; i < rb_sysinfo_network_count(); ++i) {
        snprintf(interface_name, sizeof interface_name, "%s", rb_sysinfo_network_name(i));
        snprintf(address, sizeof address, "%s", rb_sysinfo_network_address(i));
        printf("%s: %s\n", interface_name, address);
    }
    for (int i = 0; i < rb_sysinfo_disk_count(); ++i)
        printf("%s free: %.0f bytes\n", rb_sysinfo_disk_root(i), rb_sysinfo_disk_free_bytes(i));
    return 0;
}
```