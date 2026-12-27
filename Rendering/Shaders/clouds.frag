out vec4 o;layout(location=1) out float oD;
vec2 rs(vec3 ro,vec3 rd,float rad){float b=dot(ro,rd),c=dot(ro,ro)-rad*rad,h=b*b-c;if(h<0.)return vec2(-1.);h=sqrt(h);return vec2(-b-h,-b+h);}
float hg(float c,float g){float g2=g*g;return(1.-g2)/pow(1.+g2-2.*g*c,1.5)*.0795775;}
vec3 ambOf(float se){return mix(vec3(.03,.04,.08),uSk[4].rgb*uSk[0].rgb,smoothstep(-.16,.3,se));}
// their colour; a closed deck has darker and lighter bands, drawn out along the way the planet turns
vec3 hue(vec3 p){vec3 c=uCl[3].rgb;if(uCl[5].y<.5)return c;p=cAt(p);float la=asin(clamp(p.y/length(p),-1.,1.)),lo=atan(p.x,p.z)/6.2831853;vec3 S=uCl[4].zxy;float w=textureLod(uCloudN,p*(1./260000.)+S,0.).r-.5;
 float f=textureLod(uCloudN,vec3(la*2.6+w*.22,lo*3.+w*.3,S.x),0.).r*.6+textureLod(uCloudN,vec3(la*9.+w*.5,lo*4.+w*.5,S.y),1.).r*.4;return c*mix(vec3(.32,.23,.12),vec3(.62,.60,.56),smoothstep(.34,.66,f));}
// into the haze with distance, by how much air there is where one looks from
vec4 hazed(vec3 c,float al,float t,vec3 d,vec3 up){float far=(1.-exp(-t/80000.))*clamp(uAir*1.2,0.,1.),hz=1.-(1.-far)*exp(-thick(uC+d*t,t));return vec4(tmap(mix(c,skyFog(d,hazeUp(normalize(mix(hazePt(d,t),up,clamp(uAir*1.2,0.,1.))))),hz)),al*(uCl[5].y>.5?1.:1.-.6*far*far));}
// thin clouds towards the edge of what one sees of their layer: from far over it (h, m) they would stand round the planet as a glassy rind
// (gB: behind them is the planet, or a closed deck; past its edge, seen from over them, they would be a second edge)
bool gB=true;float rim(float cs,float h){float k=smoothstep(0.,25000.,h);return smoothstep(0.,h>0.?mix(.1,.6,k):.05,cs)*(gB?1.:1.-smoothstep(0.,6000.,h));}
// A closed deck: its colour at a place in it. top: how high it stands there, h: how high the place is (shares of the layer), rel: its billows' light and shade
vec3 deckCol(vec3 p,float top,float h,float rel,float ph){float se=dot(uS,normalize(p)),lit=exp(-max(top-h-.1,0.)*5.);vec3 s=sunCol(se)*(.10+.90*pow(clamp(se,0.,1.),.8))*1.3*(.75+.25*min(ph,2.));return(s*mix(.17,rel,lit)+ambOf(se)*mix(.42,.5,lit))*hue(p);}
// the light and shade of heaps' puffs, once a ray: from over them their tops were one white sheet
float puff(vec3 p,float t){float z=uCl[0].y;vec3 q=cAt(p)/z+uCl[4].yzx,u=normalize(p),s=cAt(uS-u*dot(uS,u));float m=max(cMip(t,z),1.);
 float a=textureLod(uCloudN,q,m).r*.5+textureLod(uCloudN,q*2.3,m+.6).g*.5,b=textureLod(uCloudN,q+s*.07,m).r*.5+textureLod(uCloudN,(q+s*.07)*2.3,m+.6).g*.5;return clamp(mix(.62,1.12,clamp((a-.3)*2.2,0.,1.))+(a-b)*1.6,.5,1.25);}
float deckRel(vec3 p,float H,float t){vec3 u=normalize(p),s=uS-u*dot(uS,u);float l=length(s);return mix(.66,1.06,H)*(l<.01?1.:clamp(1.+1.7*l*(H-dBill(p+s/l*mix(700.,2500.,smoothstep(5000.,80000.,t)),t)),.45,1.5));}
// near, marched through; farther off its top (or, from under it, its foot) is looked at once. Both by the same light, so that nothing shows where they meet
vec4 deck(vec3 ro,vec3 d,float r,float sd,bool gnd,vec2 px,out float tf){tf=1e9;float r0=uRc0,r1=uRc1,th=r1-r0,D=9000.,t0,t1;vec2 a=rs(ro,d,r1),b=rs(ro,d,r0);if(a.y<0.||r<r0&&gnd)return vec4(0.);
 if(r<r0){t0=b.y;t1=a.y;}else if(r<r1){t0=0.;t1=b.x>0.?b.x:a.y;}else{if(a.x<0.)return vec4(0.);t0=a.x;t1=b.x>t0?b.x:a.y;}if(t0>=sd&&sd<60000.)return vec4(0.);
 float cosT=dot(d,uS),ph=mix(hg(cosT,.6),hg(cosT,-.25),.35)*12.566,rm=r0+th*.75;vec3 up=ro/r;vec4 mc=vec4(0.),fl=vec4(0.);
 vec2 m=rs(ro,d,r<r0?r0:rm);float t=r<r0?m.y:r>rm?m.x:-1.,w=t>0.&&(t<sd||sd>=60000.)?smoothstep(.4*D,D,t):0.; // (w: how much the one look is)
 if(t0<D&&w<1.){float len=min(min(t1,D*1.4),sd)-t0,N=uWt>.5&&uCloudQ>30.?floor(uCloudQ*.5):uCloudQ,jt=fract(sin(dot(px,vec2(12.9898,78.233)))*43758.5453+(uWt>.5?(uWt-1.)*.618034:0.)),T=1.,rel=-1.,H=0.;vec3 S=vec3(0.);
  if(len>0.)for(int i=0;i<64;i++){if(float(i)>=N||T<.01)break;float x0=(float(i)+jt)/N,x1=min(1.,(float(i)+1.+jt)/N),ta=t0+len*pow(x0,1.7),dt=len*(pow(x1,1.7)-pow(x0,1.7));if(dt<=0.)break;
   vec3 p=ro+d*(ta+.5*dt);float h=(length(p)-r0)/th;H=dBill(p,ta);float top=.45+.5*H-.10*textureLod(uCloudN,cAt(p)*(1./700.)+uWindD,cMip(ta,700.)).g*(1.-smoothstep(2000.,6000.,ta)),dn=smoothstep(0.,.14,top-h)*smoothstep(0.,.05,h);
   if(dn>.003){if(rel<0.){rel=deckRel(p,H,ta);tf=ta;}float tr=exp(-dn*.009*dt);S+=T*(1.-tr)*deckCol(p,top,h,rel,ph);T*=tr;}}
  if(T<.997)mc=hazed(S/(1.-T),1.-T,tf,d,up);}
 if(w>0.){vec3 p=ro+d*t;float H=dBill(p,t),top=.45+.5*H;fl=hazed(deckCol(p,top,r<r0?0.:top,r<r0?1.:deckRel(p,H,t),ph),1.,t,d,up);tf=min(tf,t);}
 float al=mix(mc.a,fl.a,w);return vec4(al>1e-4?mix(mc.rgb*mc.a,fl.rgb*fl.a,w)/al:vec3(0.),al);}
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
 float s0=max(t0,.25*D),s1=t1,jt=fract(sin(dot(px,vec2(12.9898,78.233)))*43758.5453+(uWt>.5?(uWt-1.)*.618034:0.));
 if(s1>s0){float rm=L==0?cMid():(r0+r1)*.5;vec2 m=rs(ro,d,rm);float tm=r>rm?m.x:m.y,rest=1.;bool one=s1-s0<5000.+4000.*jt;if(!one)s1=min(s1,120000.); /* (the two looks pass into each other) */ gCL=-10.;vec3 sum=vec3(0.);
  for(int i=0;i<5;i++){if(one&&i>0||rest<.03)break;float x0=float(i)/5.,x1=(float(i)+1.)/5.,ta=one?(tm>s0&&tm<s1?tm:.5*(s0+s1)):mix(s0,s1,pow((float(i)+jt)/5.,1.5)),w=smoothstep(.25*D,D,ta);if(ta>=sd&&sd<60000.)break;
   vec3 p=ro+d*ta,pu=normalize(p);float se=dot(uS,pu),cs=abs(dot(d,pu)),h=(length(p)-r0)/th,x=L==0?(one?cDensL(p,ta):cDensH(p,h,ta)):mDens(p,one?.5:h,ta)*uCl[3].w,al=min(smoothstep(.02,.45,x),.995);
   al=one?1.-pow(1.-al,clamp(.45/max(cs,.02),1.,3.)):al*min(1.,(s1-s0)*(pow(x1,1.5)-pow(x0,1.5))/2500.);if(L==1)al*=.85;if(one)al*=L==1?rim(cs,r-r1):smoothstep(0.,.05,cs);else if(!gB&&r>r1)al*=1.-smoothstep(L==1?0.:3000.,L==1?6000.:22000.,r-r1); /* (past the planet's edge, from over them: crumbs round it) */ al*=w;if(al<.003)continue;
   float ud=r<rm?al*.3:0.,dim=1.-.94*ud;if(L==0&&r<rm){ud=mix(ud,.75,gWet);dim*=1.-.72*gWet;} /* (their underside) */
   vec4 q=hazed((sunCol(se)*1.4*(.5*ph+.4)*(1.-.35*al)*dim+ambOf(se)*.8*(1.-.62*ud))*(L==0&&r>rm?puff(p,ta):1.)*hue(p),al,ta,d,up);sum+=q.rgb*q.a*rest;rest*=1.-q.a;tl=min(tl,ta);}
  if(rest<.997)fl=vec4(sum/(1.-rest),1.-rest);}
 if(t0<D){t1=min(min(t1,D),sd);
  if(t1>t0){gCL=cLarge(ro+d*t0,0.); // (the large weather where the ray enters: it hardly changes over the few km it marches)
  // a quarter of the pixels a frame (uWt > .5): half the steps, their offset moved on each visit; cloud_resolve.frag averages two visits (as fine as all the steps)
  float len=t1-t0,N=uWt>.5&&uCloudQ>30.?floor(uCloudQ*.5):uCloudQ,T=1.,tH=-1.;if(L==1)N=max(6.,floor(N*.45));vec3 S=vec3(0.),hu=hue(ro+d*t0);
  float sig=L==0?uCl[0].w:.006*uCl[3].w,dw=gWet*(1.-smoothstep(r0,r1+1500.,r)); /* (rain clouds are dark from under them, not from over them) */ int NL=L==1?1:uCloudQ>50.?6:uCloudQ>30.?5:3;
  for(int i=0;i<64;i++){if(float(i)>=N||T<.02)break;
   // steps grow with distance: detail up close, still reaching far clouds
   float x0=(float(i)+jt)/N,x1=min(1.,(float(i)+1.+jt)/N),ta=t0+len*pow(x0,1.6),dt=len*(pow(x1,1.6)-pow(x0,1.6));if(dt<=0.)break;
   vec3 p=ro+d*(ta+.5*dt);float pr=length(p),h=(pr-r0)/th,dn=(L==0?cDens(p,h,false):mDens(p,h,0.))*(1.-smoothstep(.25*D,D,ta));
   if(dn>.003){if(tH<0.){tH=ta;if(L==0&&r>r0)hu*=mix(1.,puff(p,ta),smoothstep(r0,r1,r));}
    vec3 pu=p/pr;float se=dot(uS,pu),ld=0.,ls=L==0?th*.04:th*.35;vec3 q=p;
    for(int k=0;k<6;k++){if(k>=NL)break;q+=uS*ls;float hq=(length(q)-r0)/th;if(hq>1.||hq<0.)break;ld+=(L==0?cDens(q,hq,k>2):mDens(q,hq,0.))*ls;ls*=1.7;}
    if(L==0&&r>r1)ld*=1.-.85*smoothstep(.1*D,.5*D,ta); /* (their own shadows soften with distance, into the one look farther off, which has none) */ float beer=exp(-ld*sig*1.8),pw=1.-exp(-ld*sig*3.),ms=exp(-ld*sig*.3)*.4*(L==0?1.-.75*dw*(1.-h):1.); // Beer-Lambert, powder (dark edges facing away), cheap multiple scattering
    vec3 lc=(sunCol(se)*1.5*(beer*mix(1.,pw*2.,.5)*ph+ms)+(ambOf(se)*(L==0?(.25+.75*h*h)*(1.-.5*dw*(1.-h)):.7)+(L==0?uWx[2].w*gWet*vec3(1.1,1.2,1.7):vec3(0.))))*hu;
    float tr=exp(-dn*sig*dt);S+=T*lc*(1.-tr);T*=tr;}}
  float al=1.-T;if(al>.003){tf=tH>0.?tH:t0;mc=hazed(S/max(al,1e-3),al,tf,d,up);}}}
 if(fl.a>.002)tf=min(tf,tl);float k=(1.-mc.a)*fl.a,al=mc.a+k;return vec4(al>1e-4?(mc.rgb*mc.a+fl.rgb*k)/al:vec3(0.),al);}
// the veils: thin, so looked at once wherever they are
vec4 veil(vec3 ro,vec3 d,float r,float sd,bool gnd,out float t){t=1e9;float rv=uCl[2].x;if(uCl[2].w<=0.||r<rv&&gnd)return vec4(0.);vec2 m=rs(ro,d,rv);float x=r<rv?m.y:m.x;if(x<=0.||x>=sd&&sd<60000.)return vec4(0.);
 t=x;gCL=-10.;vec3 p=ro+d*x,pu=normalize(p);float se=dot(uS,pu),cs=abs(dot(d,pu)),al=1.-pow(1.-vDens(p,x)*uCl[2].w,clamp(.6/max(cs,.02),1.,2.2));al*=smoothstep(0.,2500.,abs(r-rv))*rim(cs,r-rv); /* (thin: near it there is less and less of it to see, so one goes through it without a step) */
 float cosT=dot(d,uS),ph=mix(hg(cosT,.7),hg(cosT,-.2),.4)*12.566;return hazed((sunCol(se)*1.9*(.22*ph+.4)+ambOf(se)*.8)*uCl[3].rgb,al,x,d,ro/r);}
// what hangs under the clouds: curtains of rain and snow, fog in low ground, dust; seen from afar and from over them. On the ground's own pixels without the haze round the camera, which they have already (uFog)
vec4 low(vec3 ro,vec3 d,float r,float sd,vec2 px,out float tf){tf=1e9;if(uWx[0].x<0.||uWx[3].y<.5)return vec4(0.);bool du=uWx[1].w>.5;float top=du?uWx[1].x:max(uWx[1].z,uWx[1].y);vec2 a=rs(ro,d,top);if(a.y<0.)return vec4(0.);
 float t0=max(a.x,0.),t1=min(a.y,sd<60000.?sd:90000.);vec2 g=rs(ro,d,uR);if(g.x>0.)t1=min(t1,g.x+3000.);if(uWx[3].x>0.&&r>uWx[1].z)return vec4(0.);if(t1<=t0)return vec4(0.);
 float jt=fract(sin(dot(px,vec2(39.3468,11.135)))*24634.6345),T=1.,own=sd<60000.?uWx[0].z:0.,near=1e9,dk=0.,sm=0.;int N=r>uWx[1].z?4:6; /* (from over them they are seen through at once) */
 for(int i=0;i<N;i++){float x0=float(i)/float(N),x1=float(i+1)/float(N),e=t1-t0>30000.?1.8:1.3,ta=t0+(t1-t0)*pow((float(i)+jt)/float(N),e),dt=(t1-t0)*(pow(x1,e)-pow(x0,e));vec3 p=ro+d*ta;float h=length(p);vec4 w=wxAt(p);
  float s=0.;if(du)s=w.b*w.b*(1./2600.)*smoothstep(uWx[1].x,mix(uR,uWx[1].x,.35),h);else{s=w.g*w.g*(uWx[3].x>0.?1.1e-4:1.5e-4)*smoothstep(uWx[1].z,uWx[1].z-300.,h)*(uWx[3].x>0.?smoothstep(uWx[3].x,mix(uWx[3].x,uWx[1].z,.6),h):1.)*mix(.55,1.,textureLod(uCloudN,vec3(p.x+p.z,p.y,p.x-p.z)*(1./6000.),1.).g);dk+=s*dt;s+=w.b*w.b*(1./260.)*smoothstep(uWx[1].y,uWx[1].y-90.,h)*(ta<25000.?1.:0.);}
  s=max(s-own*(ta<4000.?1.:exp(-(ta-4000.)/6000.)),0.);if(s*dt>.004&&near>1e8)near=ta;T*=exp(-s*dt);sm+=s*dt;}
 float al=1.-T;if(al<.004)return vec4(0.);tf=max(near*.6,1.);al*=exp(-thick(ro+d*tf,tf));vec3 pu=normalize(ro+d*min(t1,20000.));float se=dot(uS,pu);vec3 c=skyFog(d,hazeUp(pu));if(du)c=mix(c,(sunCol(se)*.42+ambOf(se)*.5)*uWx[2].rgb,.6)*mix(1.,.72,al);else c=mix(c,ambOf(se)*.42+sunCol(se)*.05,clamp(dk/max(sm,1e-4),0.,1.)*.75)*mix(vec3(1.),uCl[3].rgb,uCl[5].y);
 return vec4(tmap(c),al);}
void main(){
 // (uWt: a quarter of the pixels, the one of each 2 x 2 whose turn it is, uO.z: cloud_resolve.frag puts them together)
 vec2 px=gl_FragCoord.xy,uv=vec2(vQ.x*.5+.5,.5-.5*vQ.y);vec3 d;
 if(uWt>.5){int k=int(uO.z+.5);px=floor(px)*2.+vec2(k==1||k==2?1.5:.5,k==1||k==3?1.5:.5);uv=px*uO.xy;d=viewRayAt(vec2(uv.x*2.-1.,1.-2.*uv.y));}else d=viewRay();
 vec3 ro=uC;float r=length(ro);
 vec4 g4=textureGather(uSrc,uv,0);float sd=max(max(g4.x,g4.y),max(g4.z,g4.w)); // farthest scene point under this half-res pixel
 o=vec4(0.);oD=60000.; // (the distances are half floats, 65,504 at most: a scene distance past 60 km is far)
 bool gnd=r>uR?rs(ro,d,uR).x>0.:dot(ro,d)<0.;
 vec4 c0=vec4(0.),c1=vec4(0.),c2;float t0=1e9,t1=1e9,t2;
 bool cl=uCl[5].y>.5;gB=cl&&r>uRc1?rs(ro,d,uRc1).x>0.:gnd;if(cl)c0=deck(ro,d,r,sd,r<uRc0&&dot(ro,d)<0.&&rs(ro,d,uR*.985).x>0.,px,t0); /* (a little under the ground's level: its edge is not that round, and nothing was drawn in the sliver between) */ else if(uCl[0].z>0.)c0=vol(0,ro,d,r,sd,gnd,px,t0);float tl=1e9;vec4 lo=r>uWx[1].z&&uWx[1].w<.5&&c0.a>.93?vec4(0.):low(ro,d,r,sd,px,tl); /* (from over the clouds, what is under a thick one is not seen) */if(uCl[3].w>0.)c1=vol(1,ro,d,r,sd,gnd,px,t1);c2=veil(ro,d,r,sd,gnd,t2);
 // the nearest over the others
 if(t1<t0){vec4 c=c0;c0=c1;c1=c;float t=t0;t0=t1;t1=t;}if(t2<t1){vec4 c=c1;c1=c2;c2=c;float t=t1;t1=t2;t2=t;}if(t1<t0){vec4 c=c0;c0=c1;c1=c;float t=t0;t0=t1;t1=t;}
 float k1=(1.-c0.a)*c1.a,k2=(1.-c0.a)*(1.-c1.a)*c2.a,al=c0.a+k1+k2;bool under=lo.a>0.&&(r<(uWx[1].w>.5?uWx[1].x:uWx[1].z)&&tl<t0||c0.a<.01); /* (from over them they lie behind the clouds) */if(al<.003&&lo.a<=0.)return;
 o=vec4(c0.rgb*c0.a+c1.rgb*k1+c2.rgb*k2,al);if(lo.a>0.)o=under?vec4(lo.rgb*lo.a+o.rgb*(1.-lo.a),lo.a+al*(1.-lo.a)):vec4(o.rgb+lo.rgb*lo.a*(1.-al),al+lo.a*(1.-al)); /* (times how much they hide: so that what is averaged with nothing beside a cloud does not get a dark edge) */ oD=min(c0.a>.01?t0:c1.a>.01?t1:c2.a>.01?t2:tl,60000.);if(lo.a>.02)oD=min(oD,tl);}
