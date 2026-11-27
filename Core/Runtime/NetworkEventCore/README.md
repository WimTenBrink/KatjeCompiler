# NetworkEventCore

NetworkEventCore watches nonblocking TCP listener handles from NetworkCore and dispatches connected, data, and disconnected events while the application polls. Callbacks run on the thread that calls `NetworkEventPoll`; this core does not create background threads. It supports BASIC line handlers, C callbacks, and Pascal parameterless procedures on Windows and Linux.

Received text is exposed in a bounded 4095-byte buffer. TCP is a byte stream, so applications should define their own message framing (for example newline-terminated messages). Network I/O is unencrypted; do not send secrets without an independently secured channel.
