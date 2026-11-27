# GraphicsCore runtime for Pascal

GraphicsCore coordinates use a lower-left origin with positive X to the right and positive Y upward. `GraphicsSetOrigin(x, y)` moves the logical zero point; the SDL window itself is fixed-size. Colors are 8-bit palette indices.

```pascal
if GraphicsInit() <> 0 then begin
  GraphicsClear(0);
  GraphicsSetOrigin(0, 0);
  GraphicsLine(0, 0, 200, 120, 15);
  GraphicsPresent();
  GraphicsSavePNG('screen.png');
  GraphicsWait();
  GraphicsClose();
end;
```
