# EventCore for Pascal

EventCore receives SDL window/system, keyboard, and mouse events on Windows and Linux. `EventInit()` opens the fixed-size graphics window. Bind an event code to a parameterless procedure with `EventBind(eventCode, HandlerName)`. `EventPoll()` processes one pending event, invokes all matching procedures, and returns its event code or zero. `EventWait()` waits indefinitely for the next event, dispatches matching procedures, and returns the event code. `EventUnbind(eventCode)` removes the registrations. `EventShutdown()` closes the window.

`EventCurrentCode()`, `EventCurrentKey()`, `EventCurrentModifiers()`, `EventCurrentMouseX()`, `EventCurrentMouseY()`, `EventCurrentMouseButtons()`, `EventText()`, and `EventQuitRequested()` expose the event being dispatched. A handler can query these values without parameters. A wait has no built-in timeout; stop the native process from its terminal to cancel it.

System codes: `EVENT_SYSTEM_QUIT`, `EVENT_SYSTEM_WINDOW_CLOSE`, `EVENT_SYSTEM_FOCUS_GAINED`, `EVENT_SYSTEM_FOCUS_LOST`, and `EVENT_SYSTEM_RESIZED`. Input codes: `EVENT_KEY_PRESSED`, `EVENT_KEY_RELEASED`, `EVENT_TEXT_INPUT`, `EVENT_MOUSE_MOVED`, `EVENT_MOUSE_BUTTON_PRESSED`, `EVENT_MOUSE_BUTTON_RELEASED`, and `EVENT_MOUSE_WHEEL`.

The runtime depends on SDL2 at native build and run time. The graphics window is not resizable.
