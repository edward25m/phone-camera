"""Opens the camera in a real browser, the way an exam page would."""
import sys, time, json, threading, http.server
from selenium import webdriver
from selenium.webdriver.chrome.options import Options as C
from selenium.webdriver.edge.options import Options as E
http.server.SimpleHTTPRequestHandler.log_message = lambda *a: None
open('cam.html', 'w').write('<body style="margin:0"><video id=v autoplay playsinline muted width=1280></video>')
threading.Thread(target=http.server.ThreadingHTTPServer(('127.0.0.1', 8123), http.server.SimpleHTTPRequestHandler).serve_forever, daemon=True).start()
JS = """const done=arguments[arguments.length-1];(async()=>{try{
await navigator.mediaDevices.getUserMedia({video:true}).then(s=>s.getTracks().forEach(t=>t.stop()));
const ds=(await navigator.mediaDevices.enumerateDevices()).filter(d=>d.kind=='videoinput');
const d=ds.find(x=>x.label.includes('Phone Camera'));
const s=await navigator.mediaDevices.getUserMedia({video:{deviceId:{exact:d.deviceId},width:{ideal:1280},height:{ideal:720}}});
v.srcObject=s;await v.play();await new Promise(r=>setTimeout(r,1500));
const a=v.getVideoPlaybackQuality().totalVideoFrames;await new Promise(r=>setTimeout(r,5000));
const b=v.getVideoPlaybackQuality().totalVideoFrames;
const c=document.createElement('canvas');c.width=v.videoWidth;c.height=v.videoHeight;const g=c.getContext('2d');g.drawImage(v,0,0);
const px=(x,y)=>Array.from(g.getImageData(x,y,1,1).data).slice(0,3);
done({cams:ds.map(x=>x.label),w:v.videoWidth,h:v.videoHeight,fps:(b-a)/5,left:px(200,200),right:px(1000,200)});
}catch(e){done({err:String(e)})}})()"""
ok = True
for name, opt, drv in (('chrome', C(), webdriver.Chrome), ('edge', E(), webdriver.Edge)):
    opt.add_argument('--use-fake-ui-for-media-stream'); opt.add_argument('--window-size=1300,850')
    d = drv(options=opt); d.set_script_timeout(60); d.get('http://127.0.0.1:8123/cam.html')
    r = d.execute_async_script(JS); d.save_screenshot(name + '.png'); d.quit(); print(name, json.dumps(r), flush=True)
    good = not r.get('err') and r['w'] == 1280 and r['h'] == 720 and r['fps'] > 20
    if len(sys.argv) > 1 and good: good = r['left'][0] > 150 and r['left'][2] < 90 and r['right'][2] > 150 and r['right'][0] < 90
    ok &= good
sys.exit(0 if ok else 1)
