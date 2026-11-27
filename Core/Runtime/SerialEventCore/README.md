# SerialEventCore

SerialEventCore watches an already-open SerialCore handle during `SerialEventPoll` and invokes its data callback on the polling thread. It supports C and Pascal parameterless callbacks. Reads are bounded by the selected timeout, and incoming UTF-8 data is available as a text chunk.

This is polling, not an independent background worker. Keep polling in the application event loop, and apply message framing in the serial protocol when messages can span reads. Binary serial framing is not currently exposed by this text API.
