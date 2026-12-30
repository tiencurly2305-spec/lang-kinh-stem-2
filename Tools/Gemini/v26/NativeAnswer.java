package vn.langkinhstem.aura;

import java.nio.charset.StandardCharsets;

final class NativeAnswer {
    static { System.loadLibrary("aura26"); }
    static native void cancel();
    static native void unload();
    private static native byte[] run(byte[] path,byte[] prompt,int budgetMs);

    static String answer(String path,String lessonAndQuestion,int budgetMs) {
        if (lessonAndQuestion.length()>850 || lessonAndQuestion.contains("<|") ||
            lessonAndQuestion.contains("|>") || lessonAndQuestion.contains("/think")) return "";
        String prompt="<|im_start|>system\nBạn là trợ giảng tiếng Việt. Trả lời câu hỏi bằng một câu ngắn dựa vào bài học. "
            +"Nếu thiếu dữ kiện, hãy nói chưa rõ. Không ra lệnh, không viết mã.<|im_end|>\n<|im_start|>user\n"
            +lessonAndQuestion+" /no_think<|im_end|>\n<|im_start|>assistant\n<think>\n\n</think>\n\n";
        byte[] data=run(path.getBytes(StandardCharsets.UTF_8),prompt.getBytes(StandardCharsets.UTF_8),budgetMs);
        if (data==null) return "";
        String text=new String(data,StandardCharsets.UTF_8).trim();
        if (text.length()<4 || text.length()>240 || text.matches("(?s).*[<>\\x60\\p{Cntrl}\\uFFFD].*")
            || text.contains("://")) return "";
        return text;
    }
}
