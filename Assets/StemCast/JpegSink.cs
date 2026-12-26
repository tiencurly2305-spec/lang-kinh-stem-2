#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using System.Threading.Tasks;
namespace Stem.Cast
{
    // Single in-flight GPU read or worker, plus one newest compressed frame.
    internal sealed class JpegSink : IDisposable
    {
        RenderTexture rt;
        bool pending,closed;
        Task<byte[]> job;
        byte[] rgba,latest;
        double captured,latestAt;
        long sequence,id;
        int quality=80;
        public int Dropped {get;private set;}
        public double AgeMs {get;private set;}
        public bool Busy {get{return pending||job!=null;}}
        public bool Capture(Texture src,long seq,double now,bool uploading,int jpegQuality=80)
        {
            if(closed)return false;
            if(Busy){Dropped++;return false;}
            // Leave space for the upload. Discard the older waiting JPEG before starting another read.
            if(uploading&&latest!=null){latest=null;Dropped++;}
            if(rt==null){
                rt=new RenderTexture(1280,720,0,RenderTextureFormat.ARGB32);
                if(!rt.Create())throw new InvalidOperationException("JPEG target");
                rgba=new byte[1280*720*4];
            }
            Graphics.Blit(src,rt);
            pending=true;sequence=seq;captured=now;quality=Math.Max(60,Math.Min(80,jpegQuality));
            try{AsyncGPUReadback.Request(rt,0,TextureFormat.RGBA32,Ready);}
            catch{pending=false;throw;}
            return true;
        }
        void Ready(AsyncGPUReadbackRequest req)
        {
            pending=false;
            if(closed){Release();return;}
            if(req.hasError){Dropped++;return;}
            var data=req.GetData<byte>();
            if(data.Length!=rgba.Length){Dropped++;return;}
            data.CopyTo(rgba);
            byte[] buffer=rgba;int q=quality;
            job=Task.Run(()=>ImageConversion.EncodeArrayToJPG(buffer,GraphicsFormat.R8G8B8A8_UNorm,1280,720,0,q));
        }
        public byte[] Poll(double now,bool canPost,out long seq)
        {
            seq=0;
            if(job!=null && job.IsCompleted){
                if(job.IsFaulted||job.IsCanceled){var fault=job.Exception;Dropped++;}
                else{
                    if(latest!=null)Dropped++;
                    latest=job.Result;latestAt=captured;id=sequence;AgeMs=(now-captured)*1000;
                }
                job=null;
            }
            if(closed||latest==null)return null;
            if(now-latestAt>.180){latest=null;Dropped++;return null;}
            if(!canPost)return null;
            var output=latest;latest=null;seq=id;return output;
        }
        void Release(){if(rt){rt.Release();UnityEngine.Object.Destroy(rt);rt=null;}rgba=null;}
        public void Dispose(){closed=true;latest=null;if(!pending)Release();}
    }
}
#endif
