# AudioCore runtime for C

AudioCore plays short tones and Standard MIDI Files through SDL2's audio device. The built-in synthesizer uses simple sine-wave voices so it needs no sound bank, SDL_mixer, or other audio package. MIDI playback blocks until the song has finished, supports SMF format 0 and 1 with PPQ timing and note/tempo events, and accepts files up to 16 MiB and ten minutes. MIDI generation writes a format-0 file with one track and a fixed tempo. It supports up to 256 polyphonic notes per file; note start and duration are supplied in milliseconds.

SDL2 development headers/libraries are required for programs that use AudioCore. An available audio device is required at run time. Functions report failure with zero; MIDI generation is staged in memory until `rb_audio_midi_save` is called. Call `rb_audio_close` when finished to release the audio device. The simple synthesizer ignores instrument programs and effects/controllers.

## Native methods

- `rb_audio_beep(frequency, duration_ms, volume)` plays a sine tone at 20..20000 Hz for 1..60000 ms, volume 0..127.
- `rb_audio_play_midi(path)` plays supported MIDI music synchronously.
- `rb_audio_midi_begin(path, bpm)` begins writing at 20..300 beats per minute.
- `rb_audio_midi_note(channel, pitch, velocity, start_ms, duration_ms)` adds a note. Channels and pitches are zero-based; velocity is 1..127. A song is limited to ten minutes and 256 notes.
- `rb_audio_midi_save()` writes the generated `.mid` file.
- `rb_audio_midi_cancel()` discards an unfinished generation.
- `rb_audio_close()` waits for playback and releases SDL audio resources.

## Example

```c
#include <stdio.h>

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
