// Unity 的默认混淆配置保留此包内的 JNI 入口。使用平台 Fragment 接收结果，无需替换 Unity Activity。
package com.unity3d.player;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.net.Uri;
import android.os.CancellationSignal;
import android.os.Handler;
import android.os.Looper;
import android.os.ParcelFileDescriptor;
import android.system.ErrnoException;
import android.system.Os;
import android.system.OsConstants;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.function.BooleanSupplier;

@SuppressWarnings("deprecation")
public final class AstralResourcePicker extends android.app.Fragment {
    private static final int REQUEST = 317;
    private static final int WAITING = -1, CANCELLED = -2, FAILED = -3;
    private static final long MAX_BYTES = 32L << 30;
    private final CancellationSignal signal = new CancellationSignal();
    private volatile boolean closed;
    private volatile int status = WAITING;
    private volatile ParcelFileDescriptor reading;
    private ParcelFileDescriptor ready;

    // 无参数，返回 boolean，只报告待确认的外部打开请求，不访问文档。
    public static boolean hasPending() {
        return AstralZipActivity.pending.get() != null;
    }

    // 无参数，返回 void。取消确认后丢弃当前请求，不调用提供方。
    public static void discardPending() {
        AstralZipActivity.pending.set(null);
    }

    // activity（Activity）为当前 Unity 宿主。返回 Object，取走一个已确认的待处理请求，无请求返回 null。
    public static Object takePending(Activity activity) {
        Uri uri = AstralZipActivity.pending.getAndSet(null);
        if (uri == null) return null;
        AstralResourcePicker picker = new AstralResourcePicker();
        Context app = activity.getApplicationContext();
        new Thread(() -> picker.open(app, uri), "AstralDocument").start();
        return picker;
    }

    // activity（Activity）为当前 Unity 宿主。返回 Object，供主线程轮询本次选择并释放。
    public static Object pick(Activity activity) {
        AstralResourcePicker picker = new AstralResourcePicker();
        activity.runOnUiThread(() -> {
            if (picker.closed) return;
            try {
                activity.getFragmentManager().beginTransaction().add(picker, null).commitNow();
                Intent request = new Intent(Intent.ACTION_OPEN_DOCUMENT)
                        .addCategory(Intent.CATEGORY_OPENABLE)
                        .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                        .setType("*/*");
                picker.startActivityForResult(request, REQUEST);
            } catch (RuntimeException error) { picker.status = FAILED; }
        });
        return picker;
    }

    // request（int）为选择请求号，result（int）为系统返回码，data（Intent）可空。返回 void，异步打开一次只读授权。
    @Override public void onActivityResult(int request, int result, Intent data) {
        if (request != REQUEST || closed) return;
        if (result == Activity.RESULT_CANCELED) { status = CANCELLED; return; }
        Uri uri = data == null ? null : data.getData();
        if (result != Activity.RESULT_OK || uri == null || !"content".equals(uri.getScheme()) || getActivity() == null) {
            status = FAILED;
            return;
        }
        Context app = getActivity().getApplicationContext();
        new Thread(() -> open(app, uri), "AstralDocument").start();
    }

    // app（Context）为应用上下文，uri（Uri）为用户选中的文档。返回 void，在工作线程准备可定位文件。
    private void open(Context app, Uri uri) {
        try (ParcelFileDescriptor input = AstralZipActivity.granted(app, uri)
                ? app.getContentResolver().openFileDescriptor(uri, "r", signal) : null) {
            if (input == null) throw new IOException();
            reading = input;
            if (closed) return;
            ParcelFileDescriptor selected = seekable(input, app.getCacheDir());
            synchronized (this) {
                if (closed) selected.close();
                else ready = selected;
            }
        } catch (IOException | RuntimeException error) { status = FAILED; }
        finally { reading = null; }
    }

    // input（ParcelFileDescriptor）为只读文档，cache（File）为私有缓存目录。返回 ParcelFileDescriptor，普通文件仅复制描述符。
    private ParcelFileDescriptor seekable(ParcelFileDescriptor input, File cache) throws IOException {
        try {
            long length = Os.lseek(input.getFileDescriptor(), 0, OsConstants.SEEK_END);
            if (length <= 0 || length > MAX_BYTES) throw new IOException();
            return ParcelFileDescriptor.dup(input.getFileDescriptor());
        } catch (ErrnoException error) {
            if (error.errno != OsConstants.ESPIPE && error.errno != OsConstants.EINVAL) throw new IOException(error);
        }

        // 管道只按块落盘，保留至少 64 MiB 余量。先解除临时文件名，最后一个描述符关闭或进程退出就回收。
        long limit = Math.min(MAX_BYTES, cache.getUsableSpace() - (64L << 20));
        if (limit <= 0) throw new IOException();
        File file = File.createTempFile("AstralZip", ".tmp", cache);
        try (ParcelFileDescriptor spool = ParcelFileDescriptor.open(file, ParcelFileDescriptor.MODE_READ_WRITE)) {
            if (!file.delete()) throw new IOException();
            try (InputStream source = new ParcelFileDescriptor.AutoCloseInputStream(input);
                 OutputStream target = new ParcelFileDescriptor.AutoCloseOutputStream(ParcelFileDescriptor.dup(spool.getFileDescriptor()))) {
                copy(source, target, limit, () -> closed);
            }
            return ParcelFileDescriptor.dup(spool.getFileDescriptor());
        } finally { if (file.exists()) file.delete(); }
    }

    // source（InputStream）为顺序流，target（OutputStream）为暂存文件，limit（long）为最大字节数，
    // stopped（BooleanSupplier）提供取消信号。返回 void，拒绝空文件、越界和取消后的继续写入。
    static void copy(InputStream source, OutputStream target, long limit, BooleanSupplier stopped) throws IOException {
        byte[] buffer = new byte[128 * 1024];
        long total = 0;
        while (!stopped.getAsBoolean()) {
            int count = source.read(buffer);
            if (count < 0 && total > 0) return;
            if (count <= 0 || count > limit - total || stopped.getAsBoolean()) throw new IOException();
            target.write(buffer, 0, count);
            total += count;
        }
        throw new IOException();
    }

    // 无参数，返回 int。非负值为交给 C# 独占的文件描述符，负值依次表示等待、取消、失败。
    public synchronized int take() {
        if (ready == null) return status;
        int fd = ready.detachFd();
        ready = null;
        return fd;
    }

    // 无参数，返回 void。终止打开或管道复制，释放未移交的描述符和选择结果接收器。
    public void release() {
        synchronized (this) {
            if (closed) return;
            closed = true;
            if (ready != null) {
                try { ready.close(); } catch (IOException ignored) { }
                ready = null;
            }
        }
        signal.cancel();
        ParcelFileDescriptor input = reading;
        if (input != null) try { input.close(); } catch (IOException ignored) { }
        new Handler(Looper.getMainLooper()).post(() -> {
            if (isAdded()) getFragmentManager().beginTransaction().remove(this).commitAllowingStateLoss();
        });
    }

    // 无参数，返回 void。宿主销毁后不再保留任何悬挂请求。
    @Override public void onDestroy() {
        status = FAILED;
        release();
        super.onDestroy();
    }
}
