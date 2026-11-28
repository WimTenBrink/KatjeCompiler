```plm
DECLARE digest(129) BYTE;
DECLARE status INTEGER;
DO;
    status := CRYPTO_SHA512("hello", 5, digest, 129);
    PRINT("SHA-512 computed: ", digest);
END;
```
