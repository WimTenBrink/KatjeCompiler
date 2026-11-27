# EventCore

EventCore provides SDL system, window, keyboard, and mouse events on Windows and Linux. It initializes the fixed-size GraphicsCore window and exposes prefixed `EVENT_*` event codes. The core references GraphicsCore helpers by generated-C symbol; the runtime projects remain independent.

BASIC registers numbered line handlers with `EVENTBIND(eventCode, handlerLine)`, then dispatches one event using `GOSUB EVENTWAIT()` or `GOSUB EVENTPOLL()`. Pascal registers parameterless procedures with `EventBind(eventCode, HandlerName)`. C registers parameterless callbacks with `rb_event_bind(eventCode, handler)`. Poll returns immediately; wait has no timeout and can be stopped from the application's terminal.

Event codes include system quit/window/focus/resize, keyboard press/release/text, mouse motion/button press/button release/wheel. Current event accessors expose the event code, key, modifiers, mouse coordinates/buttons, text, and quit state. See the language-specific manuals and examples in this folder for signatures and source syntax. Native programs require SDL2.
