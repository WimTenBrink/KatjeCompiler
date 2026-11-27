```plm
DECLARE value INT64;
DECLARE text(32) BYTE;
DECLARE status INTEGER;
DO;
    status := PARSE_INT64("42", value);
    status := FORMAT_INT64(value, text, 32);
    PRINT(text);
END;
```
