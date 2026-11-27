# EventCore for BASIC

EventCore receives SDL window/system, keyboard, and mouse events on Windows and Linux. `EVENTINIT()` opens the fixed-size graphics window. `EVENTBIND(eventCode, handlerLine)` binds an event code to a numbered BASIC subroutine; `EVENTUNBIND(eventCode)` removes bindings. `EVENTPOLL()` returns a matching handler line or zero without waiting. `EVENTWAIT()` waits indefinitely for an event and returns its matching handler line, or zero when that event has no BASIC binding. Call `GOSUB EVENTWAIT()` to dispatch the handler, or use `EVENTPOLL()` from a loop. A zero target is a no-op for dynamic GOSUB.

`EVENTCURRENTCODE()`, `EVENTCURRENTKEY()`, `EVENTCURRENTMODIFIERS()`, `EVENTCURRENTMOUSEX()`, `EVENTCURRENTMOUSEY()`, `EVENTCURRENTMOUSEBUTTONS()`, `EVENTTEXT$()`, and `EVENTQUITREQUESTED()` expose current event data. `EVENTSHUTDOWN()` closes the window. Wait calls have no built-in timeout; stop the native process from its terminal to cancel it.

System codes: `EVENT_SYSTEM_QUIT`, `EVENT_SYSTEM_WINDOW_CLOSE`, `EVENT_SYSTEM_FOCUS_GAINED`, `EVENT_SYSTEM_FOCUS_LOST`, and `EVENT_SYSTEM_RESIZED`. Input codes: `EVENT_KEY_PRESSED`, `EVENT_KEY_RELEASED`, `EVENT_TEXT_INPUT`, `EVENT_MOUSE_MOVED`, `EVENT_MOUSE_BUTTON_PRESSED`, `EVENT_MOUSE_BUTTON_RELEASED`, and `EVENT_MOUSE_WHEEL`.

The runtime depends on SDL2 at native build and run time. The graphics window is not resizable.
