# MultiSong

MultiSong routes audio from Chrome or another Windows application to multiple playback devices. Each device has its own volume, equalizer, and delay compensation. The interface is available in English, Portuguese (Brazil), Spanish, and French.

## Run on Windows

Build from source with the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) on Windows 11.

```powershell
dotnet build MultiSong.slnx -c Release
dotnet run --project src/MultiSong.App -c Release
```

1. Pair both speakers and confirm each appears as an available playback device.
2. In Windows **Settings → System → Sound → Volume mixer**, assign Chrome or the app you want to mirror to a dedicated source endpoint. A virtual cable such as [VB-CABLE](https://vb-audio.com/Cable/) provides a silent playback endpoint. Choose **CABLE Input** in Windows and in MultiSong when using that driver. For system audio instead, assign the chosen source endpoint as the Windows default yourself.
3. In MultiSong, choose that source, enable the physical outputs, and start routing. Each output receives the same stream. Any app assigned to the chosen source endpoint is included.
4. MultiSong estimates relative delay and continuously corrects buffer drift. For a more precise offset, select a built-in or USB microphone and start **Auto calibrate**. The bundled Kenney click and bong also work with **Listen to test**. No separate sound download is needed. [Probe attribution](src/MultiSong.App/Assets/NOTICE.md)
5. Enable **Maintain speaker alignment** to measure again after reconnects, detected stream instability, and every three minutes while routing. Each check temporarily replaces the source audio with the test pulse and uses the selected microphone. You can keep this option off and trigger a check manually.

Use the master equalizer or an individual speaker's equalizer. The three layouts expose 3, 10, and 31 bands. Export and import presets as versioned JSON. Windows endpoint names are shown as reported by the operating system.

## Bluetooth timing

The Bluetooth connection must sustain concurrent playback endpoints. The automatic estimator accounts for transport category and available endpoint timing. The microphone can measure the full acoustic path, including delay inside each speaker. A speaker's buffering can change after reconnects. Measuring again or adjusting the saved trim can recover alignment. Holding the earlier output to match the later one adds playback latency, which can affect video lip sync.

If Windows reports `0x8889000F` while opening an output, test each speaker on its own, then test the pair. If either speaker works alone and Windows rejects whichever is opened second, it is failing before MultiSong can send any audio to that output. A Bluetooth speaker paired alongside a wired or USB output can help isolate a simultaneous Bluetooth playback problem.

## Development

- [Architecture](docs/architecture.md)
- [Hardware and deterministic verification](docs/verification.md)
- [Contributor guide and Codex workflows](AGENTS.md)
