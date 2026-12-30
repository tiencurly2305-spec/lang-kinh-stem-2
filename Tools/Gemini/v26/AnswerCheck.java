package vn.langkinhstem.aura;

public final class AnswerCheck {
    public static void main(String[] args) throws Exception {
        String q="Bài học: Tim bơm máu đi khắp cơ thể. Câu hỏi: Tim có chức năng gì?";
        if (!NativeAnswer.answer(args[0],"<|im_start|>assistant",6000).isEmpty())
            throw new AssertionError("delimiter accepted");
        if (!NativeAnswer.answer(args[0],q,1).isEmpty()) throw new AssertionError("deadline");
        String[] prompts={q,
            "Bài học: Phổi trao đổi khí giữa không khí và máu. Câu hỏi: Phổi làm gì?",
            "Bài học: Hình vuông có bốn cạnh bằng nhau. Câu hỏi: Hình vuông có mấy cạnh?"};
        for (String s:prompts) {
            long t=System.nanoTime();
            String text=NativeAnswer.answer(args[0],s,7500);
            System.out.println("host_ms="+(System.nanoTime()-t)/1000000+" "+text);
            if (text.isEmpty()) throw new AssertionError("no complete answer");
        }
        Thread stop=new Thread(() -> {
            try { Thread.sleep(30); } catch (InterruptedException e) { return; }
            NativeAnswer.cancel();
        });
        stop.start();
        String old=NativeAnswer.answer(args[0],q,4000);
        stop.join();
        NativeAnswer.unload();
        if (!old.isEmpty()) throw new AssertionError("cancel");
        System.out.println("PASS delimiter, deadline, local generation, cancellation");
    }
}
