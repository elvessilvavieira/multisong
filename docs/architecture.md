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
2. **Clock drift** is corrected by adjusting the capture and render resampling ratios using elastic queue occupancy. The **Continuous clock correction** setting can disable those adaptive adjustments live. Nominal sample-rate conversion, speaker delays, and coordinated recovery continue in either mode.
3. **Acoustic delay** comes from the bundled click and bong on each output, microphone packet timestamps, and repeated waveform matching. Three agreeing passes can end a measurement early, and the five-pass limit tolerates an isolated dropout. The accepted passes must agree within 8 ms on relative timing. Unclear, ambiguous, or interrupted measurements preserve the previous values. Manual trim adjusts the compensation independently.
4. **Acoustic rechecks** are opt-in. The app can run a quick microphone check after starting or restoring a route, once capture has been quiet for ten seconds. Playback that resumes cancels the probe and replaces queued test audio. Brief underruns preserve the saved acoustic calibration. Bluetooth device containers preserve selected outputs and prior timing when Windows assigns new endpoint IDs.
5. **Resuming after a seek** prioritizes music continuity. The capture queue targets 200 ms and each output queue targets 240 ms. During a short render underrun, silence still advances the output's source cursor so late samples cannot pull it behind the other outputs. A capture pause keeps the software timeline running. Prolonged render starvation or a stalled routing clock can trigger a shared presentation deadline while the WASAPI streams remain open and retain each output's calibrated delay.
6. **Timing diagnostics** distinguish missing capture data, coordinated restarts, output-queue underruns, and render callbacks delayed over 100 ms. Capture gaps can include user pauses. These counters describe the PC-side pipeline. They do not measure Bluetooth radio strength or acoustic playback.

Acoustic matching sees room propagation and wireless speaker latency that Windows stream counters alone cannot measure. An initial delay estimate for two A2DP devices can be similar even if their internal buffering differs considerably.

## Settings and EQ

EQ presets use a versioned JSON document containing a mode and its band gains. Band centers and bandwidth follow the selected mode. Switching modes interpolates the displayed gains on a logarithmic frequency scale. Master processing precedes fan-out so every selected device receives the same master curve. Endpoint EQ and volume apply independently.
