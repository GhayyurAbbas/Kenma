# Changelog

## 1.1.1 (2026-12-18)

### Fixed
- **"Kenma hit an unexpected error" after a .NET update.** The small `net10-runtime` download uses the .NET
  installed on the PC. When Windows updated .NET while Kenma was running, the old runtime was removed and every
  prompt failed until Kenma was restarted. Kenma now recognizes this and offers to restart itself, keeping your
  settings and history. The main downloads carry their own .NET and were never affected.

### Changed
- The README explains which download to choose.

## 1.1.0 (2026-12-02)

### Added
- **Streaming:** enhanced prompts appear as they're written with the Anthropic, OpenAI, Gemini, OpenRouter, Ollama and LM Studio engines, instead of after a long wait. If an engine fails part-way, its partial text is discarded and the next engine starts fresh. ([#4](https://github.com/GhayyurAbbas/Kenma/issues/4))
- **Update notices:** Kenma checks GitHub once a day and shows a notice when a new version is out, with *What's new*, *Skip this version* and *Later*. It can be turned off in Settings, and nothing about you or your prompts is sent. ([#2](https://github.com/GhayyurAbbas/Kenma/issues/2))
- **About section** in Settings: version, links to GitHub, release notes, bug reports and the license, plus *Copy diagnostics* (version, Windows version and engine; never prompts or keys) for bug reports. ([#3](https://github.com/GhayyurAbbas/Kenma/issues/3))
- Bug report and feature request forms on GitHub.

## 1.0.0

### Changed
- Renamed from Whetstone to **Kenma** (研磨, Japanese for "polishing"), because an existing Mac prompt-optimizer app already uses the Whetstone name. Settings, history, saved API keys and the startup entry migrate automatically.

### Added
- **Engines:** Anthropic API, OpenAI API, Google Gemini API, OpenRouter, Claude Code, Ollama, LM Studio, and an offline no-AI template.
- **Automatic mode and fallback chain.** Uses the first engine that's ready; a failing or slow engine falls back to the next. Results always say which engine answered and why earlier ones were skipped.
- **Offline support.** Cloud engines are skipped instantly when the PC is offline; local models and the template keep working.
- **Status indicator** under the title showing the engine that will be used right now.
- **Settings:** per-engine API key, model picker with *Load models*, server URL for local engines, and a *Test* button.
- Error cards offer **Retry** and **Use offline template**.
- History entries record which engine produced them.
- New logo, the **tag gem**: prompt-tag brackets `< >` closing into a diamond around a polished gem (structure + polish). Drawn in your Windows accent color; mono and color SVGs in `assets/`.

## 0.9.0

### Changed
- Renamed from promptuDX to **Whetstone**; settings and history migrate automatically.
- Windows 11 Fluent design that follows light/dark mode and the accent color.

### Fixed / hardened
- API keys moved from `settings.json` to Windows Credential Manager.
- Requests can be stopped, and time out instead of hanging.
- Configurable show/hide shortcut, with a clear message when another app already uses it.
- Window returns to the primary screen if its saved monitor is gone.
- Crash log and global error handling; the tray app keeps running after unexpected errors.
- Prompt history can be turned off and has a retention period.
- Claude Code runs isolated, and account details are kept out of results.
- Settings and history are written atomically; corrupt files are set aside instead of crashing.
