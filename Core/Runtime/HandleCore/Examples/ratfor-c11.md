```ratfor
      program handledemo
      integer h, ok, value
      h = HANDLE_CREATE(HANDLE_INTEGER_INTEGER)
      ok = HANDLE_SET_II(h, 42, 99)
      value = HANDLE_GET_II(h, 42)
      ok = HANDLE_DESTROY(h)
      end
```
