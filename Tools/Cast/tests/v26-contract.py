"""Cross-check adapter entry points, scope and fail-closed defaults without a device."""
from pathlib import Path
import re
root = Path(__file__).resolve().parents[3]
def read(path):
    return (root / path).read_text(encoding='utf-8')
apps='Assets/External/Gemini/Scripts/MR01/'
host=read(apps+'Mr01FloatingAppHost.cs')
panel=read(apps+'Mr01AppPanelController.cs')
cast=read(apps+'Mr01CastPanelController.cs')
relay=read(apps+'Mr01WebViewInputRelay.cs')
java=read('Assets/Plugins/Android/StemPdfPicker.java')
calls=set(re.findall(r'picker\.CallStatic(?:<\w+>)?\("(\w+)"',host))
public=set(re.findall(r'public static synchronized \w+ (\w+)\(',java))
assert calls==public=={'state','videoUrl','take','count','page','go','cancel','navigate','begin','link','suspendWeb'}
assert 'picker.CallStatic("suspendWeb",session,paused || parked)' in host
assert 's.web.onPause()' in java and 's.web.onResume()' in java and 's.suspended=suspend' in java
assert 'vn.langkinhstem.cast.StemPdfPicker' in host and 'package vn.langkinhstem.cast;' in java
assert all(f'Get<int>("{prop}")' in host for prop in ('width','height'))
assert 'Get<int[]>("rgba")' in host and 'public final int[] rgba;' in java
assert 's.id!=id' in java and 'if(s.closed)' in java
assert 's.frame = null' in java and 's.video.close()' in java and 's.pdf.close()' in java
assert 'File.createTempFile' in java and 'if(!temp.delete())throw new IOException();' in java and 'if(fd!=null)fd.close()' in java
assert 'getExternalFilesDir(null)' in java and 'getCanonicalFile()' in java
assert 'getPageCount()' in java and 'page>=s.count' in java
assert 'newSingleThreadExecutor' in java and 's.videoUrl="file:///proc/self/fd/"' in java
assert 'setJavaScriptEnabled(false)' in java and 'MIXED_CONTENT_NEVER_ALLOW' in java
assert 'setAllowFileAccess(false)' in java and 'setAllowContentAccess(false)' in java
assert 'setGeolocationEnabled(false)' in java and 'onRenderProcessGone' in java
assert 'uri.Scheme == Uri.UriSchemeHttps' in host and 'UriKind.Absolute' in host
assert 'IsNavigationSurface' in relay and 'IsWebSurface' in relay and 'IsPdfSurface' in relay
assert 'host.OpenMoviePicker()' in panel and 'host.OpenPdfPicker()' in panel
assert 'host.NavigateWeb(0' in panel and 'host.ExplainAndroidApps()' in panel
assert 'void ExplainAndroidApps()' in host and 'android.settings.APPLICATION_SETTINGS' not in host+panel
assert 'v!=m_FallbackVideoPlayer' in host and 'old.prepareCompleted-=VideoPrepared' in host
assert 'OnApplicationPause' in host and 'OnDisable()=>CloseContent()' in host
assert all(x not in host+panel+java for x in ['MediaProjection','MediaRecorder','WebCamTexture','Microphone.Start','ScreenCapture','addJavascriptInterface','W08Cast'])
assert 'TouchScreenKeyboard' not in cast and 'InputField' not in cast
sender=read('Assets/StemCast/W08Cast.cs')
assert 'preWarpMono' in sender and 'if(!permitted||!preWarpMono)' in sender
assert 'I10Classroom.AuraOptInRequested=false' in sender and 'StopCast("pause")' in sender
assert 'PinnedRelay(relayIdentity)' in sender and 'r.redirectLimit=0' in sender
assert 'DesktopPairingProtocol.ShowMark' in sender and 'payload.rtc=true' in sender
assert 'SwitchToJpeg' in sender and 'ChangeTransport' in sender
print('PASS static JNI bridge names, local MR-01 PDF/web/video, CAST privacy and pairing checks. Unity and device execution excluded.')
