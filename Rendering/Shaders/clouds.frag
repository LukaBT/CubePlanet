out vec4 o;layout(location=1) out float oD;
vec2 rs(vec3 ro,vec3 rd,float rad){float b=dot(ro,rd),c=dot(ro,ro)-rad*rad,h=b*b-c;if(h<0.)return vec2(-1.);h=sqrt(h);return vec2(-b-h,-b+h);}
float hg(float c,float g){float g2=g*g;return(1.-g2)/pow(1.+g2-2.*g*c,1.5)*.0795775;}
vec3 ambOf(float se){return mix(vec3(.03,.04,.08),uSk[4].rgb*uSk[0].rgb,smoothstep(-.16,.3,se));}
// their colour; a closed deck has darker and lighter bands, drawn out along the way the planet turns
vec3 hue(vec3 p){vec3 c=uCl[3].rgb;if(uCl[5].y<.5)return c;float la=asin(clamp(p.y/length(p),-1.,1.)),lo=atan(p.x,p.z)/6.2831853;vec3 S=uCl[4].zxy;float w=textureLod(uCloudN,p*(1./260000.)+S,0.).r-.5;
 float f=textureLod(uCloudN,vec3(la*2.6+w*.22,lo*3.+w*.3,S.x),0.).r*.6+textureLod(uCloudN,vec3(la*9.+w*.5,lo*4.+w*.5,S.y),1.).r*.4;return c*mix(vec3(.36,.31,.24),vec3(.68,.65,.60),smoothstep(.3,.72,f));}
// into the haze with distance, by how much air there is where one looks from
vec4 hazed(vec3 c,float al,float t,vec3 d,vec3 up){float hz=(1.-exp(-t/80000.))*clamp(uAir*1.2,0.,1.);return vec4(tmap(mix(c,skyFog(d,up),hz)),al*(1.-.6*hz*hz));}
// thin clouds towards the edge of what one sees of their layer: from far over it (h, m) they would stand round the planet as a glassy rind
float rim(float cs,float h){return smoothstep(0.,mix(.05,.45,smoothstep(8000.,60000.,h)),cs);}
// One layer with a thickness (0: the heaps, 1: the flakes): what of it lies near is marched through; what is farther than D is looked at once, where the view crosses its middle, its shapes from the noise's
// mip that fits the pixel, lit as the marched ones are. The one passes into the other along each line of sight, by how far off a cloud is, from wherever one looks, in the layer too. (By the height one looked from, clouds more than 20 km off were
// left out from under 8 km over them, and were all there at once above that.) Its colour, how much it hides; tf: how far off
vec4 vol(int L,vec3 ro,vec3 d,float r,float sd,bool gnd,vec2 px,out float tf){
 float r0=L==0?uRc0:uCl[1].x,r1=L==0?uRc1:uCl[1].y,th=r1-r0,D=L==0?clamp(th*13.,12000.,34000.):16000.;tf=1e9;
 vec2 a=rs(ro,d,r1),b=rs(ro,d,r0);float t0,t1;if(a.y<0.)return vec4(0.);
 if(r<r0){if(gnd)return vec4(0.);t0=b.y;t1=a.y;}
 else if(r<r1){t0=0.;t1=b.x>0.?b.x:a.y;}
 else{if(a.x<0.)return vec4(0.);t0=a.x;t1=b.x>t0?b.x:a.y;}
 if(t0>=sd&&sd<60000.)return vec4(0.);
 float cosT=dot(d,uS),ph=mix(hg(cosT,.6),hg(cosT,-.25),.35)*12.566;vec4 fl=vec4(0.),mc=vec4(0.);float tl=1e9;vec3 up=ro/r;
 // what is far off: across the layer in one look; along it (from in it, or level with it) in five
 float s0=max(t0,.55*D),s1=min(t1,120000.),jt=fract(sin(dot(px,vec2(12.9898,78.233)))*43758.5453+(uWt>.5?(uWt-1.)*.618034:0.));
 if(s1>s0){float rm=L==0?cMid():(r0+r1)*.5;vec2 m=rs(ro,d,rm);float tm=r>rm?m.x:m.y,rest=1.;bool one=s1-s0<7000.;gCL=-10.;vec3 sum=vec3(0.);
  for(int i=0;i<5;i++){if(one&&i>0||rest<.03)break;float x0=float(i)/5.,x1=(float(i)+1.)/5.,ta=one?(tm>s0&&tm<s1?tm:.5*(s0+s1)):mix(s0,s1,pow((float(i)+jt)/5.,1.5)),w=smoothstep(.55*D,D,ta);if(ta>=sd&&sd<60000.)break;
   vec3 p=ro+d*ta,pu=normalize(p);float se=dot(uS,pu),cs=abs(dot(d,pu)),h=(length(p)-r0)/th,x=L==0?(one?cDensL(p,ta):cDensH(p,h,ta)):mDens(p,one?.5:h,ta)*uCl[3].w,al=min(smoothstep(.02,.45,x),.995);
   al=one?1.-pow(1.-al,clamp(.45/max(cs,.02),1.,3.)):al*min(1.,(s1-s0)*(pow(x1,1.5)-pow(x0,1.5))/2500.);if(L==1)al*=.85;if(one)al*=L==1?rim(cs,r-r1):smoothstep(0.,.05,cs);al*=w;if(al<.003)continue;
   float ud=r<rm?al*(.3+.7*uCl[5].y):0.,dim=1.-.94*ud; /* (their underside) */
   vec4 q=hazed((sunCol(se)*1.9*(.5*ph+.4)*(1.-.4*al)*dim+ambOf(se)*.8*(1.-.62*ud))*hue(p),al,ta,d,up);sum+=q.rgb*q.a*rest;rest*=1.-q.a;tl=min(tl,ta);}
  if(rest<.997)fl=vec4(sum/(1.-rest),1.-rest);}
 if(t0<D){t1=min(min(t1,D),sd);
  if(t1>t0){gCL=cLarge(ro+d*t0,0.); // (the large weather where the ray enters: it hardly changes over the few km it marches)
  // a quarter of the pixels a frame (uWt > .5): half the steps, their offset moved on each visit; cloud_resolve.frag averages two visits (as fine as all the steps)
  float len=t1-t0,N=uWt>.5&&uCloudQ>30.?floor(uCloudQ*.5):uCloudQ,T=1.,tH=-1.;if(L==1)N=max(6.,floor(N*.45));vec3 S=vec3(0.),hu=hue(ro+d*t0);
  float sig=L==0?uCl[0].w:.006*uCl[3].w;int NL=L==1?1:uCloudQ>50.?6:uCloudQ>30.?5:3;
  for(int i=0;i<64;i++){if(float(i)>=N||T<.02)break;
   // steps grow with distance: detail up close, still reaching far clouds
   float x0=(float(i)+jt)/N,x1=min(1.,(float(i)+1.+jt)/N),ta=t0+len*pow(x0,1.6),dt=len*(pow(x1,1.6)-pow(x0,1.6));if(dt<=0.)break;
   vec3 p=ro+d*(ta+.5*dt);float pr=length(p),h=(pr-r0)/th,dn=(L==0?cDens(p,h,false):mDens(p,h,0.))*(1.-smoothstep(.55*D,D,ta));
   if(dn>.003){if(tH<0.)tH=ta;
    vec3 pu=p/pr;float se=dot(uS,pu),ld=0.,ls=L==0?th*.04:th*.35;vec3 q=p;
    for(int k=0;k<6;k++){if(k>=NL)break;q+=uS*ls;float hq=(length(q)-r0)/th;if(hq>1.||hq<0.)break;ld+=(L==0?cDens(q,hq,k>2):mDens(q,hq,0.))*ls;ls*=1.7;}
    float beer=exp(-ld*sig*1.8),pw=1.-exp(-ld*sig*3.),ms=exp(-ld*sig*.3)*.4; // Beer-Lambert, powder (dark edges facing away), cheap multiple scattering
    vec3 lc=(sunCol(se)*2.0*(beer*mix(1.,pw*2.,.5)*ph+ms)*(1.-.5*uStorm)+ambOf(se)*(L==0?.25+.75*h*h:.7)*(1.-.45*uStorm))*hu;
    float tr=exp(-dn*sig*dt);S+=T*lc*(1.-tr);T*=tr;}}
  float al=1.-T;if(al>.003){tf=tH>0.?tH:t0;mc=hazed(S/max(al,1e-3),al,tf,d,up);}}}
 if(fl.a>.002)tf=min(tf,tl);float k=(1.-mc.a)*fl.a,al=mc.a+k;return vec4(al>1e-4?(mc.rgb*mc.a+fl.rgb*k)/al:vec3(0.),al);}
// the veils: thin, so looked at once wherever they are
vec4 veil(vec3 ro,vec3 d,float r,float sd,bool gnd,out float t){t=1e9;float rv=uCl[2].x;if(uCl[2].w<=0.||r<rv&&gnd)return vec4(0.);vec2 m=rs(ro,d,rv);float x=r<rv?m.y:m.x;if(x<=0.||x>=sd&&sd<60000.)return vec4(0.);
 t=x;gCL=-10.;vec3 p=ro+d*x,pu=normalize(p);float se=dot(uS,pu),cs=abs(dot(d,pu)),al=1.-pow(1.-vDens(p,x)*uCl[2].w,clamp(.6/max(cs,.02),1.,2.2));al*=smoothstep(0.,500.,abs(r-rv))*rim(cs,r-rv);
 float cosT=dot(d,uS),ph=mix(hg(cosT,.7),hg(cosT,-.2),.4)*12.566;return hazed((sunCol(se)*1.9*(.22*ph+.4)+ambOf(se)*.8)*uCl[3].rgb,al,x,d,ro/r);}
void main(){
 // (uWt: a quarter of the pixels, the one of each 2 x 2 whose turn it is, uO.z: cloud_resolve.frag puts them together)
 vec2 px=gl_FragCoord.xy,uv=vec2(vQ.x*.5+.5,.5-.5*vQ.y);vec3 d;
 if(uWt>.5){int k=int(uO.z+.5);px=floor(px)*2.+vec2(k==1||k==2?1.5:.5,k==1||k==3?1.5:.5);uv=px*uO.xy;d=viewRayAt(vec2(uv.x*2.-1.,1.-2.*uv.y));}else d=viewRay();
 vec3 ro=uC;float r=length(ro);
 vec4 g4=textureGather(uSrc,uv,0);float sd=max(max(g4.x,g4.y),max(g4.z,g4.w)); // farthest scene point under this half-res pixel
 o=vec4(0.);oD=60000.; // (the distances are half floats, 65,504 at most: a scene distance past 60 km is far)
 bool gnd=r>uR?rs(ro,d,uR).x>0.:dot(ro,d)<0.;
 vec4 c0=vec4(0.),c1=vec4(0.),c2;float t0=1e9,t1=1e9,t2;
 if(uCl[0].z>0.)c0=vol(0,ro,d,r,sd,gnd,px,t0);if(uCl[3].w>0.)c1=vol(1,ro,d,r,sd,gnd,px,t1);c2=veil(ro,d,r,sd,gnd,t2);
 // the nearest over the others
 if(t1<t0){vec4 c=c0;c0=c1;c1=c;float t=t0;t0=t1;t1=t;}if(t2<t1){vec4 c=c1;c1=c2;c2=c;float t=t1;t1=t2;t2=t;}if(t1<t0){vec4 c=c0;c0=c1;c1=c;float t=t0;t0=t1;t1=t;}
 float k1=(1.-c0.a)*c1.a,k2=(1.-c0.a)*(1.-c1.a)*c2.a,al=c0.a+k1+k2;if(al<.003)return;
 o=vec4((c0.rgb*c0.a+c1.rgb*k1+c2.rgb*k2)/al,al);oD=min(c0.a>.01?t0:c1.a>.01?t1:t2,60000.);}
