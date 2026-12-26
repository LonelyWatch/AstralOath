package com.unity3d.player;

import java.io.FileInputStream;
import java.io.IOException;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;

// 让 Android 的 SHA-256 提供程序直接读取大文件，避免每个数据块往返 JNI。
public final class AstralDigest implements AutoCloseable {
    private final byte[] buffer = new byte[128 * 1024];
    private final MessageDigest digest;
    private final FileInputStream stream;
    private long remaining;

    // path 为已检查的缓存路径，size 为签名清单中的长度。构造单文件校验器。
    private AstralDigest(String path, long size) throws IOException, NoSuchAlgorithmException {
        digest = MessageDigest.getInstance("SHA-256");
        stream = new FileInputStream(path);
        remaining = size;
    }

    // path 和 size 分别为本地文件名及期望字节数。返回由调用方关闭的校验器对象。
    public static Object open(String path, long size) throws IOException, NoSuchAlgorithmException {
        if (size < 0) throw new IOException("Invalid size");
        return new AstralDigest(path, size);
    }

    // 无参数。每次最多处理 8 MiB 以便调用方检查取消；未完成返回空串，否则返回小写的完整 SHA-256。
    public String next() throws IOException {
        int budget = 8 * 1024 * 1024;
        while (remaining > 0 && budget > 0) {
            int count = stream.read(buffer, 0, (int)Math.min(remaining, Math.min(budget, buffer.length)));
            if (count <= 0) throw new IOException("Short read");
            digest.update(buffer, 0, count);
            remaining -= count;
            budget -= count;
        }
        if (remaining > 0) return "";
        if (stream.read() != -1) throw new IOException("Length changed");
        String digits = "0123456789abcdef";
        StringBuilder hex = new StringBuilder(64);
        for (byte value : digest.digest()) {
            hex.append(digits.charAt((value & 255) >>> 4));
            hex.append(digits.charAt(value & 15));
        }
        return hex.toString();
    }

    // 无参数，无返回值。正常完成、取消和异常时均释放文件。
    @Override public void close() throws IOException { stream.close(); }
}
