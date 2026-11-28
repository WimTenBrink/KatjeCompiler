```pascal
program CollectionsExample;
var items, list, map: Integer;
begin
  items := ArrayCreate(4);
  ArraySet(items, 0, 12);
  ArraySet(items, 1, 25);
  Writeln('Second array item: ', ArrayGet(items, 1):0:0);
  list := ListCreate(8);
  ListAppend(list, 12);
  ListAppend(list, 25);
  Writeln('Second item: ', ListGet(list, 1):0:0);
  map := MapCreate(2);
  MapSetStringInteger(map, 'apples', 4);
  Writeln('Apples: ', MapGetStringInteger(map, 'apples'));
  MapDestroy(map);
  ListDestroy(list);
  ArrayDestroy(items);
end.
```
