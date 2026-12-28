using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

/// <summary>
/// Builds texture data for local motion effects. No input files are modified.
/// Main texture is sky, water, vegetation, inverse depth.
/// Companion texture is a wind mask, subject silhouette, label certainty, 255.
/// </summary>
public static class Analysis
{
    private static float Clamp(float f) => Math.Clamp(f, 0f, 1f);
    private static byte Quant(float f) => (byte)MathF.Round(Clamp(f)*255);
    private static float Ramp(float a,float b,float x) { float t=Clamp((x-a)/(b-a)); return t*t*(3-2*t); }

    private static byte[] Pixels(Bitmap source,int w,int h)
    {
        using var plane = new Bitmap(w,h,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(plane))
        using(var attributes=new ImageAttributes())
        {
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.Clear(Color.Black);
            g.DrawImage(source,new Rectangle(0,0,w,h),0,0,source.Width,source.Height,GraphicsUnit.Pixel,attributes);
        }
        byte[] result=new byte[w*h*4];
        var bits=plane.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try { Marshal.Copy(bits.Scan0,result,0,result.Length); }
        finally { plane.UnlockBits(bits); }
        return result;
    }

    private static void WritePng(string path,byte[] bytes,int w,int h)
    {
        using var bmp=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        var bits=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        try { Marshal.Copy(bytes,0,bits.Scan0,bytes.Length); }
        finally { bmp.UnlockBits(bits); }
        bmp.Save(path,ImageFormat.Png);
    }

    private sealed record Plane(float[] Data,int W,int H,int C);

    // The two models both expect normalized RGB in NCHW layout.
    private static Plane Predict(Bitmap source,string file,bool depth,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var settings=new SessionOptions {
            IntraOpNumThreads=Math.Clamp(Environment.ProcessorCount/2,1,4),
            InterOpNumThreads=1,
            ExecutionMode=ExecutionMode.ORT_SEQUENTIAL,
            GraphOptimizationLevel=GraphOptimizationLevel.ORT_ENABLE_ALL
        };
        settings.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
        using var session=new InferenceSession(file,settings);
        var input=session.InputMetadata.First();
        var dims=input.Value.Dimensions;
        if(dims.Length!=4) throw new InvalidDataException("모델의 입력 형식을 확인해 주세요.");
        int w=dims[3],h=dims[2];
        if(depth)
        {
            // Preserve aspect when dynamic, and bound the attention matrix on panoramas.
            float scale=518f/Math.Max(source.Width,source.Height);
            if(w<=0) w=Math.Max(112,14*(int)Math.Round(source.Width*scale/14f));
            if(h<=0) h=Math.Max(112,14*(int)Math.Round(source.Height*scale/14f));
        }
        else { if(w<=0) w=512; if(h<=0) h=512; }
        var rgb=Pixels(source,w,h);
        int n=w*h;
        var tensor=new DenseTensor<float>(new[]{1,3,h,w});
        Span<float> values=tensor.Buffer.Span;
        for(int i=0;i<n;i++)
        {
            values[i]=(rgb[4*i+2]/255f-.485f)/.229f;
            values[i+n]=(rgb[4*i+1]/255f-.456f)/.224f;
            values[i+2*n]=(rgb[4*i]/255f-.406f)/.225f;
        }
        token.ThrowIfCancellationRequested();
        var inputs=new[]{NamedOnnxValue.CreateFromTensor(input.Key,tensor)};
        using var options=new RunOptions();
        using var cancel=token.Register(()=>options.Terminate=true);
        try
        {
            using var outputs=session.Run(inputs,session.OutputMetadata.Keys.ToArray(),options);
            token.ThrowIfCancellationRequested();
            var output=outputs.First().AsTensor<float>();
            int[] shape=output.Dimensions.ToArray();
            if(shape.Length<3 || (!depth && (shape.Length!=4 || shape[1]!=150)))
                throw new InvalidDataException("모델의 출력 형식이 맞지 않습니다.");
            return new Plane(output.ToArray(),shape[^1],shape[^2],depth?1:shape[1]);
        }
        catch(OnnxRuntimeException) when(token.IsCancellationRequested) { throw new OperationCanceledException(token); }
    }

    private static float[] Depth(Plane p,int width,int height)
    {
        float[] ordered=(float[])p.Data.Clone(); Array.Sort(ordered);
        float low=ordered[ordered.Length/100],high=ordered[ordered.Length-ordered.Length/100-1];
        if(!float.IsFinite(low)||!float.IsFinite(high))throw new InvalidDataException("이미지의 깊이를 분석할 수 없습니다.");
        float[] dst=new float[width*height];
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            float u=Math.Max(0,(x+.5f)*p.W/width-.5f),v=Math.Max(0,(y+.5f)*p.H/height-.5f);
            int x0=(int)u,x1=Math.Min(x0+1,p.W-1),y0=(int)v,y1=Math.Min(y0+1,p.H-1);
            float a=u-x0,b=v-y0;
            float top=p.Data[y0*p.W+x0]*(1-a)+p.Data[y0*p.W+x1]*a;
            float bottom=p.Data[y1*p.W+x0]*(1-a)+p.Data[y1*p.W+x1]*a;
            float z=top*(1-b)+bottom*b;
            dst[y*width+x]=(high-low<.0001f || !float.IsFinite(z))?.5f:Clamp((z-low)/(high-low));
        }
        return dst;
    }

    // 150-class ADE20K IDs. Hair has no dedicated class and is estimated below.
    private static byte Group(int label) => label switch {
        2=>1, 21 or 26 or 60 or 104 or 109 or 113 or 128=>2,
        4 or 9 or 17 or 29 or 66 or 72=>3, 12=>4, 126=>5,
        18 or 92 or 149=>6, _=>0
    };

    // Small distant figures can become a handful of isolated votes. Re-evaluate
    // only that crop, with the same local model, to distinguish the hair from
    // background trees and prevent the entire character from waving.
    private static void RefineSmallFigure(Bitmap source,Plane seg,string model,CancellationToken token)
    {
        int n=seg.W*seg.H,count=0,xSum=0,ySum=0;
        for(int i=0;i<n;i++)
        {
            float target=seg.Data[12*n+i];
            int k=0;
            while(k<seg.C&&seg.Data[k*n+i]<=target)k++;
            if(k<seg.C)continue;
            count++;xSum+=i%seg.W;ySum+=i/seg.W;
        }
        if(count<3 || count>n/80 || Math.Min(source.Width,source.Height)<100)return;
        int size=Math.Min(source.Width,source.Height)/2;
        int x0=Math.Clamp((int)((xSum/(float)count+.5f)*source.Width/seg.W)-size/2,0,source.Width-size);
        int y0=Math.Clamp((int)((ySum/(float)count+.5f)*source.Height/seg.H)-size/2,0,source.Height-size);
        using var crop=source.Clone(new Rectangle(x0,y0,size,size),source.PixelFormat);
        var detail=Predict(crop,model,false,token);
        int dn=detail.W*detail.H;
        for(int i=0;i<n;i++)
        {
            float u=((i%seg.W+.5f)*source.Width/seg.W-x0)/size;
            float v=((i/seg.W+.5f)*source.Height/seg.H-y0)/size;
            if(u<.05f || u>=.95f || v<.05f || v>=.95f)continue;
            int j=(int)(u*detail.W)+(int)(v*detail.H)*detail.W;
            float p=detail.Data[12*dn+j],bestOther=float.NegativeInfinity;
            for(int k=0;k<detail.C;k++) if(k!=12)bestOther=Math.Max(bestOther,detail.Data[k*dn+j]);
            if(p<=bestOther)continue;
            float top=float.NegativeInfinity;
            for(int k=0;k<seg.C;k++) top=Math.Max(top,seg.Data[k*n+i]);
            if(top-seg.Data[12*n+i] < 2.8f)seg.Data[12*n+i]=top+Math.Min(4,p-bestOther);
        }
    }

    private static float[] HeadBands(byte[] labels,int w,int h)
    {
        int n=w*h;
        float[] band=new float[n];
        var seen=new bool[n];var fifo=new int[n];
        for(int i=0;i<n;i++)
        {
            if(seen[i]||labels[i]!=4)continue;
            int lo=i/w,hi=lo,start=0,end=1;
            fifo[0]=i;seen[i]=true;
            while(start<end)
            {
                int a=fifo[start++],x=a%w,y=a/w;
                lo=Math.Min(lo,y);hi=Math.Max(hi,y);
                for(int yy=Math.Max(0,y-1);yy<=Math.Min(h-1,y+1);yy++)
                for(int xx=Math.Max(0,x-1);xx<=Math.Min(w-1,x+1);xx++)
                {
                    int b=yy*w+xx;
                    if(!seen[b]&&labels[b]==4){seen[b]=true;fifo[end++]=b;}
                }
            }
            for(int k=0;k<end;k++)
            {
                int a=fifo[k];
                float t=(a/w-lo+.5f)/(hi-lo+1);
                band[a]=(1-Ramp(.19f,hi==h-1?.75f:.48f,t))*Ramp(1,8,end);
            }
        }
        return band;
    }

    private static void Masks(Plane seg,float[] depth,byte[] rgb,int w,int h,byte[] outMap,byte[] person,CancellationToken token)
    {
        int sw=seg.W,sh=seg.H,n=sw*sh;
        var labels=new byte[n];var certainty=new float[n];var anchors=new int[n];
        for(int i=0;i<n;i++)
        {
            float best=float.NegativeInfinity,second=best; int id=0;
            for(int j=0;j<seg.C;j++)
            {
                float v=seg.Data[j*n+i];
                if(v>best){second=best;best=v;id=j;}else if(v>second)second=v;
            }
            labels[i]=Group(id);
            certainty[i]=float.IsFinite(best-second)?1-MathF.Exp(-.8f*(best-second)):0;
            int sx=(int)((i%sw+.5f)*w/sw),sy=(int)((i/sw+.5f)*h/sh);
            anchors[i]=sy*w+sx;
        }
        float[] band=HeadBands(labels,sw,sh);
        // A second, disconnected foreground reflection in a coastal panorama
        // (often pavement or glass) should not receive ocean waves.
        int farWater=0,midWater=0,nearWater=0,skyCount=0;
        for(int i=0;i<n;i++){
            if(labels[i]==1)skyCount++;
            if(labels[i]!=2)continue;
            float z=depth[anchors[i]];
            if(z<.10f)farWater++;else if(z<.25f)midWater++;else nearWater++;
        }
        bool distantWater=skyCount>n*.14f && farWater>n*.012f && midWater<farWater*.32f && nearWater<farWater*1.8f;
        // Joint upsampling. Avoid bleeding motion into foreground silhouettes and hard edges.
        for(int y=0;y<h;y++)
        {
            if((y&15)==0)token.ThrowIfCancellationRequested();
            float v=(y+.5f)*sh/h-.5f;
            int cy=(int)(v+.5f);
            for(int x=0;x<w;x++)
            {
                int i=y*w+x,r=rgb[4*i+2],g=rgb[4*i+1],b=rgb[4*i];
                float z=depth[i],u=(x+.5f)*sw/w-.5f;
                int cx=(int)(u+.5f);
                float cloud=0,water=0,leaf=0,hair=0,subject=0,confidence=0,sum=0;
                for(int py=Math.Max(0,cy-1);py<=Math.Min(sh-1,cy+1);py++)
                for(int px=Math.Max(0,cx-1);px<=Math.Min(sw-1,cx+1);px++)
                {
                    int j=py*sw+px,refIndex=anchors[j],k=refIndex*4;
                    float dz=z-depth[refIndex];
                    int dr=r-rgb[k+2],dg=g-rgb[k+1],db=b-rgb[k];
                    float color=(dr*dr+dg*dg+db*db)*.00014f;
                    float dx=px-u,dy=py-v;
                    float d=1+3.2f*(dx*dx+dy*dy);
                    float a=1/((1+color+160*dz*dz)*d*d);
                    sum+=a;
                    confidence+=a*certainty[j];
                    float coverage=a*(.67f+.33f*certainty[j]);
                    switch(labels[j])
                    {
                        case 1: cloud+=coverage;break;
                        case 2: water+=coverage;break;
                        case 3: leaf+=coverage;break;
                        case 4:
                            subject+=a;
                            // Favor dark locks, preserve bright faces and a quieter body.
                            float dark=1-Ramp(60,175,.299f*r+.587f*g+.114f*b);
                            float skin=(r>g && g>b && r-b>22 && r>96)?.20f:1;
                            hair+=coverage*band[j]*(.29f+.71f*dark)*skin;
                            break;
                        case 5:subject+=a;break;
                        case 6:hair+=coverage*.72f;break;
                    }
                }
                float inv=1/Math.Max(sum,.000001f);
                float foreground=subject*inv;
                // Far sky moves. Objects the depth model places in front of the sky stay still.
                float sky=cloud*inv*(1-Ramp(.03f,.20f,z));
                int idx=i*4;
                outMap[idx]=Quant(leaf*inv);
                outMap[idx+1]=Quant(water*inv*(distantWater?1-Ramp(.12f,.27f,z):1));
                outMap[idx+2]=Quant(sky);
                outMap[idx+3]=Quant(.02f+.98f*z);
                person[idx]=Quant(confidence*inv);
                person[idx+1]=Quant(foreground);
                person[idx+2]=Quant(hair*inv);
                person[idx+3]=255;
            }
        }
    }

    public static void Run(string imagePath,string mapPngPath,string modelFolder,Action<int,string> progress,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        progress(6,"이미지를 읽고 있어요");
        using var source=new Bitmap(imagePath);
        float factor=Math.Min(1,768f/Math.Max(source.Width,source.Height));
        int w=Math.Max(1,(int)Math.Round(source.Width*factor)),h=Math.Max(1,(int)Math.Round(source.Height*factor));
        progress(14,"하늘과 물, 식물을 찾고 있어요");
        var seg=Predict(source,Path.Combine(modelFolder,"segments.onnx"),false,token);
        RefineSmallFigure(source,seg,Path.Combine(modelFolder,"segments.onnx"),token);
        progress(48,"가까운 곳과 먼 곳을 구분하고 있어요");
        var d=Depth(Predict(source,Path.Combine(modelFolder,"depth.onnx"),true,token),w,h);
        progress(83,"움직임의 경계를 다듬고 있어요");
        var rgb=Pixels(source,w,h);
        var map=new byte[w*h*4];var people=new byte[map.Length];
        Masks(seg,d,rgb,w,h,map,people,token);
        token.ThrowIfCancellationRequested();
        progress(96,"효과를 준비하고 있어요");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(mapPngPath))!);
        string scratch=mapPngPath+"."+Guid.NewGuid().ToString("N");
        try
        {
            WritePng(scratch+".people.png",people,w,h);
            WritePng(scratch+".png",map,w,h);
            token.ThrowIfCancellationRequested();
            File.Move(scratch+".people.png",mapPngPath+".people.png",true);
            File.Move(scratch+".png",mapPngPath,true);
        }
        finally
        {
            File.Delete(scratch+".png");
            File.Delete(scratch+".people.png");
        }
        progress(100,"분석 완료");
    }
}
