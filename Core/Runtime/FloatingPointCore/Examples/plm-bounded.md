```plm
DECLARE text(32) BYTE;
DECLARE status INTEGER;
DO;
    status := FORMAT_REAL(3.14159, 6, text, 32);
    PRINT(text);
END;
```
