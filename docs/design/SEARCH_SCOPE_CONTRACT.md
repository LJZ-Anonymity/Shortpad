# Search scopes and responsiveness contract

Default input searches Shortpad actions. `#` or `/app` searches installed applications on demand. `@` or `/win` searches currently open top-level windows by title or process name. `*` remains a window alias. A standalone `/` lists available scopes for arrow-key and Enter selection. Full-width leading symbols are accepted. Escape a literal prefix with a backslash. URLs and explicit web search remain available for ordinary input.

Hold F1 to show the in-window help overlay, release to hide it. Deactivation, focus leaving the window and close clear the overlay. IME composition retains control of its keys. Escape dismisses the scope picker or closes the search window.

The action index loads in the background and is invalidated after committed action changes. Warm action queries bypass the 100ms cold/provider debounce. Cancellation and generation checks discard stale results; old buttons are disabled pending a new result. Window activation checks handle, process ID and title. Application icons are carried from the application index, with a generic fallback when unavailable. Configuration restore occurs at restart, rebuilding the index.

Target hot input-to-first-result p95 below 30ms. Measure at least 30 cold and warm samples in an isolated WPF window before claiming the target.
