namespace RuntimeCore.Audio;

public sealed class AudioRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_audio_beep", "rb_audio_play_midi", "rb_audio_midi_begin", "rb_audio_midi_note",
        "rb_audio_midi_save", "rb_audio_midi_cancel", "rb_audio_close"];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = DefineCBindings,
            ["pascal"] = DefinePascalBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "audio", "Audio", "SDL2 audio tones, MIDI file playback, and bounded Standard MIDI File generation.", [], Functions,
        RequiresSdl2: true, SupportedLanguageIds: ["c", "pascal"]);

    private static RuntimeLanguageBinding DefineCBindings() => FeatureBinding("c", Functions);

    private static RuntimeLanguageBinding DefinePascalBindings() => FeatureBinding("pascal", [
        "AudioBeep", "AudioPlayMidi", "AudioMidiBegin", "AudioMidiNote", "AudioMidiSave", "AudioMidiCancel", "AudioClose"]);

    private static RuntimeLanguageBinding FeatureBinding(string languageId, IReadOnlyList<string> names)
    {
        string integer = languageId == "c" ? "int" : "Integer";
        string text = languageId == "c" ? "const char *" : "String";
        string boolean = languageId == "c" ? "int" : "Boolean";
        return new RuntimeLanguageBinding(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("frequency", integer), new("durationMs", integer), new("volume", integer)], boolean,
                "Play a sine-wave beep synchronously; frequency is 20..20000 Hz, duration 1..60000 ms, and volume 0..127.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("path", text)], boolean,
                "Play a Standard MIDI File (format 0 or 1) using the built-in sine-wave synthesizer; playback blocks until finished.", Functions[1]),
            new(RuntimeLanguageMemberKind.Function, names[2], [new("path", text), new("bpm", integer)], boolean,
                "Begin a new MIDI format-0 file at 20..300 BPM; add notes and save it to commit the file.", Functions[2]),
            new(RuntimeLanguageMemberKind.Function, names[3], [new("channel", integer), new("pitch", integer), new("velocity", integer), new("startMs", integer), new("durationMs", integer)], boolean,
                "Add a MIDI note (channel 0..15, pitch 0..127, velocity 1..127); start and duration are milliseconds, limited to ten minutes total.", Functions[3]),
            new(RuntimeLanguageMemberKind.Function, names[4], [], boolean,
                "Write and finish the active MIDI format-0 file; returns zero on I/O failure.", Functions[4]),
            new(RuntimeLanguageMemberKind.Function, names[5], [], boolean,
                "Cancel the active MIDI file generation without writing it.", Functions[5]),
            new(RuntimeLanguageMemberKind.Function, names[6], [], boolean,
                "Wait for queued playback to finish, then release the SDL audio device.", Functions[6])
        ]);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #define SDL_MAIN_HANDLED
        #include <SDL2/SDL.h>
        #include <math.h>
        #include <stdint.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #define RB_AUDIO_RATE 22050
        #define RB_AUDIO_MAX_MIDI_BYTES (16u * 1024u * 1024u)
        #define RB_AUDIO_MAX_EVENTS 16384
        #define RB_AUDIO_MAX_NOTES 256
        #define RB_AUDIO_MAX_SONG_MS 600000u
        typedef struct { uint64_t tick, frame; uint32_t sequence, tempo; uint8_t kind, channel, note, velocity; } rb_audio_midi_event;
        typedef struct { uint32_t tick; uint16_t order; uint8_t channel, note, velocity, on; } rb_audio_write_event;
        typedef struct { int channel, note, velocity, active; double phase, step; } rb_audio_voice;
        static SDL_AudioDeviceID rb_audio_device;
        static int rb_audio_owns_subsystem;
        static char rb_audio_midi_path[1024];
        static int rb_audio_midi_bpm;
        static int rb_audio_midi_note_count;
        static rb_audio_write_event rb_audio_write_events[RB_AUDIO_MAX_NOTES * 2];
        static int rb_audio_midi_writing;
        static int rb_audio_open(void) {
            if (rb_audio_device) return 1;
            if (!(SDL_WasInit(SDL_INIT_AUDIO) & SDL_INIT_AUDIO)) {
                if (SDL_WasInit(0)) {
                    if (SDL_InitSubSystem(SDL_INIT_AUDIO) != 0) return 0;
                } else {
                    SDL_SetMainReady();
                    if (SDL_Init(SDL_INIT_AUDIO) != 0) return 0;
                }
                rb_audio_owns_subsystem = 1;
            }
            SDL_AudioSpec desired; SDL_zero(desired);
            desired.freq = RB_AUDIO_RATE; desired.format = AUDIO_S16SYS; desired.channels = 1; desired.samples = 1024;
            rb_audio_device = SDL_OpenAudioDevice(NULL, 0, &desired, NULL, 0);
            if (!rb_audio_device) {
                if (rb_audio_owns_subsystem) { SDL_QuitSubSystem(SDL_INIT_AUDIO); rb_audio_owns_subsystem = 0; }
                return 0;
            }
            SDL_PauseAudioDevice(rb_audio_device, 0);
            return 1;
        }
        static void rb_audio_wait(void) {
            while (rb_audio_device && SDL_GetQueuedAudioSize(rb_audio_device) > 0) SDL_Delay(5);
        }
        static int rb_audio_queue(const int16_t *samples, size_t count) {
            if (!rb_audio_open() || count > UINT32_MAX / sizeof *samples) return 0;
            return SDL_QueueAudio(rb_audio_device, samples, (Uint32)(count * sizeof *samples)) == 0;
        }
        static int rb_audio_beep(int frequency, int duration_ms, int volume) {
            if (frequency < 20 || frequency > 20000 || duration_ms < 1 || duration_ms > 60000 || volume < 0 || volume > 127) return 0;
            size_t count = (size_t)RB_AUDIO_RATE * (size_t)duration_ms / 1000u;
            int16_t *samples = malloc(count * sizeof *samples);
            if (!samples) return 0;
            double gain = (double)volume / 127.0 * 0.35;
            for (size_t i = 0; i < count; ++i) {
                double envelope = 1.0;
                size_t fade = RB_AUDIO_RATE / 200u;
                if (i < fade) envelope = (double)i / (double)fade;
                if (count - i <= fade) envelope = fmin(envelope, (double)(count - i) / (double)fade);
                samples[i] = (int16_t)(sin(6.283185307179586 * (double)frequency * (double)i / RB_AUDIO_RATE) * gain * envelope * 32767.0);
            }
            int ok = rb_audio_queue(samples, count);
            free(samples);
            if (ok) rb_audio_wait();
            return ok;
        }
        static uint32_t rb_audio_be32(const uint8_t *p) { return ((uint32_t)p[0] << 24) | ((uint32_t)p[1] << 16) | ((uint32_t)p[2] << 8) | p[3]; }
        static int rb_audio_read_vlq(const uint8_t *data, size_t end, size_t *position, uint32_t *value) {
            uint32_t result = 0;
            for (int i = 0; i < 4; ++i) {
                if (*position >= end) return 0;
                uint8_t byte = data[(*position)++];
                if (result > 0x0FFFFFFFu >> 7) return 0;
                result = (result << 7) | (byte & 0x7Fu);
                if (!(byte & 0x80u)) { *value = result; return 1; }
            }
            return 0;
        }
        static int rb_audio_event_compare(const void *left, const void *right) {
            const rb_audio_midi_event *a = left, *b = right;
            if (a->tick != b->tick) return a->tick < b->tick ? -1 : 1;
            if (a->kind != b->kind) return a->kind < b->kind ? -1 : 1;
            if (a->sequence != b->sequence) return a->sequence < b->sequence ? -1 : 1;
            return 0;
        }
        static int rb_audio_write_compare(const void *left, const void *right) {
            const rb_audio_write_event *a = left, *b = right;
            if (a->tick != b->tick) return a->tick < b->tick ? -1 : 1;
            if (a->on != b->on) return a->on ? 1 : -1;
            return a->order < b->order ? -1 : a->order > b->order;
        }
        static int rb_audio_add_event(rb_audio_midi_event *events, int *count, uint64_t tick, uint8_t kind, uint8_t channel, uint8_t note, uint8_t velocity, uint32_t tempo, uint32_t sequence) {
            if (*count >= RB_AUDIO_MAX_EVENTS) return 0;
            events[*count] = (rb_audio_midi_event){tick, 0, sequence, tempo, kind, channel, note, velocity};
            ++*count;
            return 1;
        }
        static int rb_audio_parse_track(const uint8_t *data, size_t start, size_t end, rb_audio_midi_event *events, int *count, uint32_t *sequence) {
            size_t position = start; uint64_t tick = 0; uint8_t running = 0;
            while (position < end) {
                uint32_t delta;
                if (!rb_audio_read_vlq(data, end, &position, &delta) || tick > UINT64_MAX - delta) return 0;
                tick += delta;
                if (position >= end) return 0;
                uint8_t status = data[position];
                if (status & 0x80u) { ++position; if (status < 0xF0u) running = status; }
                else { if (!running) return 0; status = running; }
                if (status == 0xFFu) {
                    if (position >= end) return 0;
                    uint8_t type = data[position++]; uint32_t length;
                    if (!rb_audio_read_vlq(data, end, &position, &length) || length > end - position) return 0;
                    if (type == 0x51u && length == 3u) {
                        uint32_t tempo = ((uint32_t)data[position] << 16) | ((uint32_t)data[position + 1] << 8) | data[position + 2];
                        if (!tempo || !rb_audio_add_event(events, count, tick, 2, 0, 0, 0, tempo, (*sequence)++)) return 0;
                    }
                    position += length;
                    if (type == 0x2Fu) break;
                    continue;
                }
                if (status == 0xF0u || status == 0xF7u) {
                    uint32_t length;
                    if (!rb_audio_read_vlq(data, end, &position, &length) || length > end - position) return 0;
                    position += length; running = 0; continue;
                }
                if (status >= 0xF0u) {
                    int skip = status == 0xF2u ? 2 : (status == 0xF1u || status == 0xF3u ? 1 : 0);
                    if ((size_t)skip > end - position) return 0;
                    position += (size_t)skip; running = 0; continue;
                }
                int data_bytes = ((status & 0xE0u) == 0xC0u) ? 1 : 2;
                if (position >= end || (data[position] & 0x80u)) return 0;
                uint8_t first = data[position++], second = 0;
                if (data_bytes == 2) { if (position >= end || (data[position] & 0x80u)) return 0; second = data[position++]; }
                uint8_t command = status & 0xF0u;
                if (command == 0x80u || (command == 0x90u && second == 0)) {
                    if (!rb_audio_add_event(events, count, tick, 0, status & 0x0Fu, first, 0, 0, (*sequence)++)) return 0;
                } else if (command == 0x90u) {
                    if (!rb_audio_add_event(events, count, tick, 1, status & 0x0Fu, first, second, 0, (*sequence)++)) return 0;
                }
            }
            return 1;
        }
        static int rb_audio_play_midi(const char *path) {
            if (!path || !*path) return 0;
            FILE *file = fopen(path, "rb"); if (!file) return 0;
            if (fseek(file, 0, SEEK_END) != 0) { fclose(file); return 0; }
            long file_size = ftell(file);
            if (file_size < 14 || (unsigned long)file_size > RB_AUDIO_MAX_MIDI_BYTES || fseek(file, 0, SEEK_SET) != 0) { fclose(file); return 0; }
            size_t size = (size_t)file_size; uint8_t *data = malloc(size);
            if (!data) { fclose(file); return 0; }
            int ok = fread(data, 1, size, file) == size;
            if (fclose(file) != 0) ok = 0;
            rb_audio_midi_event *events = malloc((size_t)RB_AUDIO_MAX_EVENTS * sizeof *events);
            if (!events) { free(data); return 0; }
            int count = 0; uint32_t sequence = 0;
            if (!ok || memcmp(data, "MThd", 4) != 0 || rb_audio_be32(data + 4) < 6u) ok = 0;
            uint32_t header_length = ok ? rb_audio_be32(data + 4) : 0;
            uint16_t format = ok ? (uint16_t)(((uint16_t)data[8] << 8) | data[9]) : 0;
            uint16_t tracks = ok ? (uint16_t)(((uint16_t)data[10] << 8) | data[11]) : 0;
            uint16_t division = ok ? (uint16_t)(((uint16_t)data[12] << 8) | data[13]) : 0;
            if (ok && (format > 1 || !tracks || tracks > 64 || !division || (division & 0x8000u) || header_length > size - 8u)) ok = 0;
            size_t position = ok ? 8u + header_length : size;
            for (uint16_t track = 0; ok && track < tracks; ++track) {
                if (position > size || size - position < 8u || memcmp(data + position, "MTrk", 4) != 0) { ok = 0; break; }
                uint32_t length = rb_audio_be32(data + position + 4); position += 8;
                if (length > size - position || !rb_audio_parse_track(data, position, position + length, events, &count, &sequence)) { ok = 0; break; }
                position += length;
            }
            free(data);
            if (!ok || count == 0) { free(events); return 0; }
            qsort(events, (size_t)count, sizeof *events, rb_audio_event_compare);
            uint64_t previous_tick = 0; uint32_t tempo = 500000u; double frame_position = 0.0;
            for (int i = 0; i < count; ++i) {
                uint64_t tick = events[i].tick;
                frame_position += (double)(tick - previous_tick) * (double)tempo * RB_AUDIO_RATE / ((double)division * 1000000.0);
                if (frame_position > (double)RB_AUDIO_RATE * 600.0) { free(events); return 0; }
                events[i].frame = (uint64_t)(frame_position + 0.5);
                previous_tick = tick;
                if (events[i].kind == 2) tempo = events[i].tempo;
            }
            size_t frames = (size_t)events[count - 1].frame + RB_AUDIO_RATE / 10u;
            int16_t *samples = calloc(frames, sizeof *samples);
            if (!samples) { free(events); return 0; }
            rb_audio_voice voices[32] = {{0}}; int next_voice = 0, event_index = 0;
            for (size_t frame = 0; frame < frames; ++frame) {
                while (event_index < count && events[event_index].frame <= frame) {
                    rb_audio_midi_event *event = &events[event_index++];
                    if (event->kind == 0) {
                        for (int voice = 0; voice < 32; ++voice)
                            if (voices[voice].active && voices[voice].channel == event->channel && voices[voice].note == event->note) voices[voice].active = 0;
                    } else if (event->kind == 1) {
                        int voice = -1;
                        for (int candidate = 0; candidate < 32; ++candidate) if (!voices[candidate].active) { voice = candidate; break; }
                        if (voice < 0) { voice = next_voice; next_voice = (next_voice + 1) % 32; }
                        voices[voice] = (rb_audio_voice){event->channel, event->note, event->velocity, 1, 0.0,
                            6.283185307179586 * 440.0 * pow(2.0, ((double)event->note - 69.0) / 12.0) / RB_AUDIO_RATE};
                    }
                }
                double mixed = 0.0;
                for (int voice = 0; voice < 32; ++voice) if (voices[voice].active) {
                    mixed += sin(voices[voice].phase) * ((double)voices[voice].velocity / 127.0) * 0.12;
                    voices[voice].phase += voices[voice].step;
                    if (voices[voice].phase >= 6.283185307179586) voices[voice].phase -= 6.283185307179586;
                }
                if (mixed > 1.0) mixed = 1.0; else if (mixed < -1.0) mixed = -1.0;
                samples[frame] = (int16_t)(mixed * 32767.0);
            }
            ok = rb_audio_queue(samples, frames);
            free(samples); free(events);
            if (ok) rb_audio_wait();
            return ok;
        }
        static int rb_audio_midi_begin(const char *path, int bpm) {
            if (!path || !*path || strlen(path) >= sizeof rb_audio_midi_path || bpm < 20 || bpm > 300) return 0;
            strcpy(rb_audio_midi_path, path); rb_audio_midi_bpm = bpm; rb_audio_midi_note_count = 0; rb_audio_midi_writing = 1;
            return 1;
        }
        static int rb_audio_midi_note(int channel, int pitch, int velocity, int start_ms, int duration_ms) {
            if (!rb_audio_midi_writing || channel < 0 || channel > 15 || pitch < 0 || pitch > 127 || velocity < 1 || velocity > 127 ||
                start_ms < 0 || duration_ms < 1 || (uint64_t)(unsigned)start_ms + (uint64_t)(unsigned)duration_ms > RB_AUDIO_MAX_SONG_MS ||
                rb_audio_midi_note_count >= RB_AUDIO_MAX_NOTES) return 0;
            uint32_t start = (uint32_t)(((uint64_t)(unsigned)start_ms * (uint64_t)rb_audio_midi_bpm * 480u + 30000u) / 60000u);
            uint32_t end = (uint32_t)(((uint64_t)(unsigned)(start_ms + duration_ms) * (uint64_t)rb_audio_midi_bpm * 480u + 30000u) / 60000u);
            if (end <= start) end = start + 1u;
            int order = rb_audio_midi_note_count * 2;
            rb_audio_write_events[order] = (rb_audio_write_event){start, (uint16_t)order, (uint8_t)channel, (uint8_t)pitch, (uint8_t)velocity, 1};
            rb_audio_write_events[order + 1] = (rb_audio_write_event){end, (uint16_t)(order + 1), (uint8_t)channel, (uint8_t)pitch, 0, 0};
            ++rb_audio_midi_note_count;
            return 1;
        }
        static int rb_audio_midi_save(void) {
            if (!rb_audio_midi_writing) return 0;
            rb_audio_midi_writing = 0;
            int count = rb_audio_midi_note_count * 2;
            qsort(rb_audio_write_events, (size_t)count, sizeof rb_audio_write_events[0], rb_audio_write_compare);
            uint8_t track[8192]; size_t length = 0; uint32_t previous_tick = 0;
            uint32_t micros = 60000000u / (uint32_t)rb_audio_midi_bpm;
            track[length++] = 0; track[length++] = 0xFF; track[length++] = 0x51; track[length++] = 3;
            track[length++] = (uint8_t)(micros >> 16); track[length++] = (uint8_t)(micros >> 8); track[length++] = (uint8_t)micros;
            for (int i = 0; i < count; ++i) {
                uint32_t delta = rb_audio_write_events[i].tick - previous_tick; uint8_t encoded[4]; int bytes = 0;
                encoded[bytes++] = (uint8_t)(delta & 0x7Fu);
                while ((delta >>= 7) != 0) encoded[bytes++] = (uint8_t)((delta & 0x7Fu) | 0x80u);
                while (bytes) track[length++] = encoded[--bytes];
                rb_audio_write_event *event = &rb_audio_write_events[i];
                track[length++] = (uint8_t)((event->on ? 0x90u : 0x80u) | event->channel);
                track[length++] = event->note; track[length++] = event->velocity;
                previous_tick = event->tick;
            }
            track[length++] = 0; track[length++] = 0xFF; track[length++] = 0x2F; track[length++] = 0;
            FILE *file = fopen(rb_audio_midi_path, "wb"); if (!file) return 0;
            const uint8_t header[14] = {'M','T','h','d',0,0,0,6,0,0,0,1,1,0xE0};
            uint8_t track_header[8] = {'M','T','r','k', (uint8_t)(length >> 24), (uint8_t)(length >> 16), (uint8_t)(length >> 8), (uint8_t)length};
            int ok = fwrite(header, 1, sizeof header, file) == sizeof header && fwrite(track_header, 1, sizeof track_header, file) == sizeof track_header &&
                fwrite(track, 1, length, file) == length;
            if (fclose(file) != 0) ok = 0;
            return ok;
        }
        static int rb_audio_midi_cancel(void) { int was_writing = rb_audio_midi_writing; rb_audio_midi_writing = 0; rb_audio_midi_note_count = 0; return was_writing; }
        static int rb_audio_close(void) {
            if (rb_audio_midi_writing) rb_audio_midi_cancel();
            rb_audio_wait();
            if (rb_audio_device) { SDL_CloseAudioDevice(rb_audio_device); rb_audio_device = 0; }
            if (rb_audio_owns_subsystem) { SDL_QuitSubSystem(SDL_INIT_AUDIO); rb_audio_owns_subsystem = 0; }
            return 1;
        }
        """;
}
