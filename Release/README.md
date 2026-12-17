# ZSim downloads

Ready-to-install builds of ZSim. You do not need Unity or any developer tool to use them.

| File | For | SHA-256 |
|---|---|---|
| [ZSim-1.0.1-Windows-Setup.exe](ZSim-1.0.1-Windows-Setup.exe) | Windows 10 or 11, 64-bit | `1278c4a5f1d5a30c3becfc4d00eb833b72ff928014303902d4c53a5eb04097ac` |
| [ZSim-1.0.1.apk](ZSim-1.0.1.apk) | Android 10 or later, 64-bit (arm64) | `7b24d997a71f5f5135eee310a5c05993174d8db8dea11e5d14c12fa4e7fc1117` |

The same files are attached to the [1.0.1 release](https://github.com/Versa-Design/ZSim/releases) of this repository.

## Windows

1. Download `ZSim-1.0.1-Windows-Setup.exe` (open the file above, then **Download raw file**).
2. Run it. It installs for your user only, without administrator rights, and adds ZSim to the Start menu.
3. The installer is not code-signed yet. If Windows SmartScreen says "Windows protected your PC", choose
   **More info**, then **Run anyway**.

To remove ZSim, use **Settings > Apps > Installed apps > ZSim > Uninstall**.

## Android

1. Download `ZSim-1.0.1.apk` on the phone or tablet.
2. Open it and allow installing apps from that source when Android asks.
3. Give ZSim the Bluetooth (nearby devices) permission when it asks, so it can find the bike.

## Checking a download

The SHA-256 of what you downloaded should match the table. On Windows:

```powershell
Get-FileHash .\ZSim-1.0.1-Windows-Setup.exe -Algorithm SHA256
```

## Using a bike

ZSim works with the Zycle ZBike 2.0 and ZBike Infinity over Bluetooth. Without a bike, the Demo entry on the Home
screen rides a simulated bike so you can look around.

These builds are provided as they are, without warranty; see [LICENSE](../LICENSE) and [NOTICE](../NOTICE).
