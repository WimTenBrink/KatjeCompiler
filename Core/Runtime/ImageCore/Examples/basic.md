```basic
IF GRAPHICSINIT() = 0 THEN END
CLS
OK = IMAGE_DRAW_BMP("sample.bmp", 20, 20)
IF OK = 0 THEN PRINT "Could not load sample.bmp": END
OK = IMAGE_SAVE_PNG("picture.png")
PRINT "PNG saved: "; OK
```
