# Windows Laptop Charge Diagnostic
A small app for Windows laptops that are plugged in but slow, not charging, or both. It shows what the charger, battery, and CPU are doing right now, and it helps clear the throttling.

![The app showing a throttled laptop, using simulated readings](assets/throttled.png)

Some laptops slow the CPU sharply and refuse to charge when they cannot identify the charger. The cause can be the charger, the charging port, its cable, or the motherboard. Windows gives no clear sign of it, so the laptop just seems slow.

## What It Shows
- **Charger:** plugged in or unplugged
- **Battery:** percentage, and whether it is charging
- **CPU Throttled To:** the speed the CPU is stuck at, or Not Throttled
- **CPU Speed Now:** the live speed, as a percentage of the CPU's rated speed; a low number is normal when the laptop is idle

## What the Buttons Do
- **Replug Guide** walks you through unplugging and reconnecting the charger, then checks whether it worked. Try this first. It is the only option here that can also restore charging.
- **Remove Throttling** starts [ThrottleStop](https://www.techpowerup.com/download/techpowerup-throttlestop/), a separate program that can make the CPU ignore the slowdown signal. It asks before doing anything.

The Remove Throttling button changes to match the laptop:

| Button | Meaning |
|---|---|
| **Remove Throttling** (orange) | The CPU is throttled and ThrottleStop is ready |
| **Remove Throttling** (gray) | Nothing to remove right now |
| **Get ThrottleStop** | The laptop looks compatible, and ThrottleStop is the only thing missing |
| **ThrottleStop Unavailable** | This feature cannot be used on this laptop; the app says why |

## Compatibility
| Feature | Works On |
|---|---|
| Status display and Replug Guide | Windows laptops that report battery status to Windows, any brand |
| Remove Throttling | 11th Gen Intel Core processors and older, with Windows Memory Integrity off |

- **Windows 10:** tested
- **Windows 11:** should work, but has not been tested
- **Windows 7 and older:** not supported

Nothing in the app is specific to one brand or model. It has been tested on **one** laptop so far: an Alienware 15 R2 with an Intel Core i7-6700HQ and Windows 10. Reports from other laptops are welcome.

If Memory Integrity is on, leave it on. It protects Windows, and that matters more than this feature.

## Install
1. Download **`WindowsLaptopChargeDiagnosticSetup.exe`** from the [latest release](https://github.com/GetCircuitBent/Windows-Laptop-Charge-Diagnostic/releases/latest).
2. Open it and press **Install**.

It installs for your account only, so it does not need administrator approval. The app is then in the Start menu.

The installer is not signed, so Windows may show "Windows protected your PC." To continue, select **More info**, then **Run anyway**. Each release lists the file's SHA-256 checksum, so you can confirm that your download is intact.

To remove the app, use **Apps** in Windows Settings. Uninstalling leaves any files you added, such as ThrottleStop.

### Build It Yourself
The app and its installer build with the compiler that is already part of 64-bit Windows. Download this repo, unzip it, and run this in PowerShell from that folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

To run the app without installing it, open `ChargeDiagnostic.exe`.

## Set Up Remove Throttling (Optional)
> [!WARNING]
> ThrottleStop's driver has a known security flaw, [CVE-2025-7771](https://nvd.nist.gov/vuln/detail/CVE-2025-7771), that malware has used. We have not found a confirmed fix. The slowdown signal it turns off, BD PROCHOT (bidirectional processor hot), can also be a real overheating or power warning. Use it only as a stopgap.

ThrottleStop is not included here.

1. Download ThrottleStop from [TechPowerUp](https://www.techpowerup.com/download/techpowerup-throttlestop/).
2. Put `ThrottleStop.exe` in a folder named `ThrottleStop`, next to `ChargeDiagnostic.exe`. If you used the installer, that is `%LOCALAPPDATA%\Programs\Windows Laptop Charge Diagnostic\ThrottleStop`.
3. The first time you use the button, uncheck **BD PROCHOT** in ThrottleStop and press **Save**.

Restarting Windows turns the signal back on. Other Windows security features may still stop ThrottleStop from working.

## Known Limits
- Remove Throttling has not yet been tested on a laptop that was actually throttled.
- The app treats a CPU speed that stays completely flat as throttled. A Windows power plan that caps the CPU speed can look the same.
- Windows can take a few minutes to update the battery reading.

## Credits
- [ThrottleStop](https://www.techpowerup.com/download/techpowerup-throttlestop/) is made by Kevin Glynn and published by TechPowerUp. It is not part of this project.
- The app uses the fonts VCR OSD Mono and Saira. Saira is licensed under the [SIL Open Font License 1.1](assets/fonts/Saira-OFL.txt).

---

Copyright (C) 2026 Get Circuit Bent LLC. Licensed under the [GNU General Public License v3.0](LICENSE). Contact: info@getcircuitbent.com
