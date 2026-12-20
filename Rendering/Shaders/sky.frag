out vec4 o;layout(location=1) out float oD;
float h13(vec3 p){p=fract(p*.1031);p+=dot(p,p.zyx+31.32);return fract((p.x+p.y)*p.z);}
// a giant's ring where the view meets its plane: c the body's way, D how far (its radii), L its sun; t how far the ring is there. In bands, with a gap; the body's shadow lies across it
vec4 ringAt(int k,vec3 d,vec3 c,float D,vec3 L,out float t){vec3 n=uRg[k*2].xyz;vec4 g=uRg[k*2+1];float dn=dot(d,n);t=-1.;if(abs(dn)<1e-5)return vec4(0.);
 t=dot(c,n)*D/dn;if(t<=0.)return vec4(0.);vec3 p=d*t-c*D;float r=length(p);if(r<g.x||r>g.y)return vec4(0.);
 float q=(r-g.x)/(g.y-g.x),far=1.-smoothstep(4.,60.,t),b1=textureLod(uN,vec3(q*2.3,.37,.71),0.).r,b2=textureLod(uN,vec3(q*11.,.13,.29),0.).r;
 float a=g.z*(.5+.5*smoothstep(.1,.4,q))*(.62+.5*b1+.35*(b2-.5)*far)*(1.-.92*smoothstep(.022,.012,abs(q-.72)))*smoothstep(0.,.02,q)*smoothstep(1.,.985,q);
 float sh=1.,b=dot(p,L);if(b<0.)sh=smoothstep(.985,1.015,length(p-L*b));
 float lit=dot(c,n)*dot(L,n)<0.?1.:.4; // (from its dark side only what shines through)
 return vec4(mix(vec3(.42,.36,.29),vec3(.80,.71,.56),smoothstep(.1,.5,g.z*(.4+.6*q)))*(.75+.4*b1)*uSk[5].rgb*(lit*sh+.015),clamp(a,0.,1.));}
// a comet's tail: from A along T, as wide at its end as w1 (of its length); how near the view comes to it
float tailAt(vec3 d,vec3 A,vec3 T,float w0,float w1){vec3 p=A-d*dot(A,d),q=T-d*dot(T,d);float s=clamp(-dot(p,q)/max(dot(q,q),1e-9),0.,1.);if(dot(A+T*s,d)<=0.)return 0.;
 float w=w0+w1*s*length(T),l=length(p+q*s)/w;return exp(-l*l)*(1.-s)*(1.-s)*w0/(w0+.35*w1*s*length(T));}
vec3 comets(vec3 d){vec3 c=vec3(0.);int n=int(uSk[3].w+.5);for(int i=0;i<2;i++){if(i>=n)break;vec4 a=uCm[i*3];
  if(a.w<0.){float k=max(dot(d,uCm[i*3+1].xyz),0.);c-=vec3(.30,.42,.46)*a.w*(.10+.5*pow(k,7.)+.8*pow(k,60.));continue;} // (standing on it: its own haze, brightest away from the sun)
  float l=length(d-a.xyz),h=uCm[i*3+1].w;c+=a.w*(vec3(.55,.85,.72)*.9*exp(-l*l/(h*h))+vec3(1.)*1.6*exp(-l*l/(h*h*.02)));
  c+=a.w*(vec3(.35,.60,1.)*.55*tailAt(d,a.xyz,uCm[i*3+1].xyz,h*.5,.05)+vec3(1.,.86,.62)*.75*tailAt(d,a.xyz,uCm[i*3+2].xyz,h*.6,.16));}
 return c;}
// the planets and moons, the farther first (Orrery): points of light, or discs with their own map, lit by the sun as it stands to them. They hide what is behind
// them; the air's own light comes over them, so that by day a moon is pale and its dark side the colour of the sky. cov: is one here?
vec3 bodies(vec3 d,vec3 sp,float ext,out float cov){cov=0.;int n=int(uSk[1].w+.5),rn=int(uSk[2].w+.5);
 for(int i=0;i<16;i++){if(i>=n)break;vec4 a=uBd[i*4];vec3 q=d-a.xyz;float s=a.w,l=length(q);
  if(s<0.){if(l<.006)sp+=pow(uBd[i*4+3].rgb,vec3(1.6))*uBd[i*4+2].w*exp(-l*l/1.3e-6)*ext;continue;}
  int rk=-1;for(int k=0;k<4;k++)if(k<rn&&int(uRg[k*2].w+.5)==i)rk=k;vec4 rg=vec4(0.);float rt=0.;
  if(rk>=0){rg=ringAt(rk,d,a.xyz,1./s,uBd[i*4+1].xyz,rt);if(rt*dot(a.xyz,d)*s>1.){sp=mix(sp,rg.rgb*ext,rg.a);cov=mix(cov,1.,rg.a);rg.a=0.;}} // (its far half behind the body)
  if(l<=s*1.4+.01){
  vec4 L=uBd[i*4+1],F=uBd[i*4+2],c=uBd[i*4+3];q-=a.xyz*dot(q,a.xyz);float r=length(q)/s,px=.0009/s,e=1.-smoothstep(1.-px,1.+px,r);
  vec3 nn=q/(s*max(r,1.))-a.xyz*sqrt(max(0.,1.-r*r));float nl=dot(nn,L.xyz),lit=c.w>.5?smoothstep(-.12,.45,nl):smoothstep(-.02,.22,nl)*(.6+.4*max(nl,0.));
  if(rk>=0){vec3 ax=uRg[rk*2].xyz;vec4 g=uRg[rk*2+1];float ln=dot(L.xyz,ax),tt=abs(ln)<1e-4?-1.:-dot(nn,ax)/ln;if(tt>0.){float rr=length(nn+L.xyz*tt);lit*=1.-.8*g.z*smoothstep(g.x-.01,g.x+.02,rr)*smoothstep(g.y+.01,g.y-.02,rr);}} // (the ring's shadow)
  if(c.w>.5)sp+=vec3(.3,.5,1.)*exp(-max(r-1.,0.)*28.)*step(1.,r)*lit*.5*uSk[5].rgb*ext; // (its air, a thin bright line round it)
  if(e>0.){
  vec3 al=c.rgb;if(L.w>-.5){vec3 y=normalize(vec3(0.,1.,0.)-F.xyz*F.y),x=cross(y,F.xyz);
   al=textureLod(uSkyM,vec3(atan(dot(nn,x),dot(nn,F.xyz))/6.2831853+.5,.5-asin(clamp(dot(nn,y),-1.,1.))/3.1415927,L.w),max(0.,log2(.07/s))).rgb;}
  vec3 m=pow(al,vec3(2.2))*F.w*(lit+.012)*uSk[5].rgb;if(c.w>.5)m+=vec3(.3,.5,1.)*pow(r,7.)*lit*.35*uSk[5].rgb;
  sp=mix(sp,m*ext,e);cov=mix(cov,1.,e);}}
  if(rg.a>0.){sp=mix(sp,rg.rgb*ext,rg.a);cov=mix(cov,1.,rg.a);}}
 return sp;}
void main(){vec3 d=viewRay();float r=length(uC);vec3 up=uC/r;float alt=max(r-uR,0.);
 float dens=sqrt(clamp(uAir,0.,1.)),se=dot(uS,up),mu=dot(d,up);
 vec3 col=skyCol(d,up,uS)*dens;
 vec3 dq=uSk[9].xyz*d.x+uSk[10].xyz*d.y+uSk[11].xyz*d.z; // (the stars stand still: the world turns under them)
 vec3 sp=dq*170.,ip=floor(sp),fp=fract(sp)-.5;float hv=h13(ip);
 float star=step(.985,hv)*(1.-smoothstep(.08,.3,length(fp)))*(.55+.45*sin(uTime*2.5+hv*80.));
 float sv=mix(1.,1.-smoothstep(-.14,.12,se),dens)*mix(1.,smoothstep(-.03,.2,mu),dens);
 vec3 far=star*(1.-uOvc)*vec3(.8,.9,1.)*2.2*sv*(.4+.6*fract(hv*91.));
 if(uSk[3].w>.5)far+=comets(d)*(1.-uOvc)*sv*(uCm[0].w<0.?1.:mix(1.,smoothstep(.0,.25,mu),dens));
 float nf=1.-smoothstep(-.12,.1,se);
 if(nf>.01&&uOvc<.97&&uAT>0.){vec3 ac=vec3(0.);float ro2=dot(uC,uC),bb=dot(uC,d),jt=fract(52.9829189*fract(dot(gl_FragCoord.xy,vec2(.06711056,.00583715)))),tt=uTime;
  for(int i=0;i<40;i++){float f=(float(i)+jt)/40.,rr=uR+uAT*(.1+.32*f),c=ro2-rr*rr,h=bb*bb-c;if(h<0.)continue;float sq=sqrt(h),t=c>0.?-bb-sq:-bb+sq;if(t<0.)continue;
   vec3 pn=normalize(uC+d*t);float lon=atan(pn.z,pn.x)*(pn.y>0.?1.:-1.),lat=abs(asin(clamp(pn.y,-1.,1.)));
   float fold=.05*sin(lon*3.+tt*.04)+.025*sin(lon*7.-tt*.07+1.)+.01*sin(lon*17.+tt*.15);
   float c1=1.22+fold,c2=1.0+.7*fold+.03*sin(lon*5.+2.+tt*.05),w=.02;
   float cur=exp(-pow((lat-c1)/w,2.))+.6*exp(-pow((lat-c2)/(w*1.3),2.));
   if(cur<.02)continue;
   float lt=lon/6.2832,ray=smoothstep(.4,.64,texture(uN,vec3(lt*45.,.3,tt*.004)).r*.6+texture(uN,vec3(lt*13.,.6,tt*.002)).r*.4),
    pulse=.65+.35*sin(tt*.35+lon*4.),
    vp=smoothstep(0.,.12,f)*exp(-f*4.5);
   vec3 col2=mix(vec3(.15,1.,.45),vec3(.9,.12,.3),smoothstep(.45,1.,f));col2=mix(vec3(.5,.25,.9),col2,smoothstep(0.,.1,f));
   ac+=col2*cur*ray*pulse*vp*.2;}
  col+=ac*nf*(1.-uOvc)*1.3;}
 float sr=uSk[0].w,s=length(d-uS),open=uSk[5].w,cov,night=1.-smoothstep(-.1,.2,se);
 far+=smoothstep(sr*1.06,sr*.96,s)*mix(vec3(1.,.96,.9),sunTint(se),dens)*uSk[5].rgb*30.*(1.-.97*uOvc);
 far+=pow(1.-open,6.)*exp(-max(s/sr-1.,0.)*1.6)*vec3(.75,.85,1.)*.9; // (covered whole: the sun's corona round what covers it)
 col+=bodies(d,far,(1.-.9*uOvc)*mix(1.,smoothstep(-.03,.14,mu),dens),cov);
 if(uSk[7].w>0.)col+=pow(max(dot(d,uSk[7].xyz),0.),600.)*uSk[8].rgb*.8*night*dens;
 o=vec4(tmap(col)+(fract(sin(dot(gl_FragCoord.xy,vec2(12.9898,78.233)))*43758.5453)-.5)/255.,0.);oD=60000.;
 o.rgb+=vec3(1.,.86,.62)*uSk[5].rgb*smoothstep(sr*1.7,sr,s)*2.2*(1.-.97*uOvc)*smoothstep(-.1,.05,se)*open*(1.-cov)*mix(.12,1.,dens);}