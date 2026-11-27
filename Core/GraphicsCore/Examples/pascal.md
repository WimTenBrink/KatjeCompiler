```pascal
program GraphicsExample;
begin
  if GraphicsInit() <> 0 then begin
    GraphicsClear(0);
    GraphicsSetOrigin(0, 0);
    GraphicsLine(0, 0, 200, 120, 15);
    GraphicsPresent();
    GraphicsWait();
    GraphicsClose();
  end;
end.
```