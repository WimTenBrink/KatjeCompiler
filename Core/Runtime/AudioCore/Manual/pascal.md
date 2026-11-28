# AudioCore runtime for Pascal

AudioCore plays beeps and Standard MIDI Files through SDL2 audio. A built-in sine-wave synthesizer avoids extra sound-bank and mixer dependencies. MIDI playback supports format 0 and 1 note/tempo data; generation writes format-0 files with a fixed tempo and supports up to 256 notes. The methods return Boolean success values, and tone/MIDI playback is synchronous.

SDL2 development files are required at build time and an audio device is required at run time. Generated MIDI is committed only by `AudioMidiSave`; use `AudioMidiCancel` to discard an unfinished song and `AudioClose` when finished to release resources.

## Example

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
