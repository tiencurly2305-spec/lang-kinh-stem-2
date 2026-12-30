package vn.langkinhstem.aura;

import android.content.Context;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.Locale;

/** No storage permission. Only immutable APK assets and private, non-backed-up files. */
final class PackFiles {
    private static File speech, qwen;
    private static String hash(InputStream in, OutputStream dest) throws Exception {
        MessageDigest md=MessageDigest.getInstance("SHA-256");
        byte[] b=new byte[65536];
        int n;
        while ((n=in.read(b))!=-1) {
            if (dest!=null) dest.write(b,0,n);
            md.update(b,0,n);
        }
        StringBuilder s=new StringBuilder();
        for (byte v:md.digest()) s.append(String.format(Locale.ROOT,"%02x",v & 255));
        return s.toString();
    }

    private static void copy(Context app,String asset,File file,String expected) throws Exception {
        if (file.isFile()) {
            try (InputStream src=new FileInputStream(file)) {
                if (hash(src,null).equals(expected)) return;
            }
        }
        File dir=file.getParentFile();
        if (!dir.isDirectory() && !dir.mkdirs()) throw new IOException();
        File tmp=File.createTempFile("a26",".part",dir);
        try {
            try (InputStream src=app.getAssets().open(asset); FileOutputStream dest=new FileOutputStream(tmp)) {
                if (!expected.equals(hash(src,dest))) throw new IOException("checksum");
                dest.getFD().sync();
            }
            if (!tmp.renameTo(file)) throw new IOException("commit");
        } finally { if (tmp.exists()) tmp.delete(); }
    }

    static File speech(Context app) throws Exception {
        if (speech!=null) return speech;
        String key=PackIndex.SPEECH;
        File root=new File(app.getNoBackupFilesDir(),"aura-"+key);
        File tmp=new File(root.getPath()+".part");
        boolean install=!root.exists();
        File dir=install?tmp:root;
        File index=new File(dir,"index.txt");
        copy(app,"aura26/index.txt",index,key);
        try (BufferedReader r=new BufferedReader(new InputStreamReader(new FileInputStream(index),StandardCharsets.UTF_8))) {
            for (String row; (row=r.readLine())!=null;) {
                String name=row.substring(65);
                if (name.startsWith("/") || name.contains("..")) throw new IOException("path");
                copy(app,"aura26/"+name,new File(dir,name),row.substring(0,64));
            }
        }
        if (install && !tmp.renameTo(root)) throw new IOException("publish");
        speech=root;
        return root;
    }

    static File model(Context app) throws Exception {
        if (qwen!=null) return qwen;
        if (PackIndex.QWEN.isEmpty()) throw new IOException("no model");
        File f=new File(app.getNoBackupFilesDir(),PackIndex.QWEN+".gguf");
        copy(app,"aura26-qa/qwen.gguf",f,PackIndex.QWEN);
        qwen=f;
        return f;
    }
}
