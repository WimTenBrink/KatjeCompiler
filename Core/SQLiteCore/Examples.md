# SQLiteCore examples

## c

```c
int main(void) {
    if (!rb_sqlite_open("example.db")) return 1;
    if (rb_sqlite_exec("CREATE TABLE IF NOT EXISTS sample(value TEXT);") != SQLITE_OK) return 2;
    if (rb_sqlite_exec("INSERT INTO sample(value) VALUES('SQLiteCore example');") != SQLITE_OK) return 3;
    return rb_sqlite_close() == SQLITE_OK ? 0 : 4;
}
```
