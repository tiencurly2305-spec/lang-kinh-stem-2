using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using CardboardXR.Demos;

// The desktop harness never loads a Unity identity or connects to a network.
namespace CardboardXR.Demos
{
    sealed class I10LanTrust
    {
        public static I10LanTrust For(Uri uri, int port) => null;
        public bool Match(byte[] cert) => false;
    }
}

sealed class LibraryTests : HttpMessageHandler
{
    int calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        ++calls;
        throw new HttpRequestException("Simulated offline");
    }

    static void Check(bool value)
    {
        if (!value) throw new Exception("AURA library or offline invariant");
    }

    public static void Run(Action checkVoice)
    {
        var local = new AuraLibrary();
        var rows = File.ReadAllText("Assets/_Project/Resources/AURA/questions.vi.draft.txt");
        var full = AuraLibrary.WithSupplement(rows);
        var seen = new HashSet<string>();
        var answers = new HashSet<string>();
        var counts = new int[16];
        var keys = new List<(int id,string text)>();
        using var http = new LibraryTests();
        void Inject(string field,object value) => typeof(AuraBridge)
            .GetField(field,BindingFlags.NonPublic|BindingFlags.Static).SetValue(null,value);
        Inject("client",new HttpClient(http));
        Inject("endpoint",new Uri("https://test.invalid:8788/ask"));
        Inject("session","fixture");
        foreach (string row in rows.TrimEnd().Split('\n'))
        {
            var fields = row.TrimEnd().Split('|');
            int id=int.Parse(fields[0]);
            string question=fields[1], answer=fields[2];
            Check(question.EndsWith("?") && seen.Add(AuraVoice.Normalize(question)) && answers.Add(answer));
            counts[id]++;
            keys.Add((id,question));
            string normalized=question.TrimEnd('?').ToUpperInvariant().Normalize(System.Text.NormalizationForm.FormD);
            Check(!local.TryAnswer(id,question,out _));
            Check(full.TryAnswer(id,normalized,out string actual) && actual==answer);
            for (int other=0;other<16;other++)
                if (other!=id) Check(!full.TryAnswer(other,question,out _));
        }
        for(int i=0;i<16;++i)
        {
            bool micro = local.TryAnswer(i,"AURA, giải thích vi mô.",out string explanation);
            Check(micro == (i == 10) && (!micro || explanation == AuraCards.Chemistry[0].Answer));
            Check(!full.TryAnswer(i,"AURA, không giải thích vi mô",out _));
            Check(counts[i]==13 && local.TryAnswer(i,"đọc câu hỏi",out _));
            Check(local.TryAnswer(i,"xem lời giải",out string original) &&
                full.TryAnswer(i,"Giải thích.",out string saved) && saved==original);
        }
        Check(!full.TryAnswer(16,"giải thích",out _) && !full.TryAnswer(-1,null,out _));
        foreach(var bad in new[]{"16|q|a","5|xoay?|a","5|q|a\n5|Q?|b","5|q|<b>","5||a",""})
        {
            try { AuraLibrary.WithSupplement(bad); throw new Exception("Malformed bank accepted"); }
            catch (FormatException) {}
        }
        long[] ticks=new long[keys.Count*100];
        for(int i=0;i<ticks.Length;++i)
        {
            var entry=keys[i%keys.Count];
            var t=Stopwatch.GetTimestamp();
            Check(full.TryAnswer(entry.id,entry.text,out _));
            ticks[i]=Stopwatch.GetTimestamp()-t;
        }
        Array.Sort(ticks);
        checkVoice();
        Check(http.calls==0);
        Console.WriteLine($"PASS {keys.Count} draft pairs, 3120 cross-topic misses, {ticks.Length} local hits + commands, zero HTTP");
        Console.WriteLine($"Lookup p95 microseconds (host only) = {ticks[ticks.Length*95/100]*1e6/Stopwatch.Frequency:F3}");
        Check(AuraBridge.Ask("Tim",CancellationToken.None).GetAwaiter().GetResult().Contains("Wi-Fi") && http.calls==1);
        Check(full.TryAnswer(5,"xem lời giải",out string heart) && heart==AuraCards.Biology[1].Answer);
        string fallback = AuraBridge.Ask("Tim",CancellationToken.None,AuraLibrary.TopicAnswer(5)).GetAwaiter().GetResult();
        Check(fallback.StartsWith("Thẻ học liệu ngoại tuyến",StringComparison.Ordinal) && fallback.Contains(heart));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Check(AuraBridge.Ask("Tim",cancelled.Token,AuraLibrary.TopicAnswer(5)).GetAwaiter().GetResult()=="" && http.calls==2);
        AuraBridge.ClearLan();
        Check(!AuraBridge.LanEnabled && AuraBridge.Ask("Tim",CancellationToken.None).GetAwaiter().GetResult().Contains("chưa ghép"));
        Console.WriteLine("PASS simulated Wi-Fi loss, saved answer, unpaired bridge");
    }
}
