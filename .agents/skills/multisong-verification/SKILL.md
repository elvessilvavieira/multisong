---
name: multisong-verification
description: Verify MultiSong builds, preset behavior, output routing, synchronization, and hardware calibration.
---

Run the release build and deterministic checks from [the contributor guide](../../../AGENTS.md). Use the [hardware matrix](../../../docs/verification.md) for live behavior. Report observed timing, endpoint models, Windows build, and whether acoustic measurements were available. Preserve system volume and mute.

For music routing changes, measure gaps during sustained playback and after repeated short and long seeks. Separate expected probe interruptions from software queue loss and acoustic shifts. Compare extra common latency with the change in playback continuity.
