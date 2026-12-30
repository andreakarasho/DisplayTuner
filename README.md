# Display Tuner

A Windows app that adjusts screen gamma, brightness and colors, with presets and automatic per-game profiles. It works through Windows, driver and monitor settings: no overlay, and games are never modified.

![Display Tuner window](screenshot.png)

The user interface is available in English and Italian. It follows the Windows language, and you can change it under **Options → Language**.

## Features

- **Light:** gamma, exposure, brightness, contrast, black point, shadows, highlights and a drawable tone curve.
- **Color:** temperature (1000–10000K), tint, and separate red, green and blue channels.
- **NVIDIA only:** digital vibrance, black and white, and filters for protanopia, deuteranopia and tritanopia.
- **Sharpness:** uses the monitor's own control, if it is available over DDC/CI.
- **Presets:** apply them with keyboard shortcuts or the middle and side mouse buttons, even while playing. Export and import them as JSON files.
- **Per-game profiles:** a preset turns on when the program starts. When it closes, your previous settings come back.
- **Eye care:** soft white, night mode and dimming, on top of any preset.
- **Multiple displays:** adjust them together or one at a time.

## Requirements

- 64-bit Windows 10 or 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build; the .NET 10 Desktop Runtime is enough to run it

## Build and run

```powershell
git clone https://github.com/andreakarasho/DisplayTuner.git
cd DisplayTuner
dotnet publish DisplayTuner -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o app
.\app\DisplayTuner.exe
```

Use `--tray` to start with only the notification area icon.

## Usage

- Double-click a slider to reset it.
- Closing the window only hides it, and your adjustments stay active. To quit and restore the original colors, right-click the notification area icon and choose **Exit**.
- **Vibrance** at 0 means the value already set in the NVIDIA control panel.
- Windows may reject extreme adjustments. The app then applies the closest accepted one and tells you. **Options → Extended gamma** removes the limit by writing `GdiIcmGammaRange` to the registry. This needs administrator rights and a restart.

Settings are stored in `%APPDATA%\DisplayTuner`. While the screen is modified, that folder also holds `recovery.json` with the original values. If the app ends unexpectedly, it recovers them the next time it starts.

## Limitations

- **HDR is not supported:** results are unreliable while HDR is on.
- Vibrance and filters rely on undocumented NVIDIA functions, so a driver update could disable them.
- AMD saturation is not supported. Gamma-based light and color adjustments do not depend on the graphics card brand.
- Other programs that change gamma, such as f.lux, may conflict with it.
- So far tested only with a single monitor and an NVIDIA RTX 4080.

## Tests

```powershell
dotnet run --project DisplayTuner.Tests
```

`dotnet run --project DisplayTuner.Tests -- hw` tests the real screen: colors change for about two seconds, then return to normal. Quit the app first.

## References

Details of the undocumented NVIDIA functions come from [novideo_srgb](https://github.com/ledoge/novideo_srgb) and [NvAPIWrapper](https://github.com/falahati/NvAPIWrapper). Color blindness simulations use the matrices by Machado et al. (2009).

## License

[GNU General Public License v3.0](LICENSE)
