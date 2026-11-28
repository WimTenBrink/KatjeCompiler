```pascal
program ImageExample;
var ok: Boolean;
begin
  if not GraphicsInit() then Halt(1);
  GraphicsClear(1);
  ok := ImageDrawBMP('sample.bmp', 20, 20);
  if not ok then begin GraphicsClose(); Halt(2); end;
  ok := ImageSavePNG('picture.png');
  GraphicsClose();
  Writeln('PNG saved: ', ok);
end.
```
