# AudioCore

AudioCore provides synchronous tone playback and Standard MIDI File support for C and Pascal programs. It uses SDL2 audio and an internal sine-wave synthesizer, so it does not depend on SDL_mixer, sound-bank files, or platform-specific MIDI services.

The runtime plays MIDI format 0 and 1 files with PPQ timing, tempo changes, and note on/off events. It ignores instrument programs and effects/controllers; all notes use sine waves. Playback is synchronous, supports files up to 16 MiB and ten minutes, and allows at most 32 simultaneous synthesized voices. MIDI generation writes a format-0 file with one track, a fixed tempo, and up to 256 polyphonic notes. Build with the SDL2 development SDK for the selected target, and provide an audio device at run time. A zero return reports invalid input, unsupported/corrupt data, unavailable audio, allocation failure, or file I/O failure.

Use `rb_audio_beep` for short effects, `rb_audio_midi_begin`/`rb_audio_midi_note`/`rb_audio_midi_save` to generate `.mid` files, and `rb_audio_play_midi` to play supported files. Generated files are not opened until `save`; `cancel` discards unfinished data. Call `rb_audio_close` to wait for queued playback and release the device.
