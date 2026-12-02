# OpenNotch for Windows

OpenNotch is a native .NET 8 WPF utility with a top-center notch or floating island, tray settings, and six tabs. It stays out of the taskbar and does not activate on ordinary clicks. Clicking a text input temporarily enables keyboard focus. Hover for 150 ms (configurable) to expand. To reopen a hidden island, double-click the tray icon.

**Collapse fix:** The island now updates the native window bounds throughout the animation and explicitly commits the compact size. If you are upgrading, exit the previous copy from the tray before launching this one.

## Install from GitHub Releases

Download the latest release from [GitHub Releases](https://github.com/xinjiav2/OpenNotch/releases). Choose **x64** for Intel/AMD PCs or **ARM64** for Windows on Arm. Both editions bundle the .NET runtime; you do not need the SDK or a separate runtime installation.

- **Setup EXE:** Installs for your Windows account without administrator rights, adds a Start menu shortcut, and registers an uninstaller. Exit OpenNotch from the tray before upgrading or uninstalling. Uninstalling preserves your settings, clipboard history and reminders.
- **Portable EXE:** Download and run it directly; no setup or Start menu changes. Use the installer if you want the built-in Start at sign-in option, or put the portable app at a permanent path and name it OpenNotch.exe before enabling startup.
- These builds are unsigned. See the release’s SHA256SUMS.txt to verify the files.

## Build and run from source

1. Use Windows 10 version 2004 (build 19041) or newer, or Windows 11. Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8). For Visual Studio, use VS 2022 17.8 or later with the **.NET desktop development** workload.
2. Extract the source and open PowerShell in the directory containing the solution:

   ~~~powershell
   dotnet restore .\OpenNotch.sln
   dotnet build .\OpenNotch.sln -c Release
   dotnet run --project .\OpenNotch.csproj -c Release
   ~~~

3. Or open `OpenNotch.sln` in Visual Studio and press F5. Right-click the tray icon and select **Settings**. To start at sign-in, use an executable in a stable location; moving it later breaks the startup entry.

A framework-dependent distribution requires the .NET 8 **Windows Desktop Runtime** and **ASP.NET Core Runtime**. The SDK installs the runtimes for local development. The app does not need administrator rights for normal operation.

## Use

- **Media:** Controls the Windows-selected media session. The player decides whether it supplies title/artwork, position and seek control. Album art and playback bars appear in the compact island.
- **Clipboard:** Stores up to 30 entries, including pinned entries; if all 30 are pinned, unpin or remove one to admit new items. An image is saved and copied back as a thumbnail, not its original resolution. Pause or clear clipboard history from the tray. The optional disk copy at `%LOCALAPPDATA%\OpenNotch\clipboard.json` is not encrypted; Windows clipboard opt-outs are respected when provided by the source application.
- **Shelf:** Drop files onto the compact island or the Shelf tab, then drag rows to another app. **Send to Phone** starts an HTTP server on one private LAN IPv4 address with a random, secret URL that expires after ten minutes. Files are served on demand, not uploaded elsewhere. Stop sharing from the tab (removing a file also invalidates the active share). Use a trusted Wi-Fi network: HTTP is not encrypted, and anyone with the link on the reachable network can download the files. If Windows Firewall prompts, allow only on a trusted Private network if you want transfers. The app does not modify firewall rules; guest/AP isolation and some VPNs can prevent downloads.
- **System:** Core Audio volume changes generate events. Battery is sampled, and brightness HUD updates use native Windows power-setting events. Monitors and drivers that do not publish this event show brightness as unavailable. `Ctrl+Alt+M` mutes all available recording endpoints if any are unmuted; otherwise it unmutes them. Windows microphone privacy activity (not sound level) drives the observed live timer; versions or apps that do not expose activity through Windows’ consent store may not appear. Wi-Fi/Bluetooth use Windows Radio APIs when allowed, otherwise their Settings pages. **Do Not Disturb opens the Windows notification settings**; Windows does not expose a supported direct desktop toggle. On Windows 10 this setting is called Focus Assist.
- **Game strip:** Enable in the System tab. CPU/RAM are system-wide. GPU usage depends on LibreHardwareMonitor and the driver, so unsupported readings show a dash. FPS is optional: run [PresentMon](https://github.com/GameTechDev/PresentMon/releases) for one game with live CSV output, then paste the absolute CSV path into Settings. Supported columns: `MsBetweenPresents` or `FrameTime` (milliseconds). FPS shows a dash if data is absent/stale. The utility is a topmost desktop window, not an injected game overlay; use borderless-windowed mode. Exclusive fullscreen and some games may cover it.
- **Widgets and Launcher:** 12/24-hour clock, countdown, persistent reminders, and six local app/shortcut paths, with `Ctrl+Alt+1` through `Ctrl+Alt+6` when available. If another application owns a hotkey, the corresponding on-screen control remains available.
- **Themes:** OLED and Graphite are solid. Acrylic uses the undocumented composition accent API, with a solid fallback if the API rejects it; appearance can vary with Windows, graphics drivers, and transparency settings. The theme is not true Windows 11 Mica.

## Design notes

The redesign uses Apple’s [Human Interface Guidelines](https://developer.apple.com/design/human-interface-guidelines/) as a reference, not as a platform claim:

- [Live Activities](https://developer.apple.com/design/human-interface-guidelines/live-activities): put the active item on the leading side of the compact island and status on the trailing side. Reveal controls in the expanded presentation.
- [Materials](https://developer.apple.com/design/human-interface-guidelines/materials) and [Typography](https://developer.apple.com/design/human-interface-guidelines/typography): separate navigation, controls, and content using restrained surface layers and a clear type hierarchy. Use Windows’ Segoe UI and original vector glyphs; no Apple fonts or SF Symbols are included.
- [Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility) and [Motion](https://developer.apple.com/design/human-interface-guidelines/motion): label icon-only playback controls, provide visual focus states and a Windows high-contrast palette, and keep expansion brief and optional through Windows’ animation setting.

## Build release files

The NSIS source is in the installer directory. Publish each architecture with these options, substituting win-arm64 for win-x64 as needed:

~~~powershell
dotnet publish OpenNotch.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -p:Version=0.1.0 -o out/win-x64
~~~

Use the published OpenNotch.exe as the portable download. Compile installer/OpenNotch.nsi with NSIS 3.11+, setting ARCH, APP_EXE (absolute path to the published EXE), OUTPUT_EXE (absolute path for the setup EXE), and PRODUCT_VERSION. The installer test script takes the folder containing the four release binaries. Run it under a clean Windows profile and specify only the matching architecture unless the test PC supports both.

## Architecture and verification

- `Interop/`: native window positioning, focus, shape, acrylic, clipboard notifications, hotkeys.
- `Services/`: event-driven media/Core Audio, capped clipboard store, LAN sharing, hardware sampling, preferences and startup.
- `ViewModels/`: bindable island state and commands; `Views/`: WPF views, animation, drag/drop and tray interaction.
- Kestrel starts only on demand. GPU sampling is only enabled for telemetry, animation is disabled when not needed, and media uses session notifications. A <20 MB working-set ceiling is not guaranteed for WPF, WinRT and the Windows desktop runtime.

Run a Windows smoke test. It checks native window dimensions after normal and interrupted animations, opens all tabs and Settings, and writes compact and expanded PNG previews using synthetic media. The network test binds loopback only:

~~~powershell
dotnet build -c Release
$exe = (Resolve-Path '.\bin\Release\net8.0-windows10.0.19041.0\OpenNotch.exe').Path
Start-Process $exe -ArgumentList '--smoke-test' -Wait
Get-Content (Join-Path (Split-Path $exe) 'smoke-result.txt')
~~~

To sample idle resource use after a Release build, close OpenNotch and run `.\Measure-Idle.ps1`. The measurement mode disables clipboard capture and global hotkeys and does not change preferences. Working set is the total resident process memory, not just managed allocations.

For hardware validation, manually test media playback/seek, mic mute and use detection, hotkey availability, window focus in a borderless game, clipboard pins, multiple-monitor DPI, and a physical phone download.
