'use strict';
const VS = '#version 300 es\n'+
`
precision highp float;
precision highp int;
layout(location=0) in vec2 uv;
uniform vec2 fit,eye;
uniform sampler2D uMap, uHair;
uniform vec4 wind;
uniform int layer,coast;
uniform float t,whale;
out vec2 st,world;
out vec2 current;
out float sparkle;
void main(){
  st=uv;
  vec2 xy=uv;
  current=vec2(0.);
  sparkle=0.;
  if(layer==0){
    // Depth-weighted camera translation, plus separate wind fields for leaves and hair.
    vec4 zones=textureLod(uMap,uv,1.);
    float strand=textureLod(uHair,uv,0.).r;
    // The cloud field varies slowly. Interpolate the flow, keeping the mask pixel-accurate.
    float a=sin(t+uv.y*6.), b=sin(t*2.+uv.x*10.-uv.y*9.);
    current=vec2(.014*a+.003*b,.0028*b+.0018*cos(t+uv.x*21.));
    vec2 flow=vec2(sin(uv.y*31.+uv.x*15.-t*5.)+.42*sin(75.*uv.x-t*9.), cos(18.*uv.x+t*4.));
    xy+=eye*(.14+.86*zones.a);
    xy+=zones.b*wind.z*flow*vec2(.0034,.0016);
    xy+=strand*wind.w*vec2(.0048*sin(t*7.+uv.y*25.),.0025*cos(t*5.+uv.x*30.));
  }
  if(layer==1){
    // The head leads, spine and tail follow. Two flippers rotate around separate roots.
    if(coast==1){
      vec2 p=uv*vec2(2720.,1530.);
      float body=smoothstep(.38,.88,uv.x);
      float tail=smoothstep(.73,.90,uv.x);
      float wave=2.*t-body*3.7;
      vec2 swim=vec2(-34.*sin(t)+tail*6.*sin(wave),mix(11.,17.,body)*sin(wave)+5.*tail*sin(wave-.7));
      float nearFin=smoothstep(420.,600.,p.y)*(1.-smoothstep(70.,108.,abs(p.x-1423.-(p.y-394.)*1.43)));
      float farFin=smoothstep(464.,625.,p.y)*(1.-smoothstep(41.,66.,abs(p.x-1220.-(p.y-455.)*.64)));
      swim+=vec2(-11.,14.)*nearFin*sin(3.*t-.4)+vec2(9.,-9.)*farFin*cos(3.*t);
      float hiddenBelly=smoothstep(1752.,1918.,p.x)*(1.-smoothstep(2220.,2370.,p.x))*smoothstep(272.,370.,p.y);
      float shelter=(1.-smoothstep(2470.,2620.,p.x))*(1.-hiddenBelly);
      swim.x*=1.-.5*tail;
      xy+=(swim*whale/vec2(2720.,1530.)+eye*.37)*shelter;
    }else{
    vec2 p=uv*vec2(1672.,941.);
    float body=smoothstep(.28,.93,uv.x);
    float tail=smoothstep(.68,.89,uv.x);
    float stroke=sin(2.*t-4.5*body);
    vec2 swim=vec2(-32.*sin(t)+tail*4.*stroke,9.*sin(t*2.)+body*16.*stroke+tail*17.*sin(t*2.-4.8));
    float nearFin=smoothstep(270.,392.,p.y)*(1.-smoothstep(70.,122.,abs(p.x-707.-(p.y-246.)*1.3)));
    float farFin=smoothstep(292.,393.,p.y)*(1.-smoothstep(37.,84.,abs(p.x-576.-(p.y-296.)*.62)));
    swim+=vec2(-8.,12.)*nearFin*sin(3.*t-.5)+vec2(6.,-8.)*farFin*cos(3.*t);
    xy+=swim*whale/vec2(1672.,941.)+eye*.42;
    }
    sparkle=sin(t*6.+uv.x*23.);
  }
  world=xy;
  gl_Position=vec4((xy-.5)*fit*vec2(2.,-2.),0.,1.);
}
`;
const FS = '#version 300 es\n'+`
precision highp float;
precision highp int;
in vec2 st,world;
in vec2 current;
in float sparkle;
out vec4 outColor;
uniform int layer,mask,coast;
uniform float t,whale;
uniform vec4 wind;
uniform sampler2D uImage,uMap,uHair,uPlate,uShape;
void main(){
  if(layer==2) {
    vec3 c=texture(uImage,st).rgb;
    if(mask>=0){
      vec4 m=texture(uMap,st);
      float v=mask==3?texture(uHair,st).r:m[clamp(mask,0,2)];
      c=mix(c*.65,mix(c,vec3(.37,.93,1.),.55),v);
    }
    outColor=vec4(c,1.); return;
  }
  if(layer==1){
    float alpha;
    if(coast==1){
      vec3 shape=texture(uShape,st).rgb;
      float front=texture(uShape,world).r;
      float halo=shape.b*(1.-shape.g)*(1.-front);
      alpha=shape.g*(1.-front);
      if(alpha+halo<.002)discard;
      vec3 sourceColor=texture(uImage,st).rgb;
      float glint=smoothstep(.56,1.,sourceColor.r)*smoothstep(.35,.7,sourceColor.g);
      vec3 rgb=sourceColor+vec3(.16,.1,.03)*glint*whale*sparkle;
      float light=halo*.19;
      outColor=vec4((rgb*alpha+light*vec3(1.,.52,.38))/max(.0001,alpha+light),alpha+light);
      return;
    }else{
      float fade=smoothstep(.549,.665,st.x)*(1.-smoothstep(.75,.82,st.x));
      float mist=smoothstep(.0,.092,st.y-.315+(.39*(st.x-.565))+.065);
      alpha=texture(uShape,st).a*(1.-fade*mist*.71);
    }
    if(alpha<.002) discard;
    vec3 whaleColor=texture(uImage,st).rgb;
    float glint=smoothstep(.6,1.,whaleColor.r)*smoothstep(.32,.68,whaleColor.g);
    outColor=vec4(whaleColor+vec3(.2,.12,.06)*glint*whale*sparkle,alpha);return;
  }
  vec3 zone=texture(uMap,st).rgb;
  float sky=zone.r*wind.x;
  float sea=zone.g*wind.y;
  vec2 p=st+sky*current;
  float light=0.;
  if(sea>.001){
    float x=st.x,y=st.y;
    float a=sin(y*554.+cos(45.*x+5.*t)*1.5-11.*t);
    float b=sin(289.*y+35.*x+7.*t);
    float c=sin(1064.*y+3.*sin(69.*x-4.*t)+15.*t);
    p+=vec2(.0017*(a+b),.0016*b+.0008*c)*sea;
    light=sea*(.09*smoothstep(1.55,2.55,a+b+c)-.009);
  }
  vec3 color=texture(uPlate,p).rgb;
  outColor=vec4(color+light*vec3(1.,.82,.55),1.);
}
`;
const STAR_VS = '#version 300 es\n'+`
precision highp float;
precision highp int;
uniform float t,scale,lights;
uniform vec2 fit,eye;
out float f;
float hash(float n) { return fract(sin(n*88.351+3.7)*43758.55); }
void main(){
  float i=float(gl_VertexID)+.1;
  float a=hash(i), b=hash(i+56.), c=hash(i+118.);
  float k=mod(i,3.)<1.?1.:2.;
  vec2 pt=vec2(a,.715+.305*b);
  float phase=c*6.283185;
  pt+=vec2(.016*sin(phase+t*k)+.007*sin(3.*t+phase),.039*cos(phase+t*k)+.01*sin(5.*t+13.*a));
  pt+=eye*(.8+.6*b);
  float twinkle=.5+.5*sin(phase+t*(3.+floor(b*4.)));
  f=lights*(.11+twinkle*twinkle)*(.5+c);
  gl_PointSize=max(2.,(6.+15.*c)*scale);
  gl_Position=vec4((pt-.5)*fit*vec2(2.,-2.),0.,1.);
}
`;
const STAR_FS = '#version 300 es\n'+`
precision highp float;
precision highp int;
in float f;
out vec4 outColor;
void main(){
  float d=length(gl_PointCoord-.5);
  vec3 c=vec3(1.,.57,.09)*exp(-d*d*19.)*.55+vec3(1.,.9,.41)*exp(-d*d*294.);
  outColor=vec4(c*f,1.);
}
`;

async function readBitmap(url) {
  const r=await fetch(url,{cache:"no-store",credentials:"omit"});
  if(!r.ok) throw Error("asset "+r.status);
  return createImageBitmap(await r.blob(),{premultiplyAlpha:"none",colorSpaceConversion:"none"});
}
function whaleStencil(){
  const c=document.createElement("canvas");
  c.width=1672;c.height=941;
  const g=c.getContext("2d");
  const silhouette=new Path2D("M362 147 Q375 109 498 109 C625 115 778 156 888 159 C943 155 1006 114 1068 138 Q990 152 1073 175 C1199 199 1273 204 1330 160 C1334 132 1258 130 1280 60 C1296 100 1388 72 1404 114 C1450 89 1504 126 1552 90 Q1549 105 1508 135 Q1480 136 1454 159 Q1368 159 1345 195 L1318 221 L1303 215 C1149 246 1059 313 850 327 Q891 367 911 390 Q878 400 753 331 Q692 328 609 306 Q615 325 652 397 Q649 406 577 359 Q549 333 544 285 Q455 247 387 192 Q356 174 362 147Z");
  g.fillStyle="#fff";g.filter="blur(2.4px)";g.fill(silhouette);
  return c;
}
// Custom corrections for the example, in the same editable maps as the model output.
function stationMask(a,b,w,h){
  const c=document.createElement("canvas");c.width=w;c.height=h;
  const g=c.getContext("2d",{willReadFrequently:true});
  g.scale(w/1672,h/941);
  function area(path,blur){
    g.clearRect(0,0,1672,941);g.filter="blur("+blur+"px)";
    for(const shape of path.split(/(?=M)/))if(shape.trim())g.fill(new Path2D(shape));
    return g.getImageData(0,0,w,h).data;
  }
  const sea=area("M135 586L635 586 453 640Q724 645 685 671L543 708 299 707 238 689 186 663 135 599Z",1.7);
  const rigid=area("M-5 254L78 325 217 575 275 649 291 666 307 669 318 703 301 710 277 689 223 661 216 627 153 555 130 510 43 386 -5 318ZM46 320h24v332H46ZM150 495h26v200h-26ZM213 610h25v87h-25ZM277 660h18v67h-18ZM1155 508L1680 350 1680 545 1629 555 1605 513 1370 546 1365 743 1305 743 1306 588 1260 549 1160 545Z M1603 510h52v272h-52Z M1400 650h213v124h-213Z",2.5);
  const fringe=area("M769 640L813 618Q802 643 815 660L772 663Z",1.6);
  for(let j=0;j<a.length;j+=4){
    const free=1-rigid[j+3]/255;
    a[j]=Math.round(a[j]*free);
    a[j+1]=Math.round(sea[j+3]*free);
    a[j+2]=Math.round(a[j+2]*free);
    b[j]=Math.max(b[j],fringe[j+3]);
  }
}
class Engine {
  constructor(canvas){
    this.canvas=canvas;
    const gl=this.gl=canvas.getContext("webgl2",{alpha:false,depth:false,antialias:false,powerPreference:"low-power"});
    if(!gl) throw Error("WebGL 2");
    const program=(v,f)=>{
      const p=gl.createProgram();
      for(const [kind,source] of [[gl.VERTEX_SHADER,v],[gl.FRAGMENT_SHADER,f]]){
        const s=gl.createShader(kind);gl.shaderSource(s,source);gl.compileShader(s);
        if(!gl.getShaderParameter(s,gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(s));
        gl.attachShader(p,s);gl.deleteShader(s);
      }
      gl.linkProgram(p);
      if(!gl.getProgramParameter(p,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(p));
      const uniforms={};
      for(let i=0;i<gl.getProgramParameter(p,gl.ACTIVE_UNIFORMS);i++){
        const name=gl.getActiveUniform(p,i).name;uniforms[name]=gl.getUniformLocation(p,name);
      }
      return {p,u:uniforms};
    };
    this.main=program(VS,FS);this.stars=program(STAR_VS,STAR_FS);
    this.meshes=new Map();
    gl.useProgram(this.main.p);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);
    this.tex=["uImage","uMap","uHair","uPlate","uShape"].map((name,i)=>{
      gl.uniform1i(this.main.u[name],i);
      const tx=gl.createTexture(); gl.activeTexture(gl.TEXTURE0+i);gl.bindTexture(gl.TEXTURE_2D,tx);
      for(let p of [gl.TEXTURE_WRAP_S,gl.TEXTURE_WRAP_T])gl.texParameteri(gl.TEXTURE_2D,p,gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,i===1?gl.LINEAR_MIPMAP_NEAREST:gl.LINEAR);
      return tx;
    });
  }
  mesh(low){
    const gl=this.gl;
    const key=low?(this.coast?(this.whaleCells?"coast-trim":"coast"):"other"):"full";
    if(this.meshes.has(key))return this.meshes.get(key);
    const m=low?128:224,n=low?76:134,coord=[],tri=[],fin=[];
    const vao=gl.createVertexArray();
    gl.bindVertexArray(vao);
    for(let y=0;y<=n;y++) for(let x=0;x<=m;x++){
      coord.push(x/m,y/n);
      const j=x+(m+1)*y;
      if(x<m&&y<n){
        tri.push(j,j+1,j+m+1,j+1,j+m+2,j+m+1);
        if(y/n<.47&&(!low||x/m>(this.coast?.29:.16))&&(!low||!this.whaleCells||this.whaleCells[y*m+x]))
          fin.push(j,j+1,j+m+1,j+1,j+m+2,j+m+1);
      }
    }
    gl.bindBuffer(gl.ARRAY_BUFFER,gl.createBuffer());
    gl.bufferData(gl.ARRAY_BUFFER,new Float32Array(coord),gl.STATIC_DRAW);
    gl.vertexAttribPointer(0,2,gl.FLOAT,false,0,0);gl.enableVertexAttribArray(0);
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,gl.createBuffer());
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,new Uint16Array(tri.concat(fin)),gl.STATIC_DRAW);
    const mesh={vao,length:tri.length,tail:fin.length};
    this.meshes.set(key,mesh);
    return mesh;
  }
  releasePreview(){
    if(this.cold)return;
    this.cold=true;
    const tiny=new ImageData(1,1);
    for(let i=0;i<this.tex.length;i++)this.upload(i,tiny);
    this.canvas.width=this.canvas.height=1;
    this.gl.flush();
  }
  picture(slot,image,low){
    if(!low||Math.max(image.width,image.height)<=1440)return this.upload(slot,image);
    const ratio=1440/Math.max(image.width,image.height);
    const c=document.createElement("canvas");
    c.width=Math.max(1,Math.round(image.width*ratio));
    c.height=Math.max(1,Math.round(image.height*ratio));
    const ctx=c.getContext("2d",{alpha:false});
    ctx.imageSmoothingQuality="high";ctx.drawImage(image,0,0,c.width,c.height);
    this.upload(slot,c);
    c.width=c.height=1;
  }
  upload(i,b){
    const gl=this.gl;
    gl.activeTexture(gl.TEXTURE0+i);
    gl.bindTexture(gl.TEXTURE_2D,this.tex[i]);
    if(b instanceof Uint8Array) gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,this.mw,this.mh,0,gl.RGBA,gl.UNSIGNED_BYTE,b);
    else gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,b);
    if(i===1)gl.generateMipmap(gl.TEXTURE_2D);
  }
  readback(i){
    const gl=this.gl, fb=gl.createFramebuffer();
    gl.bindFramebuffer(gl.FRAMEBUFFER,fb);
    gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,this.tex[i],0);
    const data=new Uint8Array(this.mw*this.mh*4);
    gl.readPixels(0,0,this.mw,this.mh,gl.RGBA,gl.UNSIGNED_BYTE,data);
    gl.bindFramebuffer(gl.FRAMEBUFFER,null);gl.deleteFramebuffer(fb);
    return data;
  }
  async loadStation(valid){
    // Immutable 15 fps sample. Full-resolution editor and painted projects
    // always take the editable path. A missing pack falls back to that same path.
    const r=await fetch("station15.bin",{credentials:"omit",cache:"no-store"});
    if(!r.ok||!r.body)throw Error("station pack unavailable");
    const raw=new Uint8Array(await new Response(r.body.pipeThrough(new DecompressionStream("gzip"))).arrayBuffer());
    if(!valid())return false;
    const widths=[1440,768,768,1440,1360],heights=[810,432,432,810,765];
    const expected=4+widths.reduce((n,w,i)=>n+w*heights[i]*(i===2?1:4),0);
    if(raw.length!==expected||String.fromCharCode(...raw.subarray(0,4))!=="LM06")throw Error("invalid pack");
    const gl=this.gl;
    let start=4;
    for(let i=0;i<5;i++){
      const step=i===2?1:4,w=widths[i],h=heights[i],end=start+w*h*step;
      const bytes=raw.subarray(start,end);
      if(step===4){
        for(let k=4;k<bytes.length;k+=4){
          bytes[k]+=bytes[k-4];bytes[k+1]+=bytes[k-3];
          bytes[k+2]+=bytes[k-2];bytes[k+3]+=bytes[k-1];
        }
      }else for(let k=1;k<bytes.length;k++)bytes[k]+=bytes[k-1];
      gl.activeTexture(gl.TEXTURE0+i);
      gl.bindTexture(gl.TEXTURE_2D,this.tex[i]);
      gl.texImage2D(gl.TEXTURE_2D,0,i===2?gl.R8:gl.RGBA,w,h,0,i===2?gl.RED:gl.RGBA,gl.UNSIGNED_BYTE,bytes);
      if(i===1)gl.generateMipmap(gl.TEXTURE_2D);
      if(i===4)this.whaleCells=this.opaqueCells(bytes,w,h);
      start=end;
    }
    this.width=2720;this.height=1530;this.mw=768;this.mh=432;
    this.coast=this.sample=true;
    this.maps=this.base=null;this.cold=false;
    return true;
  }
  opaqueCells(shape,w,h){
    // Do not submit triangles where neither the whale nor its halo can
    // contribute. UVs are constant in mesh space even as the whale moves.
    // Include two texels around each cell for filtering and raster rounding.
    const cols=128,rows=76,cells=new Uint8Array(cols*rows);
    for(let y=0;y<rows*.47;y++)for(let x=37;x<cols;x++){
      const x0=Math.floor(x*w/cols)-2,x1=Math.min(w,Math.ceil((x+1)*w/cols)+2);
      const y0=Math.max(0,Math.floor(y*h/rows)-2),y1=Math.ceil((y+1)*h/rows)+2;
      check:for(let j=y0;j<y1;j++){
        for(let n=(j*w+x0)*4;n<(j*w+x1)*4;n+=4){
          if(shape[n+1]||shape[n+2]){cells[y*cols+x]=1;break check;}
        }
      }
    }
    return cells;
  }
  async load(desc,valid,low=false,readOnly=false){
    const coast=desc.key==="coast-v2",layered=desc.sample&&desc.key!=="pier-v1";
    this.whaleCells=null;
    if(coast&&low&&readOnly&&typeof DecompressionStream!=="undefined"){
      try{return await this.loadStation(valid);}
      catch{if(!valid())return false;}
    }
    const parts=await Promise.all([desc.src,desc.map,desc.map+".people.png",...(layered?[coast?"coast-sky.png":"empty.png"]:[])].map(readBitmap));
    try{
      if(!valid())return false;
      const layers=coast?coastLayers(parts[0],parts[3]):null;
      this.sample=layered;
      this.coast=coast;
      this.width=parts[0].width;this.height=parts[0].height;
      this.mw=parts[1].width;this.mh=parts[1].height;
      this.picture(0,parts[0],low);
      this.upload(1,parts[1]);this.upload(2,parts[2]);
      if(coast){
        this.picture(3,layers[0],low);this.upload(4,layers[1]);
        for(const c of layers){ c.width=1;c.height=1; }
      }
      else if(layered) {this.picture(3,parts[3],low);this.upload(4,whaleStencil());}
      else {
        this.upload(3,new ImageData(1,1));
        this.upload(4,new ImageData(1,1));
        this.gl.activeTexture(this.gl.TEXTURE3);
        this.gl.bindTexture(this.gl.TEXTURE_2D,this.tex[0]);
      }
      // Custom photos already have final masks when no brush edits are present.
      if(readOnly&&!layered){this.maps=this.base=null;this.cold=false;return true;}
      this.base=[this.readback(1),this.readback(2)];
      if(coast)coastZones(...this.base,this.mw,this.mh);
      else if(layered)stationMask(...this.base,this.mw,this.mh);
      this.maps=readOnly?this.base:this.base.map(a=>a.slice());
      if(layered)this.commit();
      this.cold=false;
      return true;
    } finally {parts.forEach(b=>b.close());}
  }
  mark(s,start=0){
    const a=this.maps[s.channel===3?1:0],ch=s.channel%3,w=this.mw,h=this.mh;
    if(s.reset){
      const b=this.base[s.channel===3?1:0];
      for(let j=ch;j<a.length;j+=4)a[j]=b[j];
      return;
    }
    const r=Math.max(1,s.r*w);
    for(let j=start;j<s.points.length;j+=2){
      const x=s.points[j]*w, y=s.points[j+1]*h;
      const x0=j?s.points[j-2]*w:x,y0=j?s.points[j-1]*h:y;
      const steps=Math.max(1,Math.ceil(Math.hypot(x-x0,y-y0)/(.4*r)));
      for(let q=1;q<=steps;q++){
        const u=x0+(x-x0)*q/steps,v=y0+(y-y0)*q/steps;
        for(let cy=Math.max(0,Math.floor(v-r));cy<=Math.min(h-1,v+r);cy++)
          for(let cx=Math.max(0,Math.floor(u-r));cx<=Math.min(w-1,u+r);cx++) {
            const dist=((cy-v)**2+(cx-u)**2)/(r*r);
            if(dist>1)continue;
            const offset=4*(cy*w+cx)+ch;
            const blend=Math.min(1,(1-dist)*2);
            a[offset]=Math.round(a[offset]*(1-blend)+(s.erase?0:255)*blend);
          }
      }
    }
  }
  rebuild(strokes){
    this.maps.forEach((a,i)=>a.set(this.base[i]));
    strokes.forEach(s=>this.mark(s));this.commit();
  }
  commit(){this.maps.forEach((a,i)=>this.upload(i+1,a));}
  draw(conf,sec,mx,my,mode){
    if(this.cold)return;
    const gl=this.gl,c=this.canvas;
    const mesh=this.mesh(conf.fps===15);
    gl.bindVertexArray(mesh.vao);
    const cap=conf.fps===15?1280:conf.fps===24?1920:2560;
    const ratio=Math.min(devicePixelRatio,cap/Math.max(1,c.clientWidth,c.clientHeight));
    let w=Math.max(2,Math.round(c.clientWidth*ratio)),h=Math.max(2,Math.round(c.clientHeight*ratio));
    if(c.width!==w||c.height!==h){ c.width=w;c.height=h;gl.viewport(0,0,w,h); }
    let fit=(this.width/this.height)/(w/h);
    const a=mode===-2?conf.depth*.01:0,zoom=1+.029*a;
    const x=Math.max(1,fit)*zoom,y=Math.max(1,1/fit)*zoom;
    const t=sec*Math.PI/12;
    const set=(pass)=>{
      gl.useProgram(pass.p);
      const u=pass.u;gl.uniform1f(u.t,t);gl.uniform2f(u.fit,x,y);
      gl.uniform2f(u.eye,-mx*a*.011,-my*a*.013);
      return u;
    };
    const u=set(this.main);
    gl.uniform1i(u.coast,this.coast?1:0);
    gl.uniform4f(u.wind,conf.sky/100,conf.water/100,conf.plant/100,conf.hair/100);
    gl.uniform1f(u.whale,conf.whale/100);
    gl.uniform1i(u.mask,mode);
    gl.disable(gl.BLEND);
    gl.uniform1i(u.layer,mode===-2?0:2);
    gl.drawElements(gl.TRIANGLES,mesh.length,gl.UNSIGNED_SHORT,0);
    if(mode!==-2)return;
    gl.enable(gl.BLEND);
    if(this.sample){
      gl.blendFunc(gl.SRC_ALPHA,gl.ONE_MINUS_SRC_ALPHA); gl.uniform1i(u.layer,1);
      gl.drawElements(gl.TRIANGLES,mesh.tail,gl.UNSIGNED_SHORT,mesh.length*2);
    }
    if(conf.lights>0){
      const z=set(this.stars);
      gl.uniform1f(z.scale,w/1470);gl.uniform1f(z.lights,conf.lights/80);
      gl.blendFunc(gl.ONE,gl.ONE);gl.drawArrays(gl.POINTS,0,74);
    }
  }
}
