# HandleCore for COBOL

Create an integer handle using `CALL "HANDLE-CREATE" USING type-code RETURNING handle`. The available type constants are `HANDLE-STRING-STRING`, `HANDLE-STRING-INTEGER`, `HANDLE-INTEGER-STRING`, and `HANDLE-INTEGER-INTEGER`.

Use `HANDLE-SET-SS`, `HANDLE-SET-SI`, `HANDLE-SET-IS`, and `HANDLE-SET-II` for insert/update. `HANDLE-GET-SI` and `HANDLE-GET-II` return numeric values through `RETURNING`. For string values, `HANDLE-GET-SS` and `HANDLE-GET-IS` copy into a caller-provided string buffer; pass handle, key, buffer, buffer capacity with `USING`, and receive a success flag with `RETURNING`. Use `HANDLE-HAS-STRING` or `HANDLE-HAS-INTEGER` to distinguish a missing key from an empty string or numeric zero. `HANDLE-DELETE-STRING`, `HANDLE-DELETE-INTEGER`, `HANDLE-COUNT`, `HANDLE-CLEAR`, and `HANDLE-DESTROY` complete the CRUD and lifecycle operations.

The runtime supports 32 simultaneously active handles, each containing up to 256 records. String keys and values are limited to 255 UTF-8 bytes. Keys are unique per handle; setting an existing key replaces its value.
