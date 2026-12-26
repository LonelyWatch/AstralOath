package com.unity3d.player;

import android.app.Activity;
import android.content.ClipData;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ProviderInfo;
import android.net.Uri;
import android.os.Bundle;
import android.os.Process;
import java.util.concurrent.atomic.AtomicReference;

// 仅转交用户在文件管理器中选择的文档。Unity 单任务宿主收到临时授权后，仍由启动页决定何时确认和读取。
public final class AstralZipActivity extends Activity {
    static final AtomicReference<Uri> pending = new AtomicReference<>();

    // action（String）为请求动作，scheme（String）为 URI 协议，type（String）为 MIME 类型，flags（int）为授权标记。
    // 返回 boolean，仅允许明确授予读取权限的 ZIP 查看请求。
    static boolean accepts(String action, String scheme, String type, int flags) {
        return Intent.ACTION_VIEW.equals(action) && "content".equals(scheme)
                && ("application/zip".equals(type) || "application/x-zip-compressed".equals(type))
                && (flags & Intent.FLAG_GRANT_READ_URI_PERMISSION) != 0;
    }

    // app（Context）为本应用，uri（Uri）为外部文档。返回 boolean，只接受其他 UID 的提供方和有效的显式 URI 读授权。
    static boolean granted(Context app, Uri uri) {
        if (uri == null || !"content".equals(uri.getScheme()) || !uri.isHierarchical()) return false;
        String authority = uri.getAuthority();
        if (authority == null || authority.isEmpty() || authority.contains("@") ||
                authority.equals(app.getPackageName()) || authority.startsWith(app.getPackageName() + ".")) return false;
        int uid = Process.myUid();
        if (app.checkUriPermission(uri, Process.myPid(), uid, Intent.FLAG_GRANT_READ_URI_PERMISSION)
                != PackageManager.PERMISSION_GRANTED) return false;
        ProviderInfo provider = app.getPackageManager().resolveContentProvider(authority, 0);
        return provider != null && provider.applicationInfo != null && provider.applicationInfo.uid != uid;
    }

    // saved（Bundle）可空，表示系统恢复状态。返回 void，仅用全新显式 Intent 转交一个只读 URI，完成后立即退出。
    @Override protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        try {
            Intent incoming = getIntent();
            if (saved != null || incoming == null) return;
            Uri uri = incoming.getData();
            if (uri == null || !accepts(incoming.getAction(), uri.getScheme(), incoming.getType(), incoming.getFlags())
                    || !granted(this, uri)) return;
            // 只把当前 URI 的临时读取授权交给 singleTask 的 Unity 宿主。禁止透传外部 Intent 的 extras、flags、选择器和其他 URI。
            Intent launch = new Intent(Intent.ACTION_MAIN)
                    .addCategory(Intent.CATEGORY_LAUNCHER)
                    .setClassName(this, "com.unity3d.player.UnityPlayerActivity")
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP | Intent.FLAG_GRANT_READ_URI_PERMISSION);
            launch.setClipData(ClipData.newRawUri(null, uri));
            startActivity(launch);
            // 不能用后来到达的另一个请求替换启动页正在等待确认的文件。
            pending.compareAndSet(null, uri);
        } catch (RuntimeException ignored) {
            // 外部提供方失效或授权撤销时不得继续导入，也不记录用户文件名和 URI。
        } finally { finish(); }
    }
}
