package com.unity3d.player;

import java.io.File;
import java.io.FileOutputStream;
import java.security.MessageDigest;
import java.util.Random;

// 使用与安卓桥一致的分块调用方式。传入一个目录时额外验证大文件和短读。
public final class AndroidDigest {
    // path 为待校验文件，size 为预期长度。返回完整摘要，分块次数不符或长度不符时拒绝。
    private static String read(File path, long size) throws Exception {
        try (AstralDigest digest = (AstralDigest)AstralDigest.open(path.getAbsolutePath(), size)) {
            int calls = 0;
            String value;
            do {
                if (++calls > 10) throw new AssertionError("stuck");
                value = digest.next();
            } while (value.isEmpty());
            if (size > 8388608 && calls < 2) throw new AssertionError("missing cancellation boundary");
            return value;
        }
    }

    // args[0] 是隔离测试目录。无返回值，验证已知答案、分块、长度不符和中止后释放。
    public static void main(String[] args) throws Exception {
        File file = File.createTempFile("digest", ".bin", new File(args[0]));
        try {
            try (FileOutputStream stream = new FileOutputStream(file)) {
                stream.write(new byte[]{97,98,99});
            }
            if (!read(file,3).equals("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"))
                throw new AssertionError("wrong SHA-256");
            for (int expected : new int[]{2,4}) {
                try { read(file,expected); throw new AssertionError("length accepted"); }
                catch (java.io.IOException ok) { }
            }
            byte[] data = new byte[8388609];
            new Random(777).nextBytes(data);
            try (FileOutputStream stream = new FileOutputStream(file)) { stream.write(data); }
            try (AstralDigest cancelled = (AstralDigest)AstralDigest.open(file.getAbsolutePath(), data.length)) {
                if (!cancelled.next().isEmpty()) throw new AssertionError("cancel point");
            }
            StringBuilder hex = new StringBuilder();
            for (byte b : MessageDigest.getInstance("SHA-256").digest(data)) hex.append(String.format("%02x", b & 255));
            if (!read(file,data.length).equals(hex.toString())) throw new AssertionError("chunk digest");
            System.out.println("Android SHA-256 known answer, exact length, cancellation and chunks passed");
        } finally {
            if (!file.delete()) throw new AssertionError("file still open");
        }
    }
}
