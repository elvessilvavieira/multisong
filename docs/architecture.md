# Architecture

```mermaid
flowchart LR
    Browser["Chrome or another app"] --> Source["Dedicated Windows playback endpoint"]
    Source --> Capture["WASAPI loopback"]
    Capture --> Master["Master EQ and gain"]
    Master --> Fanout["Shared stereo timeline"]
    Fanout --> A["Elastic queue · delay · EQ · gain"]
    Fanout --> B["Elastic queue · delay · EQ · gain"]
    A --> SpeakerA["WASAPI endpoint A"]
    B --> SpeakerB["WASAPI endpoint B"]
    SpeakerA -.-> Mic["Optional microphone"]
    SpeakerB -.-> Mic
    Mic --> Match["Probe matching and confidence"]
    Match --> A
    Match --> B
```

| Project | Responsibility |
| --- | --- |
| `MultiSong.Core` | EQ preset validation, frequency layouts, JSON compatibility, and acoustic probe matching. Platform independent. |
| `MultiSong.WindowsAudio` | Endpoint discovery, source capture, audio format conversion, fan-out, resampling, EQ, delay, and WASAPI render lifetime. |
| `MultiSong.Calibration` | Lossless probe loading, timestamped microphone capture, repeated measurements, and audible verification. |
| `MultiSong.App` | WPF workflow, localization, selected devices, persistent user settings, EQ editing, and calibration orchestration. |

## Routing

The capture endpoint is selected by its Windows endpoint ID. Each selected playback device opens its own shared-mode WASAPI stream. The router rejects feedback paths by preventing the capture endpoint from also being a playback destination. The Windows Volume Mixer is the entry point for assigning individual application outputs. MultiSong never changes the Windows default endpoint.

## Synchronization

1. **Initial delay** uses relative estimates for selected outputs. A saved acoustic measurement provides a stronger starting point for that group.
2. **Clock drift** is corrected by adjusting each output's resampling ratio using elastic queue occupancy. This compensates for differences in how quickly render streams consume samples.
3. **Acoustic delay** comes from the bundled click and bong on each output, microphone packet timestamps, and repeated waveform matching. Three agreeing passes can end a measurement early, and the five-pass limit tolerates an isolated dropout. The accepted passes must agree within 8 ms on relative timing. Unclear, ambiguous, or interrupted measurements preserve the previous values. Manual trim adjusts the compensation independently.
4. **Acoustic rechecks** are opt-in. During routing, the app schedules a probe after starting or restoring a stream, after a verified route reports repeated underruns, and at a three-minute cadence. A periodic check can finish after two agreeing passes on a previously verified route. Saved timing is marked as unverified after a route change until a new measurement agrees. Bluetooth device containers preserve selected outputs and prior timing when Windows assigns new endpoint IDs.
5. **Resuming after a seek** uses a common presentation deadline when capture returns from a gap or after an output underruns. The WASAPI streams continue rendering silence while the app replaces stale queued frames. Each callback releases the new audio according to its Windows playhead and applies the existing per-output delay. The restart is internal to the app and does not re-pair the speakers or change their saved calibration.

Acoustic matching sees room propagation and wireless speaker latency that Windows stream counters alone cannot measure. An initial delay estimate for two A2DP devices can be similar even if their internal buffering differs considerably.

## Settings and EQ

EQ presets use a versioned JSON document containing a mode and its band gains. Band centers and bandwidth follow the selected mode. Switching modes interpolates the displayed gains on a logarithmic frequency scale. Master processing precedes fan-out so every selected device receives the same master curve. Endpoint EQ and volume apply independently.
