# Phone Camera

Use an Android phone as the webcam of a Windows 11 PC. It shows up in other programs as **Phone Camera**.
The video goes straight from the phone to the PC (Wi-Fi, hotspot or USB tethering), never over the internet.
Picture only: programs use the PC's own microphone.

## Install
Get both files from [the latest release](https://github.com/edward25m/phone-camera/releases/latest).
1. **PC:** open `PhoneCamera.exe` and click **Yes**.
2. **Phone:** open `PhoneCamera.apk`, install, open it and tap **Start**.
3. The first time, click **Yes** on the PC.

## Notes
Runs at 1280x720. Remove it from Windows Settings > Apps.
The virtual camera is based on [softcam](https://github.com/tshino/softcam) (MIT, see `driver/LICENSE-softcam`).
Every push to `main` builds, tests and publishes both apps.
