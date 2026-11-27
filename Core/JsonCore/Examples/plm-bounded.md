```plm
DECLARE document(64) BYTE;
DECLARE user(32) BYTE;
DECLARE status INTEGER;
DO;
    status := JSON_GET_STRING("{\"user\":\"Ada\"}", "user", user, 32);
    PRINT("User: ", user);
END;
```
