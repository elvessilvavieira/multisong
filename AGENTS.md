# MultiSong contributor guide

Use English for source, documentation, diagnostics intended for developers, and repository instructions. User-visible strings ship together in English, Brazilian Portuguese, Spanish, and French.

Read [Architecture](docs/architecture.md) before changing capture, rendering, or synchronization. The app owns presentation and persistence. The Windows audio adapter owns endpoints and stream workers. The core owns platform-independent signal and preset logic.

MultiSong is primarily for listening to music. Prioritize uninterrupted playback and alignment between speakers. Additional common latency is acceptable when it absorbs capture gaps or keeps the outputs stable. Preserve measured relative delays through seeks and brief pauses. Record the reason for any automatic recovery or acoustic probe so playback cuts can be traced.

Run `dotnet build MultiSong.slnx -c Release` and `dotnet run --project tests/MultiSong.Checks -c Release` for relevant changes. Hardware playback is a separate verification step. Use an authorized test clip or a quiet endpoint and keep system volume and mute unchanged. Record the exact devices and results when reporting hardware coverage.

Use the repository's Windows audio, localization, and verification specialists for scoped work. Their skills contain the project-specific checks.
