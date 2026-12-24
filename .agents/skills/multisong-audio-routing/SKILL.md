---
name: multisong-audio-routing
description: Implement or diagnose MultiSong WASAPI capture, device rendering, EQ, Bluetooth clock drift, and acoustic delay calibration.
---

Read [Architecture](../../../docs/architecture.md). Trace endpoint IDs through source selection, fan-out, and rendering. Reject an output that shares the loopback source ID. The Windows mixer owns application assignment and MultiSong owns rendering.

Treat acoustic delay and buffer drift independently. Preserve the distinction between measured and estimated delay and keep manual trim separate. Review callback allocation and ownership after changing DSP. Exercise stop, route replacement, source silence, and output loss after changing stream lifetime.
