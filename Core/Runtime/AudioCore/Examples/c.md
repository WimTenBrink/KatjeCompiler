```c
int main(void)
{
    if (!rb_audio_beep(880, 150, 100)) return 1;
    if (!rb_audio_midi_begin("effect.mid", 120)) return 2;
    if (!rb_audio_midi_note(0, 72, 110, 0, 180) ||
        !rb_audio_midi_note(0, 76, 110, 180, 180) ||
        !rb_audio_midi_note(0, 79, 120, 360, 360)) {
        rb_audio_midi_cancel();
        return 3;
    }
    if (!rb_audio_midi_save()) return 4;
    if (!rb_audio_play_midi("effect.mid")) return 5;
    return rb_audio_close() ? 0 : 6;
}
```
