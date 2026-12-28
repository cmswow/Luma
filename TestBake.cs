#if TEST
using System.IO.Compression;
using System.Text.Json;

internal sealed partial class Studio
{
    // Build from the existing GPU level-zero texels, never from screenshots.
    // The red channel is the only component read from the strand texture.
    async Task BakeStation(){
        if(File.Exists(Path.Combine(Root,"Web","station15.bin")))throw new Exception("Remove station15.bin in the test folder before baking");
        await JS("config=defaults();config.fps=15;send('apply',{config});");
        for(int i=0;i<130&&(screen==null||!screen.Visible);i++)await Task.Delay(100);
        await Task.Delay(500);
        if(display==null||!screen.Visible)throw new Exception("display");
        await JS("playing=false;loop();",display);
        var data=new List<byte[]>();
        int[] widths=[1440,768,768,1440,1360],heights=[810,432,432,810,765];
        for(int i=0;i<5;i++){
            int w=widths[i],h=heights[i];
            string err=await JS($$"""
            (()=>{
              const gl=engine.gl,fb=gl.createFramebuffer();
              gl.bindFramebuffer(gl.FRAMEBUFFER,fb);
              gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,engine.tex[{{i}}],0);
              window.pixels=new Uint8Array({{w*h*4}});
              gl.readPixels(0,0,{{w}},{{h}},gl.RGBA,gl.UNSIGNED_BYTE,pixels);
              gl.bindFramebuffer(gl.FRAMEBUFFER,null);gl.deleteFramebuffer(fb);
              return gl.getError();
            })()
            """,display);
            if(err!="0")throw new InvalidDataException("Readback "+err);
            using var part=new MemoryStream();
            for(int pos=0;pos<w*h*4;pos+=393216){
                string chunk=await JS($$"""
                 (()=>{
                   let s="";
                   for(let j={{pos}};j<{{pos+393216}}&&j<pixels.length;j+=16384)
                     s+=String.fromCharCode(...pixels.subarray(j,j+16384));
                   return btoa(s);
                 })()
                """,display);
                part.Write(Convert.FromBase64String(JsonSerializer.Deserialize<string>(chunk)));
            }
            if(part.Length!=w*h*4)throw new InvalidDataException();
            var bytes=part.ToArray();
            if(i==2){
                var red=new byte[w*h];
                for(int n=0;n<red.Length;n++)red[n]=bytes[4*n];
                bytes=red;
            }
            data.Add(bytes);
        }
        await JS("delete window.pixels",display);
        // Per-row byte deltas give a lossless, compact representation.
        using var file=File.Create(Path.Combine(Root,"station15.bin"));
        using var zip=new GZipStream(file,CompressionLevel.SmallestSize);
        zip.Write("LM06"u8);
        for(int i=0;i<data.Count;i++){
            int step=i==2?1:4;
            var bytes=data[i];
            for(int j=bytes.Length-1;j>=step;j--)bytes[j]=unchecked((byte)(bytes[j]-bytes[j-step]));
            zip.Write(bytes);
        }
    }
}
#endif
