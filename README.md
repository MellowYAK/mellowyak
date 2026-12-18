# Hey Yak · Windows companion

A small animated yak beside the Windows taskbar. Click to dictate, right-click to type, or double-click its notification icon to reopen it. The first source preview supports one request at a time.

![Yak poses](mascot.png)

## Running the source preview

1. Use Windows x64 with .NET Framework 4.8, Python 3.12 with the py launcher, and a running Ollama service with a local model. The initial model name is `qwen2.5:7b`. Install it with `ollama pull qwen2.5:7b` or choose an installed model in Settings.
2. Run `setup.cmd` from the source directory. It calls `build.cmd`, creates a per-user Python environment, installs dependencies and launches the companion. Later, launch `dist\HeyYak.exe` with worker.py beside it.
3. Select a window and review the dictated or typed request before sending. Try asking which tabs are visible, or asking to select a named tab. Review the exact proposal. Stop cancels a pending proposal. Check the target if interrupted after approval.

Settings include reduced motion, model name, Windows speech recognizer and interface language. Restart for a language change. English, Russian, Spanish and Hebrew UI labels are included. Recognition depends on installed compatible Windows dictation engines. Model answers and UI Automation labels may use other languages.

## Scope and privacy

The host displays 16 motion frames plus resting and reaction artwork. It stops animation ticks while hidden. A separate task worker reads a bounded set of visible UI Automation controls, skips controls marked as passwords and sends the request and selected window data to Ollama on loopback. Choose a trusted local model and avoid sensitive windows. Remote-backed models can transmit data. Model service retention is separate from this application.

The worker can answer, select a tab or list item, toggle a checkbox or fill an empty compatible Edit field. Enable **Read only** to block all UIA changes for the request. This switch resets when the app exits. Reading still sends visible control data to the selected model.

A request can include up to six approved changes in one window. Each step uses fresh control references. The worker reads back the control before asking the model what to do next. A repeated operation on the same runtime ID stops the task. Verified steps appear in a temporary activity list until the next request or exit. Model replies are shown separately. A changed window title can end the task. There is no automatic retry after an uncertain outcome. Readback checks the control state only. The companion stores preferences and the Python environment under %LOCALAPPDATA%\HeyYak. It does not write conversation history.

Source preview only. Windows build, animation smoothness, resource use and desktop execution remain unverified. The historical DISCLAIMER.md is preserved from the previous product.
