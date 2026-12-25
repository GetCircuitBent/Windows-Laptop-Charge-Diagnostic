# Intel Laptop Charge Diagnostic
A small Windows app for laptops that are plugged in but slow, not charging, or both. It shows what the charger, battery, and CPU are doing right now, and it helps clear the throttling.

![The app showing a throttled laptop, using simulated readings](Images/Throttled.png)

Some laptops slow the CPU sharply and refuse to charge when they cannot identify the charger. The cause can be the charger, the charging port, its cable, or the motherboard. Windows gives no clear sign of it, so the laptop just seems slow.

## What It Shows
- **Charger:** plugged in or unplugged
- **Battery:** percentage, and whether it is charging
- **CPU Throttled To:** the speed the CPU is stuck at, or Not Throttled
- **CPU Speed Now:** the live speed, as a percentage of the CPU's rated speed; a low number is normal when the laptop is idle

## What the Buttons Do
- **Replug Guide** walks you through unplugging and reconnecting the charger, then checks whether it worked. Try this first. It is the only option here that can also restore charging.
- **Remove Throttling** starts [ThrottleStop](https://www.techpowerup.com/download/techpowerup-throttlestop/), a separate program that can make the CPU ignore the slowdown signal. The button stays gray unless the CPU is throttled, and it asks before doing anything.

## Compatibility
| Feature | Works On |
|---|---|
| Status display and Replug Guide | Windows laptops that report battery status to Windows, any brand |
| Remove Throttling | Intel processors only; generally 11th generation and older |

Nothing in the app is specific to one brand or model. It has been tested on **one** laptop so far: an Alienware 15 R2 with an Intel Core i7-6700HQ and Windows 10. Reports from other laptops are welcome.

## Install
There is nothing to install. The app builds with the compiler that is already part of Windows.

1. Download this repo and unzip it.
2. In PowerShell, from that folder, run:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```

3. Open `ChargeDiagnostic.exe`.

## Set Up Remove Throttling (Optional)
> [!WARNING]
> ThrottleStop's driver has a known security flaw, [CVE-2025-7771](https://nvd.nist.gov/vuln/detail/CVE-2025-7771), that malware has used. We have not found a confirmed fix. The slowdown signal it turns off, BD PROCHOT, can also be a real overheating or power warning. Use it only as a stopgap.

ThrottleStop is not included here.

1. Download ThrottleStop from [TechPowerUp](https://www.techpowerup.com/download/techpowerup-throttlestop/).
2. Put `ThrottleStop.exe` in a folder named `ThrottleStop`, next to `ChargeDiagnostic.exe`.
3. The first time you use the button, uncheck **BD PROCHOT** in ThrottleStop and press **Save**.

Restarting Windows turns the signal back on. Windows virtualization-based security may stop ThrottleStop from working.

## Known Limits
- Remove Throttling has not yet been tested on a laptop that was actually throttled.
- The app treats a CPU speed that stays completely flat as throttled. A Windows power plan that caps the CPU speed can look the same.
- Windows can take a few minutes to update the battery reading.

---

Copyright (C) 2026 Get Circuit Bent LLC. Licensed under the [GNU General Public License v3.0](LICENSE). Contact: info@getcircuitbent.com
