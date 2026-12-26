package com.unity3d.player;

import android.app.Activity;
import org.fmod.FMOD;

// 角色预览与战斗可能同时持有独立的 Studio 系统，音频设备监听由所有系统共同持有。
public final class AstralFmod {
    private static int users;

    // 只允许通过静态方法管理设备监听。
    private AstralFmod() {}

    // 无参数，返回 void。由应用类加载器依次加载 Core 和 Studio，确保 Core 能收到 JNI_OnLoad。
    public static synchronized void acquire() {
        if (users == 0) {
            Activity activity = UnityPlayer.currentActivity;
            if (activity == null) throw new IllegalStateException("Missing Unity activity");
            System.loadLibrary("fmod");
            System.loadLibrary("fmodstudio");
            FMOD.init(activity.getApplicationContext());
        }
        users++;
    }

    // 无参数，返回 void。最后一个 Studio 系统释放后再注销设备回调。
    public static synchronized void release() {
        if (users > 0 && --users == 0) FMOD.close();
    }
}
