# Verification

```powershell
dotnet build MultiSong.slnx -c Release
dotnet run --project tests/MultiSong.Checks -c Release --no-build
dotnet publish src/MultiSong.App -c Release -r win-x64 --self-contained true -o artifacts/MultiSong
```

The checks validate EQ band layouts, JSON compatibility under a decimal-comma culture, invalid preset handling, and acoustic matching with numerical fixtures. They open no audio devices.

## Windows hardware matrix

Before testing record the Windows build, the source endpoint, the mic, and both output names. Keep the Windows system volume and mute state as found.

| Scenario | Observe |
| --- | --- |
| Source setup | Assign only the test app to the source. Confirm an app on a different endpoint is excluded. Confirm start rejects the source as an output. |
| Two Bluetooth outputs | Check that both play a locally authorized sample with both enabled. Confirm output volume, EQ, and mute affect only the intended speaker. Confirm master controls affect both. |
| Automatic alignment | Start with the delay estimate. With permission to use the microphone, calibrate and run the audible probe. Record the applied offsets and reported spread. |
| Stability | Replay the probe after prolonged streaming and after reconnecting one speaker. Record the relative acoustic error, invalid measurements, and underruns separately. |
| Manual trim | Adjust one output by a known amount. Confirm the change on the audible probe. Clear the trim and confirm the saved calibrated offset is retained. |
| Disconnect and idle | Disconnect an active output, inspect status, reselect it after reconnect, and verify capture returns after source silence. Repeated start and stop should release endpoint streams. |
| Localization and persistence | Switch among EN, PT, ES, and FR. Restart, verify restored language and settings, then import the same JSON under a second language. |

An untested hardware scenario remains an open verification item even when the solution builds and the deterministic checks pass.
