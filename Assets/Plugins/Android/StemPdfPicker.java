package vn.langkinhstem.cast;

import android.app.Activity;
import android.app.Fragment;
import android.content.Context;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;

/** Read-only user-selected PDF. No storage permission or video handling. */
public final class StemPdfPicker {
    private static final long LIMIT = 32L * 1024 * 1024;
    private static long epoch;
    private static String status = "cancel";
    private static File cached;
    private static boolean dialog;
    public static synchronized String state() { return status; }
    public static synchronized String path() { return cached == null ? "" : cached.getAbsolutePath(); }
    private static void clear() { if (cached != null) { cached.delete(); cached = null; } }
    public static synchronized void cancel() { ++epoch; clear(); status = "cancel"; }
    private static synchronized void fail(long token, String value) {
        if (epoch == token) status = value;
    }
    public static synchronized boolean open(Activity activity) {
        if (activity == null || dialog || "pending".equals(status)) return false;
        clear();
        final long token = ++epoch;
        status = "pending";
        dialog = true;
        activity.runOnUiThread(() -> {
            try {
                PickerFragment f = (PickerFragment)activity.getFragmentManager().findFragmentByTag("stem-pdf-picker");
                if (f == null) {
                    f = new PickerFragment();
                    activity.getFragmentManager().beginTransaction().add(f, "stem-pdf-picker").commitNow();
                }
                f.pick(token);
            } catch (Exception e) {
                synchronized (StemPdfPicker.class) { dialog = false; fail(token, "error"); }
            }
        });
        return true;
    }
    public static final class PickerFragment extends Fragment {
        private long token;
        @Override public void onCreate(Bundle saved) {
            super.onCreate(saved);
            if (saved != null) token = saved.getLong("token");
        }
        @Override public void onSaveInstanceState(Bundle out) {
            super.onSaveInstanceState(out);
            out.putLong("token", token);
        }
        void pick(long t) {
            token = t;
            Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
            intent.addCategory(Intent.CATEGORY_OPENABLE);
            intent.setType("application/pdf");
            intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            startActivityForResult(intent, 81);
        }
        @Override public void onActivityResult(int request, int result, Intent data) {
            super.onActivityResult(request, result, data);
            if (request != 81) return;
            final long t = token;
            synchronized (StemPdfPicker.class) {
                dialog = false;
                if (epoch != t) return;
            }
            Uri uri = data == null ? null : data.getData();
            Activity activity = getActivity();
            if (result != Activity.RESULT_OK || uri == null || activity == null) {
                fail(t, "cancel"); return;
            }
            Context context = activity.getApplicationContext();
            new Thread(() -> copySelected(context, uri, t), "stem-pdf-reader").start();
        }
    }
    private static void copySelected(Context context, Uri uri, long token) {
        File temp = null;
        try {
            temp = File.createTempFile("stem-doc-", ".pdf", context.getCacheDir());
            try (InputStream in = context.getContentResolver().openInputStream(uri);
                 FileOutputStream out = new FileOutputStream(temp)) {
                if (in == null) throw new java.io.IOException();
                byte[] signature = new byte[5];
                int used = 0;
                while (used < 5) {
                    int n = in.read(signature, used, 5 - used);
                    if (n <= 0) throw new java.io.IOException();
                    used += n;
                }
                if (signature[0]!=37 || signature[1]!=80 || signature[2]!=68 || signature[3]!=70 || signature[4]!=45)
                    throw new java.io.IOException();
                out.write(signature);
                byte[] bytes = new byte[32768];
                long total = 5;
                int n;
                while ((n = in.read(bytes)) != -1) {
                    synchronized (StemPdfPicker.class) { if (epoch != token) return; }
                    total += n;
                    if (total > LIMIT) throw new java.io.IOException();
                    out.write(bytes, 0, n);
                }
            }
            synchronized (StemPdfPicker.class) {
                if (epoch != token) return;
                clear();
                cached = temp; temp = null; status = "ready";
            }
        } catch (Exception e) { fail(token, "error"); }
        finally { if (temp != null) temp.delete(); }
    }
}
