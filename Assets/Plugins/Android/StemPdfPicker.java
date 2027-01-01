package vn.langkinhstem.cast;

import android.app.Activity;
import android.app.Fragment;
import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Matrix;
import android.graphics.pdf.PdfRenderer;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.ParcelFileDescriptor;
import android.os.SystemClock;
import android.view.MotionEvent;
import android.view.View;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import java.io.ByteArrayInputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.util.concurrent.Executors;
import java.util.concurrent.ExecutorService;

/** Private MR-01 surfaces only. Two independent owners, one current page per session. No CAST path.
 * Selecting a video keeps the read-only descriptor, never a file copy.
 * PDF decoding and pixel conversion run outside Unity and the Android UI.
 */
public final class StemPdfPicker {
    private static final long LIMIT = 32L * 1024 * 1024;
    private static final Handler UI = new Handler(Looper.getMainLooper());
    private static final ExecutorService IO = Executors.newSingleThreadExecutor(r -> {
        Thread t = new Thread(r, "stem-document");
        t.setPriority(Thread.MIN_PRIORITY);
        return t;
    });
    private static long epoch = SystemClock.elapsedRealtimeNanos();
    // Access only while holding the class monitor. A late result cannot own a new tab.
    private static final java.util.Map<Long,Session> sessions=new java.util.HashMap<>(2);
    private static final class Target {
        final android.graphics.RectF bounds;
        final String destination;
        Target(android.graphics.RectF r,String value,float width,float height) {
            bounds=new android.graphics.RectF(r.left/width,r.top/height,r.right/width,r.bottom/height);
            destination=value;
        }
    }
    // Keep API 35 types out of the legacy loader. Never follow a URL while parsing.
    @android.annotation.TargetApi(35)
    private static final class Links35 {
        static java.util.List<Target> read(PdfRenderer.Page page) {
            java.util.ArrayList<Target> links=new java.util.ArrayList<>();
            float w=page.getWidth(), h=page.getHeight();
            for(android.graphics.pdf.content.PdfPageGotoLinkContent link:page.getGotoLinks()) {
                int target=link.getDestination().getPageNumber();
                for(android.graphics.RectF rect:link.getBounds()) {
                    if(links.size()>=256)return links;
                    links.add(new Target(rect,"#"+target,w,h));
                }
            }
            for(android.graphics.pdf.content.PdfPageLinkContent link:page.getLinkContents()) {
                Uri uri=link.getUri();
                if(!allowed(uri)||uri.toString().length()>2048)continue;
                for(android.graphics.RectF rect:link.getBounds()) {
                    if(links.size()>=256)return links;
                    links.add(new Target(rect,uri.toString(),w,h));
                }
            }
            return links;
        }
    }
    public static synchronized String link(long id,int page,float x,float y) {
        Session s=sessions.get(id);
        if(s==null||s.closed||s.page!=page||s.frame!=null||!"pdf".equals(s.state))return "";
        if(s.links==null)return "unsupported";
        if(x>=0 && x<=1 && y>=0 && y<=1)
            for(Target target:s.links)if(target.bounds.contains(x,y))return target.destination;
        return "";
    }
    private static final class Session {
        final long id = ++epoch;
        volatile String state = "pending";
        volatile boolean closed;
        volatile int page, count;
        volatile Frame frame;
        volatile java.util.List<Target> links;
        PdfRenderer pdf;                 // IO only
        ParcelFileDescriptor video;      // IO only
        volatile String videoUrl = "";
        WebView web;                     // UI only
        boolean drawing, dirty, suspended;
        int revision;
    }
    public static final class Frame {
        public final int width, height;
        public final int[] rgba;
        Frame(Bitmap image) {
            width = image.getWidth(); height = image.getHeight();
            rgba = new int[width * height];
            image.getPixels(rgba, 0, width, 0, 0, width, height);
            for (int i=0; i<rgba.length; i++) {
                int c = rgba[i];
                rgba[i] = (c & 0xff00ff00) | ((c & 255) << 16) | ((c >>> 16) & 255);
            }
        }
    }

    public static synchronized String state(long id) { Session current=sessions.get(id);
        return current != null && current.id == id ? current.state : "cancel";
    }
    public static synchronized int page(long id) { Session current=sessions.get(id); return current != null && current.id == id ? current.page : 0; }
    public static synchronized int count(long id) { Session current=sessions.get(id); return current != null && current.id == id ? current.count : 0; }
    public static synchronized String videoUrl(long id) { Session current=sessions.get(id);
        return current != null && current.id == id ? current.videoUrl : "";
    }
    public static synchronized Frame take(long id) { Session current=sessions.get(id);
        if (current == null || current.id != id) return null;
        Frame f = current.frame; current.frame = null; return f;
    }
    public static synchronized void cancel(long id) { Session current=sessions.get(id);
        if (current == null || current.id != id) return;
        Session s = current;
        sessions.remove(id); s.closed = true; s.frame = null;
        UI.post(() -> {
            if (s.web != null) {
                WebView old=s.web;
                s.web=null;
                s.revision++;
                s.dirty=false;
                try { old.stopLoading(); old.clearHistory(); old.clearFormData(); }
                finally { old.destroy(); }
            }
        });
        IO.execute(() -> {
            if (s.pdf != null) try { s.pdf.close(); } catch (Exception ignored) {}
            if (s.video != null) try { s.video.close(); } catch (IOException ignored) {}
        });
    }

    public static synchronized long begin(Activity activity, String kind, String input, int page) {
        if (activity == null || activity.isFinishing() || activity.isDestroyed()) return 0;
        if(sessions.size()>=2)return 0;
        Session s=new Session(); sessions.put(s.id,s);
        if ("web".equals(kind)) UI.post(() -> openWeb(s,activity,input));
        else if ("local".equals(kind)) IO.execute(() -> {
            try {
                File file = new File(input).getCanonicalFile();
                if (!privatePdf(activity,file) || file.length() > LIMIT) throw new IOException();
                openPdf(s,file,page);
            } catch (Exception e) { s.state = "error"; }
        });
        else if ("pdf".equals(kind) || "video".equals(kind)) UI.post(() -> {
            if (s.closed) return;
            try {
                PickerFragment f = (PickerFragment)activity.getFragmentManager().findFragmentByTag("stem-pdf-picker");
                if (f == null) {
                    f = new PickerFragment();
                    activity.getFragmentManager().beginTransaction().add(f, "stem-pdf-picker").commitNow();
                }
                f.pick(s.id,"video".equals(kind));
            } catch (Exception e) { s.state = "error"; }
        });
        else s.state = "error";
        return s.id;
    }
    private static boolean privatePdf(Context c, File file) throws IOException {
        if (!file.isFile() || !file.getName().toLowerCase(java.util.Locale.ROOT).endsWith(".pdf")) return false;
        for (File dir : new File[]{c.getFilesDir(),c.getCacheDir(),c.getExternalFilesDir(null),c.getExternalCacheDir()})
            if (dir != null && file.getPath().startsWith(dir.getCanonicalPath()+File.separator)) return true;
        return false;
    }

    public static final class PickerFragment extends Fragment {
        private long token;
        private boolean video;
        @Override public void onCreate(Bundle saved) {
            super.onCreate(saved);
            if (saved != null) { token=saved.getLong("token"); video=saved.getBoolean("video"); }
        }
        @Override public void onSaveInstanceState(Bundle out) {
            super.onSaveInstanceState(out); out.putLong("token",token);out.putBoolean("video",video);
        }
        void pick(long id, boolean movie) {
            if (token != 0) throw new IllegalStateException();
            Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
            intent.addCategory(Intent.CATEGORY_OPENABLE);
            intent.setType(movie ? "video/mp4" : "application/pdf");
            intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            token=id;video=movie;
            try { startActivityForResult(intent,81); }
            catch (RuntimeException e) { token=0;throw e; }
        }
        @Override public void onActivityResult(int request, int result, Intent data) {
            super.onActivityResult(request,result,data);
            if (request != 81) return;
            long id=token;token=0;
            final boolean movie=video;
            final Session s;
            synchronized (StemPdfPicker.class) { s=sessions.get(id); }
            if (s == null || s.id != id) return;
            Uri uri = data == null ? null : data.getData();
            Activity a = getActivity();
            if (result != Activity.RESULT_OK || uri == null || a == null) {s.state="cancel";return;}
            if (!"content".equals(uri.getScheme())) {s.state="error";return;}
            Context context=a.getApplicationContext();
            IO.execute(() -> {
                if (s.closed) return;
                try {
                    if (!movie) { readSelected(context,uri,s);return; }
                    if (!"video/mp4".equalsIgnoreCase(context.getContentResolver().getType(uri))) throw new IOException();
                    s.video=context.getContentResolver().openFileDescriptor(uri,"r");
                    if (s.video==null || s.video.getStatSize()<=0) throw new IOException();
                    s.videoUrl="file:///proc/self/fd/"+s.video.getFd();
                    s.state="video";
                } catch (Exception e) {s.state="error";}
            });
        }
    }

    private static void readSelected(Context c, Uri uri, Session s) throws IOException {
        // Content providers can return a pipe. PdfRenderer needs a seekable FD.
        File temp=File.createTempFile("stem-doc-", ".pdf", c.getCacheDir());
        ParcelFileDescriptor fd=null;
        try {
            try (InputStream in=c.getContentResolver().openInputStream(uri); FileOutputStream out=new FileOutputStream(temp)) {
                fd=ParcelFileDescriptor.open(temp,ParcelFileDescriptor.MODE_READ_ONLY);
                // No named document remains on cancellation or process death while reading.
                if(!temp.delete())throw new IOException();
                if (in==null) throw new IOException();
                java.io.DataInputStream input=new java.io.DataInputStream(in);
                byte[] magic=new byte[5]; input.readFully(magic);
                if (!java.util.Arrays.equals(magic,new byte[]{37,80,68,70,45})) throw new IOException();
                out.write(magic);
                long total=5;
                byte[] bytes=new byte[32768];
                for(int n; (n=in.read(bytes))!=-1;) {
                    if (s.closed) return;
                    total+=n;
                    if (n==0 || total>LIMIT) throw new IOException();
                    out.write(bytes,0,n);
                }
            }
            if (!s.closed) {
                ParcelFileDescriptor owned=fd;
                fd=null;
                openDescriptor(s,owned,0);
            }
        } finally {
            temp.delete();
            if(fd!=null)fd.close();
        }
    }
    private static void openPdf(Session s,File file,int requested) throws IOException {
        openDescriptor(s,ParcelFileDescriptor.open(file,ParcelFileDescriptor.MODE_READ_ONLY),requested);
    }
    private static void openDescriptor(Session s,ParcelFileDescriptor fd,int requested) throws IOException {
        try {s.pdf=new PdfRenderer(fd);} catch (Exception e) {fd.close();throw new IOException(e);}
        s.count=s.pdf.getPageCount();
        if (s.count<1) throw new IOException();
        render(s,Math.min(Math.max(requested,0),s.count-1));
    }
    public static synchronized boolean go(long id,int page) {
        Session s=sessions.get(id);
        if (s==null || s.id!=id || !"pdf".equals(s.state) || page<0 || page>=s.count || s.frame!=null) return false;
        s.state="pending";
        IO.execute(() -> render(s,page));
        return true;
    }
    private static void render(Session s,int index) {
        if(s.closed)return;
        Bitmap b=null;
        try (PdfRenderer.Page p=s.pdf.openPage(index)) {
            float scale=Math.min(1536f/p.getWidth(),1800f/p.getHeight());
            b=Bitmap.createBitmap(Math.max(1,Math.round(p.getWidth()*scale)),Math.max(1,Math.round(p.getHeight()*scale)),Bitmap.Config.ARGB_8888);
            b.eraseColor(Color.WHITE);
            Matrix m=new Matrix();m.setScale(scale,scale);
            p.render(b,null,m,PdfRenderer.Page.RENDER_MODE_FOR_DISPLAY);
            if(s.closed)return;
            s.links=null;
            if(android.os.Build.VERSION.SDK_INT>=35) {
                try { s.links=Links35.read(p); }
                catch(RuntimeException | LinkageError unavailable) { s.links=null; }
            }
            Frame frame=new Frame(b);
            synchronized(StemPdfPicker.class) {
                if(s.closed)return;
                s.page=index;s.frame=frame;s.state="pdf";
            }
        } catch (Exception | OutOfMemoryError e) {s.state="error";}
        finally {if(b!=null)b.recycle();}
    }

    // The page is laid out in its own software WebView. Never capture an
    // Activity, the camera background, the OS screen, or a video surface.
    private static boolean allowed(Uri u) {
        return u!=null && "https".equalsIgnoreCase(u.getScheme()) && u.getHost()!=null &&
                !u.getHost().isEmpty() && u.getUserInfo()==null && !u.toString().contains("\\");
    }
    private static void openWeb(Session s,Activity activity,String url) {
        if (s.closed) return;
        try {
            if (!allowed(Uri.parse(url))) throw new IllegalArgumentException();
            WebView w=s.web=new WebView(activity);
            WebSettings cfg=w.getSettings();
            cfg.setJavaScriptEnabled(false);
            cfg.setAllowContentAccess(false);
            cfg.setAllowFileAccess(false);
            cfg.setGeolocationEnabled(false);
            cfg.setDomStorageEnabled(false);
            cfg.setMediaPlaybackRequiresUserGesture(true);
            cfg.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
            cfg.setCacheMode(WebSettings.LOAD_NO_CACHE);
            if (android.os.Build.VERSION.SDK_INT >= 26) cfg.setSafeBrowsingEnabled(true);
            android.webkit.CookieManager.getInstance().setAcceptThirdPartyCookies(w,false);
            w.setDownloadListener((url0,agent,disposition,mime,n)->{});
            w.setLongClickable(false);
            w.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
            w.setLayerType(View.LAYER_TYPE_SOFTWARE,null);
            w.setWebViewClient(new WebViewClient(){
                @Override public boolean onRenderProcessGone(WebView view, android.webkit.RenderProcessGoneDetail detail) {
                    if (s.web == view) { s.web=null;s.frame=null;s.state="error";view.destroy(); }
                    return true;
                }
                @Override public boolean shouldOverrideUrlLoading(WebView view,WebResourceRequest request) {
                    return s.closed || !allowed(request.getUrl());
                }
                @Override public WebResourceResponse shouldInterceptRequest(WebView view,WebResourceRequest request) {
                    if (!s.closed && allowed(request.getUrl()) && "GET".equals(request.getMethod())) return null;
                    return new WebResourceResponse("text/plain","utf-8",new ByteArrayInputStream(new byte[0]));
                }
                @Override public void onReceivedHttpError(WebView view,WebResourceRequest req,WebResourceResponse response) {
                    if(req.isForMainFrame())s.state="error";
                }
                @Override public void onReceivedError(WebView view,WebResourceRequest req,WebResourceError error){
                    if(req.isForMainFrame())s.state="error";
                }
                @Override public void onPageStarted(WebView v,String target,Bitmap icon) {
                    s.revision++;s.frame=null;s.state="pending";
                }
                @Override public void onPageFinished(WebView v,String target) {
                    if(s.closed||!allowed(Uri.parse(target))||"error".equals(s.state))return;
                    int rev=s.revision;
                    UI.postDelayed(()->{if(rev==s.revision)drawWeb(s);},160);
                    UI.postDelayed(()->{if(rev==s.revision)drawWeb(s);},850);
                }
            });
            int width=1280,height=768;
            w.measure(View.MeasureSpec.makeMeasureSpec(width,View.MeasureSpec.EXACTLY),
                    View.MeasureSpec.makeMeasureSpec(height,View.MeasureSpec.EXACTLY));
            w.layout(0,0,width,height);
            w.loadUrl(url);
        } catch(Exception | OutOfMemoryError e) {s.state="error";}
    }
    public static synchronized void suspendWeb(long id,boolean suspend) {
        Session s=sessions.get(id);
        if(s==null || s.closed)return;
        UI.post(()->{
            if(s.closed || s.web==null || s.suspended==suspend)return;
            s.suspended=suspend;
            s.revision++;
            s.dirty=false;
            s.frame=null;
            if(suspend) s.web.onPause();
            else {s.web.onResume();if(!"error".equals(s.state))drawWeb(s);}
        });
    }
    private static void drawWeb(Session s) {
        if(s.closed||s.suspended||s.web==null||"error".equals(s.state))return;
        if(s.drawing){s.dirty=true;return;}
        s.drawing=true;
        Bitmap pendingBitmap=null;
        final int rev=s.revision;
        try {
            WebView w=s.web;
            if (w.getWidth()<1 || w.getHeight()<1 || w.getWidth()>1536 || w.getHeight()>1800)
                throw new IllegalStateException();
            final Bitmap b=Bitmap.createBitmap(w.getWidth(),w.getHeight(),Bitmap.Config.ARGB_8888);
            pendingBitmap=b;
            Canvas c=new Canvas(b);
            c.drawColor(Color.WHITE);
            c.translate(-w.getScrollX(),-w.getScrollY());
            w.draw(c);
            IO.execute(()->{
                try {
                    if(s.closed)return;
                    Frame frame=new Frame(b);
                    UI.post(()->{
                        if(s.closed)return;
                        s.drawing=false;
                        if(rev==s.revision && !"error".equals(s.state)) {s.frame=frame;s.state="web";}
                        if(s.dirty){s.dirty=false;drawWeb(s);}
                    });
                }catch(Exception | OutOfMemoryError e){
                    UI.post(()->{s.drawing=false;s.dirty=false;if(!s.closed)s.state="error";});
                } finally {b.recycle();}
            });
        } catch(Exception | OutOfMemoryError e){
            if(pendingBitmap!=null)pendingBitmap.recycle();
            s.drawing=false;s.dirty=false;
            if(!s.closed)s.state="error";
        }
    }
    public static synchronized void navigate(long id,int action,float x,float y) {
        Session s=sessions.get(id);
        if (s==null||s.id!=id||!"web".equals(s.state))return;
        UI.post(()->{
            if(s.closed||s.suspended||s.web==null)return;
            WebView w=s.web;
            if(action==-2){ if(w.canGoBack())w.goBack(); return; }
            if(action==2){ if(w.canGoForward())w.goForward();return; }
            if(action==1||action==-1) w.scrollBy(0,action*w.getHeight()*3/4);
            else if(action==0 && x>=0 && x<=1 && y>=0 && y<=1){
                long t=SystemClock.uptimeMillis();
                for(int a:new int[]{MotionEvent.ACTION_DOWN,MotionEvent.ACTION_UP}){
                    MotionEvent e=MotionEvent.obtain(t,t,a,Math.min(w.getWidth()-1,x*w.getWidth()),Math.min(w.getHeight()-1,y*w.getHeight()),0);
                    try { w.dispatchTouchEvent(e); } finally { e.recycle(); }
                }
            }
            final int rev=s.revision;
            UI.postDelayed(()->{if(rev==s.revision)drawWeb(s);},90);
        });
    }
}
