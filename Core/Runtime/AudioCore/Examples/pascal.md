```pascal
program AudioExample;
begin
  if not AudioBeep(880, 150, 100) then Halt(1);
  if AudioMidiBegin('effect.mid', 120) then begin
    AudioMidiNote(0, 72, 110, 0, 180);
    AudioMidiNote(0, 76, 110, 180, 180);
    AudioMidiNote(0, 79, 120, 360, 360);
    if AudioMidiSave() then AudioPlayMidi('effect.mid');
  end;
  AudioClose();
end.
```
