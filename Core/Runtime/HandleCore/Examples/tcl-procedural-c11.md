```tcl
set h [HANDLE_CREATE(HANDLE_STRING_INTEGER)]
set ok [HANDLE_SET_SI($h, "apples", 12)]
set value [HANDLE_GET_SI($h, "apples")]
set ok [HANDLE_DELETE_STRING($h, "apples")]
set ok [HANDLE_DESTROY($h)]
```
