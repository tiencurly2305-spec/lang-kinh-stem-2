// Small, offline, answer-only JNI surface. No tool calls, transport or history.
#include "llama.h"
#include <jni.h>
#include <chrono>
#include <atomic>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

namespace {
using Clock = std::chrono::steady_clock;
std::mutex owner;
std::atomic<bool> cancelled{false};
struct Stop {
    Clock::time_point until;
    static bool expired(void *p) {
        return cancelled.load() || Clock::now() >= static_cast<Stop *>(p)->until;
    }
};
using Model = std::unique_ptr<llama_model,decltype(&llama_model_free)>;
Model model(nullptr,llama_model_free);
std::string bytes(JNIEnv *env, jbyteArray in) {
    auto n = env->GetArrayLength(in);
    if (n<1 || n>4096) return {};
    std::string s(n,0);
    env->GetByteArrayRegion(in,0,n,reinterpret_cast<jbyte *>(s.data()));
    return s;
}
std::string infer(const std::string &path,const std::string &input,Stop &stop) {
    if (input.empty() || path.empty() || Stop::expired(&stop)) return {};
    static bool ready=false;
    if (!ready) {
        llama_log_set([](ggml_log_level,const char*,void*){},nullptr);
#ifndef __ANDROID__
        ggml_backend_load_all();
#endif
        llama_backend_init();
        ready=true;
    }
    if (!model) {
        auto opts=llama_model_default_params();
        opts.n_gpu_layers=0;
        opts.use_mmap=true;
        opts.progress_callback=[](float,void *p){return !Stop::expired(p);};
        opts.progress_callback_user_data=&stop;
        model.reset(llama_model_load_from_file(path.c_str(),opts));
    }
    if (!model || Stop::expired(&stop)) return {};
    const auto *vocab=llama_model_get_vocab(model.get());
    std::vector<llama_token> ids(416);
    int n=llama_tokenize(vocab,input.data(),input.size(),ids.data(),ids.size(),false,true);
    if (n<=0) return {};
    auto params=llama_context_default_params();
    params.n_ctx=512; params.n_batch=512; params.n_ubatch=64;
    params.n_threads=2; params.n_threads_batch=2;
    params.abort_callback=Stop::expired;
    params.abort_callback_data=&stop;
    std::unique_ptr<llama_context,decltype(&llama_free)> ctx(llama_init_from_model(model.get(),params),llama_free);
    if (!ctx) return {};
    std::unique_ptr<llama_sampler,decltype(&llama_sampler_free)> sampler(llama_sampler_init_greedy(),llama_sampler_free);
    if (!sampler) return {};
    auto batch=llama_batch_get_one(ids.data(),n);
    llama_token next=0;
    std::string text;
    for (int i=0;i<80;i++) {
        if (Stop::expired(&stop) || llama_decode(ctx.get(),batch)!=0) return {};
        next=llama_sampler_sample(sampler.get(),ctx.get(),-1);
        if (llama_vocab_is_eog(vocab,next)) return text;
        char piece[512];
        int count=llama_token_to_piece(vocab,next,piece,sizeof(piece),0,false);
        if (count<0) return {};
        text.append(piece,count);
        if (text.size()>8 && text.find_first_of(".!?")!=std::string::npos) return text;
        batch=llama_batch_get_one(&next,1);
    }
    return {};
}
}
extern "C" JNIEXPORT void JNICALL Java_vn_langkinhstem_aura_NativeAnswer_cancel(JNIEnv*,jclass) {
    cancelled.store(true);
}
extern "C" JNIEXPORT void JNICALL Java_vn_langkinhstem_aura_NativeAnswer_unload(JNIEnv*,jclass) {
    std::lock_guard<std::mutex> lock(owner);
    model.reset();
}
extern "C" JNIEXPORT jbyteArray JNICALL Java_vn_langkinhstem_aura_NativeAnswer_run(JNIEnv *env,jclass,
    jbyteArray path,jbyteArray prompt,jint ms) {
    std::lock_guard<std::mutex> lock(owner);
    if (ms<=0 || ms>8000) return nullptr;
    cancelled.store(false);
    try {
        Stop stop{Clock::now()+std::chrono::milliseconds(ms)};
        auto out=infer(bytes(env,path),bytes(env,prompt),stop);
        if (out.empty() || Stop::expired(&stop)) return nullptr;
        auto result=env->NewByteArray(out.size());
        if (result) env->SetByteArrayRegion(result,0,out.size(),reinterpret_cast<const jbyte *>(out.data()));
        return result;
    } catch (...) { return nullptr; }
}
