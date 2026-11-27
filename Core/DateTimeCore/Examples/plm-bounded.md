```plm
DECLARE now REAL;
DO;
    now := DATETIME_NOW();
    PRINT("UTC epoch seconds: ", now);
END;
```
