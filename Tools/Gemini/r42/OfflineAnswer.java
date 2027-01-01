package vn.langkinhstem.aura;

import android.content.Context;
import android.os.PowerManager;
import android.os.SystemClock;
import java.util.concurrent.*;
import java.util.function.BooleanSupplier;
import java.util.function.Consumer;

/** Optional answer-only pack. No transcript or model response becomes a command. */
public final class OfflineAnswer {
    private static final ExecutorService worker = new ThreadPoolExecutor(0,1,10,TimeUnit.SECONDS,
        new SynchronousQueue<>(), r -> new Thread(r, "AURA-local-answer"));
    private static final ScheduledThreadPoolExecutor monitor = new ScheduledThreadPoolExecutor(1);
    static { monitor.setRemoveOnCancelPolicy(true); }

    private static boolean cool(Context app) {
        try {
            PowerManager p = (PowerManager)app.getSystemService(Context.POWER_SERVICE);
            return p != null && p.getCurrentThermalStatus() < 2;
        } catch (RuntimeException | LinkageError e) { return false; }
    }

    public static boolean ask(Context app, BooleanSupplier live, String prompt, Consumer<String> reply) {
        if (PackIndex.QWEN.isEmpty() || !cool(app) || !live.getAsBoolean() ||
            prompt==null || prompt.length()>850 || !prompt.startsWith("Bài học: ") || !prompt.contains(" Câu hỏi: "))
            return false;
        long deadline=SystemClock.elapsedRealtime()+7500;
        BooleanSupplier active=() -> live.getAsBoolean() && SystemClock.elapsedRealtime()<deadline && cool(app);
        try {
            worker.execute(() -> {
                String text="";
                ScheduledFuture<?> guard=null;
                try {
                    if (!active.getAsBoolean()) return;
                    String file=PackFiles.model(app).getAbsolutePath();
                    if (!active.getAsBoolean()) return;
                    guard=monitor.scheduleAtFixedRate(() -> {
                        if (!active.getAsBoolean()) NativeAnswer.cancel();
                    }, 50, 100, TimeUnit.MILLISECONDS);
                    int remaining=(int)(deadline-SystemClock.elapsedRealtime());
                    if (remaining>=100) text=NativeAnswer.answer(file,prompt,remaining);
                } catch (Exception | LinkageError e) {
                    text="";
                } finally {
                    if (guard!=null) {
                        guard.cancel(false);
                        try { NativeAnswer.unload(); } catch (LinkageError ignored) {}
                    }
                    if (live.getAsBoolean()) reply.accept(active.getAsBoolean()?text:"");
                }
            });
            return true;
        } catch (RejectedExecutionException busy) { return false; }
    }
}
