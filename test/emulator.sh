#!/bin/bash
# Drives the real app like a person would: Start, permissions, menu, address.
set -x
tap() { # tap <text>: finds the on-screen text and taps it
  for i in $(seq 1 15); do
    adb shell uiautomator dump /sdcard/u.xml >/dev/null 2>&1; adb pull -q /sdcard/u.xml u.xml >/dev/null 2>&1
    xy=$(python3 - "$1" <<'P'
import re,sys,xml.etree.ElementTree as E
try: r=E.parse('u.xml').getroot()
except Exception: sys.exit()
for n in r.iter('node'):
    if re.fullmatch(sys.argv[1],n.get('text','') or '',re.I) or re.fullmatch(sys.argv[1],n.get('content-desc','') or '',re.I):
        a=list(map(int,re.findall(r'\d+',n.get('bounds')))); print((a[0]+a[2])//2,(a[1]+a[3])//2); break
P
)
    [ -n "$xy" ] && { adb shell input tap $xy; return 0; }; sleep 1
  done; echo "NOT FOUND: $1"; return 1; }
adb install -r PhoneCamera.apk || exit 1
adb logcat -c
python3 test/fake_pc.py frames.bin 20 > pc.txt 2>&1 & PC=$!
adb shell am start -W -n com.edward.phonecamera/.MainActivity; sleep 3
tap "More" && tap "Type PC address" && sleep 1 && adb shell input text 10.0.2.2 && tap "Save"
sleep 1; adb exec-out screencap -p > s1.png
tap "Start"; tap "While using the app|Allow"; sleep 1; tap "Allow"
sleep 9; adb exec-out screencap -p > s2.png
adb shell input keyevent HOME; sleep 5       # another app open: must keep sending
adb shell am start -n com.edward.phonecamera/.MainActivity; sleep 2
tap "Flip camera"; sleep 3; adb exec-out screencap -p > s3.png
adb shell settings put system accelerometer_rotation 1; adb emu rotate; sleep 4; adb exec-out screencap -p > s4.png
wait $PC; R=$?
tap "Stop"; sleep 2; adb exec-out screencap -p > s5.png
adb logcat -d > logcat.txt; cat pc.txt
grep -E "FATAL EXCEPTION|ANR in com.edward" -A 12 logcat.txt && R=1
exit $R
