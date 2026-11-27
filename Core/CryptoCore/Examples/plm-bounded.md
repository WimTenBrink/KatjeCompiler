```plm
DECLARE digest(65) BYTE;
DECLARE status INTEGER;
DO;
    status := CRYPTO_SHA256("hello", 5, digest, 65);
    PRINT("SHA-256 computed: ", digest);
END;
```
