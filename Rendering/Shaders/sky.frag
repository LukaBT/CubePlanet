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
// ---- a black hole. Lengths in its radii. The light's way back from the eye bends by what a mass at rest makes of space (Schwarzschild): towards it by 1.5 h^2 / r^4, h how far past it it would go. Far out
// it is followed by one formula (2 / b), near it step by step; what falls in is black; where it goes through the disc it gets that light: hot inside, the side that comes towards one brighter and bluer.
vec3 glowOf(float t){return vec3(1.,clamp(.10+.62*t,0.,1.),clamp(-.32+.78*t,0.,1.2));} // (dull red to blue-white)
vec4 discAt(vec3 p,vec3 v,vec3 n){float q=length(p),a=uBh[1].w,e=uBh[2].x;if(q<a||q>e)return vec4(0.);
 vec3 go=normalize(cross(n,p));float w=sqrt(.5/(q-1.)),g=sqrt(max(1.-1./q,.0))*sqrt(1.-w*w)/(1.+dot(go,normalize(v))*w);
 vec3 x=normalize(cross(n,vec3(.31,.17,.93))),y=cross(n,x);float an=atan(dot(p,y),dot(p,x)),tt=uTime*2.2/pow(q,1.5);
 float s1=textureLod(uN,vec3(cos(an-tt)*q*.045,sin(an-tt)*q*.045,q*.11),0.).r,s2=textureLod(uN,vec3(cos(an-tt)*q*.16,sin(an-tt)*q*.16,q*.45),0.).r;
 float dens=smoothstep(a,a*1.25,q)*(1.-smoothstep(e*.55,e,q))*clamp(.25+1.5*(s1*.65+s2*.35-.22),0.,1.);
 float t=1.55*pow(a/q,.75)*pow(max(1.-sqrt(a*.92/q),0.),.25)*g;return vec4(glowOf(t*1.25)*pow(max(g,0.),3.)*pow(a/q,1.6)*6.5*dens,dens*.9);}
// d: the way one looks, and where that light came from; add: what shines on the way; the result: how much of what lies behind comes through
float hole(inout vec3 d,out vec3 add){add=vec3(0.);float D=uBh[0].w;vec3 to=uBh[0].xyz,n=uBh[1].xyz;const float F=60.;
 vec3 p=-to*D,v=d;float c=dot(d,to),b=D*length(cross(d,to));if(b>24.||c<0.&&D>F){vec3 s=to-d*c;float sl=length(s);if(sl>1e-6)d=normalize(d+s/sl*min((1.+c)/b,.5));return 1.;}
 if(D>F)p+=d*(D*c-sqrt(max(F*F-b*b,0.)));float h2=dot(cross(p,v),cross(p,v)),thru=1.,side=dot(p,n);
 for(int i=0;i<260;i++){float q=length(p);if(q<1.01)return 0.;if(q>F*1.01&&dot(p,v)>0.)break;float st=clamp((q-.9)*.085,.015,4.);
  vec3 a1=p*(-1.5*h2/pow(q,5.)),p2=p+v*st+a1*(.5*st*st);float q2=length(p2);vec3 a2=p2*(-1.5*h2/pow(q2,5.));vec3 v2=v+(a1+a2)*(.5*st);
  float s2=dot(p2,n);if(uBh[2].y>.5&&s2*side<0.){vec4 g=discAt(mix(p,p2,side/(side-s2)),v,n);add+=thru*g.rgb;thru*=1.-g.a;if(thru<.02)return 0.;}
  p=p2;v=v2;side=s2;}
 v=normalize(v);if(D>F){vec3 s=-normalize(p-v*dot(p,v));v=normalize(v+s*(2./max(b,1.)*(1.-sqrt(max(1.-b*b/(F*F),0.)))));}d=v;return thru;}
// ---- the galaxy behind the stars (Galaxy.cs): its glow from the map, finer than the map can show by noise; nebulae, clusters, other galaxies. d: the way in the stars' axes
float nz(vec3 p){return textureLod(uN,p,0.).r;}
vec3 starTint(float h){return h<.12?vec3(1.,.62,.42):h<.35?vec3(1.,.86,.68):h<.75?vec3(.93,.95,1.):vec3(.68,.80,1.);}
// points of light: g how many cells there are across, much the share of them with a star, size of a point (cells)
vec3 points(vec3 d,float g,float much,float size,float seed){vec3 sp=d*g,ip=floor(sp),fp=fract(sp)-.5;float h=h13(ip+seed);if(h>much)return vec3(0.);vec3 at=(vec3(h13(ip+seed+7.),h13(ip+seed+13.),h13(ip+seed+29.))-.5)*.5;vec3 q=fp-at;q-=d*dot(q,d);float b=fract(h*7919.3);return starTint(fract(h*3571.7))*(.12+.88*b*b*b*b)*(1.-smoothstep(size*.35,size,length(q)));}
vec3 galaxy(vec3 d,out float many){many=0.;if(uGx[0].x<0.)return vec3(0.);vec4 m=textureLod(uSkyM,vec3(atan(d.x,d.z)/6.2831853+.5,.5-asin(clamp(d.y,-1.,1.))/3.1415927,uGx[0].x),0.);
 vec3 c=m.rgb*m.rgb;c=max(c-.006,0.);many=m.a*m.a;float k=smoothstep(.01,.16,many);if(k<=0.)return c;float n=nz(d*1.9)*.5+nz(d*4.7+.3)*.3+nz(d*11.+.7)*.2;return c*mix(1.,.45+1.15*smoothstep(.18,.72,n),k);}
vec3 thing(vec3 d,int i){vec4 a=uGx[1+i*3];float w=a.w,l=dot(d,a.xyz); 
 vec4 b=uGx[2+i*3],c=uGx[3+i*3];int kind=int(b.w);float flat_=fract(b.w)/.9,sd=c.w;vec3 v=cross(a.xyz,c.xyz),q3=d-a.xyz*l;vec2 q=vec2(dot(q3,c.xyz),dot(q3,v)/max(flat_,.12))/sin(min(w,1.5));float r=length(q),rim=smoothstep(1.6,.9,length(q3)/sin(min(w,1.5)));vec3 np=vec3(q*.21,sd);
 float n1=nz(np),n2=nz(np*2.7+.31),n3=nz(np*7.1+.77),f=n1*.5+n2*.32+n3*.18;
 if(kind==0){float e=r+(n1-.5)*.9+(n2-.5)*.4,dn=smoothstep(1.05,.15,e)*smoothstep(.16,.62,f),dk=smoothstep(.52,.70,nz(np*1.7+.53)*.6+n3*.4)*smoothstep(1.,.3,r); // (glowing gas: red at the rim, green-blue where its stars are, dark lanes across it)
  return (b.rgb*mix(1.,.55,smoothstep(.7,.0,e))+vec3(.12,.42,.40)*smoothstep(.55,.05,e)*(b.r+b.g)*.7)*dn*(1.-.85*dk)*.42+points(d,260./max(w*8.,.25),.05,.22,sd)*smoothstep(.8,.1,r)*.9;}
 if(kind==1){float dn=smoothstep(1.,.05,r+(n1-.5)*.7)*smoothstep(.2,.7,f);return b.rgb*dn*.3+points(d,240./max(w*8.,.25),.05,.25,sd)*smoothstep(.7,.0,r);}
 if(kind==2){float s=r+(n1-.5)*.35,rg=exp(-pow((s-.78)/.13,2.)),fl=pow(1.-abs(n2*2.-1.),5.)+.7*pow(1.-abs(n3*2.-1.),6.);vec3 t=mix(vec3(1.,.30,.28)*(b.g+b.b)*.5,b.rgb,smoothstep(.35,.65,n1));return t*(rg*(.08+fl*.75)+.05*smoothstep(.9,.3,r)*f);} // (what a star's end left: a shell of threads)
 if(kind==3){float much=exp(-r*r*3.2);vec3 t=b.rgb/max(max(b.r,b.g),b.b),p=points(d,430./max(w*14.,.6),.55*much,.34,sd)+points(d,900./max(w*14.,.6),.8*much*much,.4,sd+3.)*.5;return mix(p,p.ggg*t,.6)*1.7*min(max(b.r,b.b),1.5)+b.rgb*.10*exp(-r*r*7.);}
 if(kind==4){float an=atan(q.y,q.x),sp=.5+.5*cos(2.*(an-log(max(r,.03))*3.1)+sd),reg=smoothstep(.75,.5,flat_),ds=exp(-r*3.3)*mix(.55+1.1*smoothstep(.3,.75,f),.65+.7*sp*(.6+.8*n2),reg);return b.rgb*(ds*.34+.9*reg*exp(-r*r*90.)+.05*exp(-r*2.))*rim;}
 float s=r+(n1-.5)*.12,rg=exp(-pow((s-.62)/.16,2.));return (mix(b.rgb,vec3(1.,.35,.3)*b.g,smoothstep(.55,.85,s))*rg*.8+b.rgb*.18*smoothstep(.7,.2,s))+vec3(1.)*smoothstep(.06,.02,r)*.8;}
void main(){vec3 d=viewRay(),bhA=vec3(0.);float bhT=1.;if(uBh[0].w>0.)bhT=hole(d,bhA);float r=length(uC);vec3 up=uC/r;float alt=max(r-uR,0.);
 float dens=sqrt(clamp(uAir,0.,1.)),se=dot(uS,up),mu=dot(d,up);
 float hz=exp(-thickSky(d));vec3 col=skyCol(d,up,uS)*dens; /* (hz: what comes through the haze) */
 vec3 dq=uSk[9].xyz*d.x+uSk[10].xyz*d.y+uSk[11].xyz*d.z; // (the stars stand still: the world turns under them)
 vec3 sp=dq*170.,ip=floor(sp),fp=fract(sp)-.5;float hv=h13(ip);
 float star=step(.985,hv)*(1.-smoothstep(.08,.3,length(fp)))*mix(1.,.55+.45*sin(uTime*2.5+hv*80.),dens); // (they twinkle through air alone)
 float sv=mix(1.,1.-smoothstep(-.14,.12,se),smoothstep(0.,.3,uAir))*mix(1.,smoothstep(-.03,.2,mu),dens);
 vec3 far=star*(1.-uOvc)*starTint(fract(hv*457.))*2.2*sv*(.4+.6*fract(hv*91.));
 if(sv>.004&&uOvc<.98){float many;vec3 g=galaxy(dq,many);g+=points(dq,330.,.012+.10*many,.30,5.)*1.1+points(dq,620.,.01+.45*many,.36,11.)*.5; // (the faint stars stand thicker in the band)
  int gn=int(uGx[0].y+.5);for(int i=0;i<12;i++){if(i>=gn)break;float w=uGx[1+i*3].w;if(dot(dq,uGx[1+i*3].xyz)>1.-1.45*w*w)g+=thing(dq,i)*mix(1.7,1.1,dens);}far+=g*(1.-uOvc)*sv*mix(.42,mix(1.,.45,min(uSk[8].b*3.,1.)),dens);} // (the moon's light washes it out; without air it is as clear at a lower exposure)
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
   ac+=col2*cur*ray*pulse*vp*.2*uSk[6].w;}
  col+=ac*nf*(1.-uOvc)*1.3;}
 float sr=uSk[0].w,s=length(d-uS),open=uSk[5].w,cov,night=1.-smoothstep(-.1,.2,se);
 vec3 face=mix(vec3(1.,.96,.9),sunTint(se),dens)*uSk[5].rgb*30.;float close=smoothstep(.035,.10,sr)*(1.-dens);
 if(close>0.&&s<sr*1.1){vec3 q=(d-uS*dot(d,uS))/sr;float m=sqrt(max(0.,1.-dot(q,q))),k=uBh[2].z;vec3 nn=q-uS*m,dr=vec3(uTime*.0021,uTime*.0017,0.); // (near it, not blinding: its own colour, darker to the edge, boiling)
  float c1=k<=0.?.5:textureLod(uN,nn*.21*k+dr,0.).r,c2=k<=0.?.5:textureLod(uN,nn*.83*k-dr*2.,0.).r;
  face=mix(face,pow(uSk[5].rgb,vec3(3.3))*(.22+.78*pow(m,.7))*(.55+.9*(c1*.6+c2*.4))*mix(.75,2.1,smoothstep(.45,1.,uSk[5].b)),close);}
 far+=smoothstep(sr*1.06,sr*.96,s)*face*(1.-.97*uOvc);
 far+=pow(1.-open,6.)*exp(-max(s/sr-1.,0.)*1.6)*vec3(.75,.85,1.)*.9; // (covered whole: the sun's corona round what covers it)
 col+=bodies(d,far,(1.-.9*uOvc)*mix(1.,smoothstep(-.03,.14,mu),dens),cov);
 if(uSk[7].w>0.){vec3 b=uSk[7].xyz;float a=uSk[7].w,l=length(d-b),big=smoothstep(.02,.07,a),off=max(l-a*big,0.),full=.5-.5*dot(uS,b); // (the haze round the brightest body of the night: of one as wide as a giant seen from its moon it lies round the edge, by the lit side, not in its middle)
  float side=smoothstep(-.35,1.,dot(normalize(d-b+vec3(1e-6)),normalize(uS-b*dot(uS,b)+vec3(1e-6))));
  col+=exp(-300.*off*off)*mix(1.,mix(side,1.,full*full)*smoothstep(a*.97,a*1.03,l)*.5,big)*uSk[8].rgb*.8*night*dens;}
 if(uBh[0].w<0.)col+=vec3(.45,.65,1.)*1.5*(tailAt(d,uS,uBh[0].xyz*-uBh[0].w,.004,.05)+tailAt(d,uS,uBh[0].xyz*uBh[0].w,.004,.05)); // (a pulsar's two beams)
 col=col*bhT+bhA;if(hz<1.)col=mix(skyFog(d,hazeUp(hazePt(d,max(-dot(uC,d),0.)))),col,hz); /* (the haze is lit as where the view comes nearest to the ground) */
 o=vec4(tmap(col)+(fract(sin(dot(gl_FragCoord.xy,vec2(12.9898,78.233)))*43758.5453)-.5)/255.,0.);oD=60000.;
 o.rgb+=vec3(1.,.86,.62)*uSk[5].rgb*smoothstep(sr*1.7,sr,s)*(s<sr?mix(2.2,0.,close):mix(2.2,.9,close))*(1.-.97*uOvc)*smoothstep(-.1,.05,se)*open*(1.-cov)*mix(.12,1.,dens)*hz;}