```javascript
const h = HANDLE_CREATE(HANDLE_STRING_INTEGER);
let ok = HANDLE_SET_SI(h, "apples", 12);
const value = HANDLE_GET_SI(h, "apples");
ok = HANDLE_DELETE_STRING(h, "apples");
ok = HANDLE_DESTROY(h);
```
