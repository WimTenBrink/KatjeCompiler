```plm
DECLARE status INTEGER;
DO;
    status := RANDOM_SEED(42);
    PRINT(RANDOM_RANGE(1, 6));
END;
```
