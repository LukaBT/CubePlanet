// the clouds at half resolution out of a quarter of their pixels, marched this frame (uSrc, uSrc2: one of each 2 x 2, which one goes round), and the
// half resolution picture of the frame before (uSrc3, uSrc4), looked up where each bit of cloud was then
out vec4 o;layout(location=1) out float oD;
void main(){ivec2 hp=ivec2(gl_FragCoord.xy),lp=hp/2,in2=hp-lp*2,ls=textureSize(uSrc,0);int k=int(uO.z+.5);ivec2 off=ivec2(k==1||k==2?1:0,k==1||k==3?1:0);
 lp=min(lp,ls-1);vec4 c=texelFetch(uSrc,lp,0);float d=texelFetch(uSrc2,lp,0).r;
 if(in2==off){
  // marched this frame with half the steps: averaged with what it was (the visit before, steps offset), as long as that does not differ from what is round it now
  vec4 mn=c,mx=c;for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){if(x==0&&y==0)continue;vec4 s=texelFetch(uSrc,clamp(lp+ivec2(x,y),ivec2(0),ls-1),0);mn=min(mn,s);mx=max(mx,s);}
  vec2 uv=(vec2(hp)+.5)*uO.xy;vec3 p=viewRayAt(vec2(uv.x*2.-1.,1.-2.*uv.y))*min(d,60000.)+(uC-uPC);vec4 cp=uPVP*vec4(p,1.);vec2 pu=cp.xy/max(cp.w,1e-4)*.5+.5;
  if(cp.w>1e-3&&pu.x>=0.&&pu.y>=0.&&pu.x<=1.&&pu.y<=1.)c=mix(c,clamp(textureLod(uSrc3,pu,0.),mn,mx),.5);}
 else{
  // what is round it now: the old picture may not differ from all of that (a hill gone from before it, the view cut)
  vec4 mn=c,mx=c,sum=c;float dn=d,dx=d;
  for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){if(x==0&&y==0)continue;ivec2 q=clamp(lp+ivec2(x,y),ivec2(0),ls-1);vec4 s=texelFetch(uSrc,q,0);float e=texelFetch(uSrc2,q,0).r;mn=min(mn,s);mx=max(mx,s);sum+=s;dn=min(dn,e);dx=max(dx,e);}
  vec2 uv=(vec2(hp)+.5)*uO.xy;vec3 p=viewRayAt(vec2(uv.x*2.-1.,1.-2.*uv.y))*min(dn,60000.)+(uC-uPC);
  vec4 cp=uPVP*vec4(p,1.);vec2 pu=cp.xy/max(cp.w,1e-4)*.5+.5;
  // (nothing from before: the marched pixels alone, smoothly between them)
  vec4 nw=textureLod(uSrc,(vec2(hp)+.5-(vec2(off)-.5))*uO.xy,0.);
  if(cp.w<=1e-3||pu.x<0.||pu.y<0.||pu.x>1.||pu.y>1.)c=nw;
  else{vec4 h=textureLod(uSrc3,pu,0.);c=clamp(h,mn,mx);d=clamp(textureLod(uSrc4,pu,0.).r,dn,dx);if(c.a<.004)d=60000.;}}
 o=c;oD=d;}
